import { useCallback, useEffect, useRef, useState } from 'react'
import { doneLabel, savePick, undoPick, type DailyProduct, type PickView, type ReplenishmentLine, type ReplenishmentLot } from '@/api/replenishmentPlan'
import { useNotifications } from '@/components/layout/Notifications'
import { failure, lineKey, plural } from './parts'

type Load<T, Q> = (query: Q, signal: AbortSignal) => Promise<T>

/**
 * Dados de uma aba. Carregam quando a aba abre pela primeira vez (com Skeleton); depois, `refresh` mantém a tela anterior e
 * liga `refreshing`. `refresh(query)` troca a consulta (a cobertura do 1059): `query` mostra logo a pedida e volta à última que
 * respondeu se a nova falhar. `load` precisa ser estável (uma função de módulo).
 */
export function usePlan<T, Q = undefined>(load: Load<T, Q>, first: Q, enabled: boolean, fallback: string) {
  const { notify } = useNotifications()
  const [plan, setPlan] = useState<T | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [refreshing, setRefreshing] = useState(false)
  const [query, setQuery] = useState(first)
  // A pedida vale também para o recálculo depois de uma marcação, mesmo que ele interrompa o pedido dela.
  const wanted = useRef(first)
  const answered = useRef(first)
  const loaded = useRef(false)
  const started = useRef(false)
  const fetching = useRef<AbortController | null>(null)
  const timer = useRef<number | undefined>(undefined)

  const refresh = useCallback(async (next?: Q) => {
    const asked = next === undefined ? wanted.current : next
    wanted.current = asked
    setQuery(asked)
    window.clearTimeout(timer.current)
    fetching.current?.abort()
    const controller = new AbortController()
    fetching.current = controller
    if (loaded.current) setRefreshing(true)
    try {
      const data = await load(asked, controller.signal)
      if (controller.signal.aborted) return false
      answered.current = asked
      loaded.current = true
      setPlan(data)
      setError(null)
      return true
    } catch (problem) {
      if (controller.signal.aborted) return false
      wanted.current = answered.current
      setQuery(answered.current)
      if (loaded.current) notify(failure(problem, fallback), 'error')
      else setError(failure(problem, fallback))
      return false
    } finally {
      if (!controller.signal.aborted) setRefreshing(false)
    }
  }, [load, fallback, notify])

  useEffect(() => {
    if (!enabled || started.current) return
    started.current = true
    void refresh()
  }, [enabled, refresh])
  useEffect(() => () => {
    fetching.current?.abort()
    window.clearTimeout(timer.current)
    // O StrictMode desmonta e monta de novo: se a primeira busca foi interrompida, a próxima montagem busca outra vez.
    if (!loaded.current) started.current = false
  }, [])

  /** Recalcula logo depois das marcações: a sobra do 1059 muda para o outro estoque e o pedido muda junto. */
  const later = useCallback(() => {
    if (!loaded.current) return
    window.clearTimeout(timer.current)
    fetching.current?.abort()
    timer.current = window.setTimeout(() => void refresh(), 600)
  }, [refresh])

  const retry = useCallback(() => {
    setError(null)
    void refresh()
  }, [refresh])

  return { plan, setPlan, error, refreshing, query, refresh, later, retry }
}

export type Mark = (product: DailyProduct, line: ReplenishmentLine, lots?: ReplenishmentLot[]) => Promise<boolean>
export type Undo = (product: DailyProduct, line: ReplenishmentLine) => Promise<void>
export type MarkAll = (rows: { product: DailyProduct; line: ReplenishmentLine }[]) => Promise<void>
export type PickActions = { mark: Mark; undo: Undo; markAll: MarkAll }
/** Aplica a marcação na tela do estoque que recebe, antes do novo cálculo. */
export type ApplyPick = (destination: string, itemId: number, source: string, pick: PickView, lots: ReplenishmentLot[]) => void

/**
 * Marcar e desfazer separações para um estoque que recebe (997, 998 ou 1059). Repetir o envio que falhou usa o mesmo Id:
 * a separação não duplica se o servidor já tinha gravado. Depois de marcar, `changed` agenda o novo cálculo do que depende
 * da marcação; depois de desfazer, `reload` recalcula na hora a lista do estoque (a linha volta com a sugestão nova).
 */
export function usePicks(me: string, apply: ApplyPick, changed: (destination: string) => void, reload: (destination: string) => Promise<unknown>) {
  const { notify } = useNotifications()
  const [busy, setBusy] = useState<ReadonlySet<string>>(() => new Set())
  const [announcement, setAnnouncement] = useState('')
  const tickets = useRef(new Map<string, { id: string; lots: string }>())
  const working = (key: string, on: boolean) => setBusy(previous => {
    const next = new Set(previous)
    if (on) next.add(key)
    else next.delete(key)
    return next
  })

  async function send(destination: string, product: DailyProduct, line: ReplenishmentLine, lots: ReplenishmentLot[]) {
    const source = line.source!
    const key = lineKey(destination, product.itemId, source)
    const signature = JSON.stringify(lots.map(l => [l.batch, l.quantity]))
    const previous = tickets.current.get(key)
    const id = previous?.lots === signature ? previous.id : crypto.randomUUID()
    tickets.current.set(key, { id, lots: signature })
    await savePick({ id, destination, source, itemId: product.itemId, unit: product.unit,
      lots: lots.map(l => ({ batch: l.batch, quantity: l.quantity })) })
    tickets.current.delete(key)
    apply(destination, product.itemId, source, { id, at: new Date().toISOString(), actor: me }, lots)
  }

  function actions(destination: string): PickActions {
    return {
      async mark(product, line, lots = line.lots) {
        if (!line.source) return false
        const key = lineKey(destination, product.itemId, line.source)
        working(key, true)
        try {
          await send(destination, product, line, lots)
          setAnnouncement(`${product.name}: ${doneLabel(line.source).toLocaleLowerCase('pt-BR')}.`)
          changed(destination)
          return true
        } catch (error) {
          notify(failure(error, 'Não deu pra marcar. Confere a conexão e tenta de novo.'), 'error')
          return false
        } finally {
          working(key, false)
        }
      },
      async markAll(rows) {
        const keys = rows.map(r => lineKey(destination, r.product.itemId, r.line.source))
        keys.forEach(key => working(key, true))
        let done = 0
        try {
          for (const { product, line } of rows) {
            await send(destination, product, line, line.lots)
            done++
          }
          notify(`${plural(done, 'produto marcado', 'produtos marcados')}. Menos labuta no Soul MV.`)
        } catch (error) {
          notify(`${failure(error, 'Não deu pra marcar todos.')} ${done ? `${plural(done, 'produto ficou marcado', 'produtos ficaram marcados')}.` : ''}`, 'error')
        } finally {
          keys.forEach(key => working(key, false))
          changed(destination)
        }
      },
      async undo(product, line) {
        if (!line.pick) return
        const key = lineKey(destination, product.itemId, line.source)
        working(key, true)
        try {
          await undoPick(line.pick.id)
          setAnnouncement(`${product.name}: marcação desfeita.`)
          await reload(destination)
        } catch (error) {
          notify(failure(error, 'Não deu pra desfazer. Confere a conexão e tenta de novo.'), 'error')
        } finally {
          working(key, false)
        }
      },
    }
  }

  return { busy, announcement, actions }
}
