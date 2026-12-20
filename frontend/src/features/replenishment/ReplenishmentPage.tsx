import { useEffect, useRef, useState } from 'react'
import { Link, useLocation, useNavigate } from 'react-router-dom'
import { Tabs } from 'radix-ui'
import { Ban, PackageCheck, PackagePlus, RefreshCw, Siren } from 'lucide-react'
import type { Session } from '@/api/client'
import {
  destinations, doneLabel, loadDailyPlan, savePick, siteLabel, undoPick, type DailyPlan, type DailyProduct, type Destination,
  type PickView, type ReplenishmentLine, type ReplenishmentLot,
} from '@/api/replenishmentPlan'
import { StatCard } from '@/components/fiora/shared'
import { useNotifications } from '@/components/layout/Notifications'
import { Button } from '@/components/ui/button'
import { PageTabList } from '@/components/ui/PageTabList'
import { Skeleton } from '@/components/ui/skeleton'
import { useServiceRead } from '@/lib/useServiceRead'
import { PickList } from './PickList'
import { RequestList, type RequestRow } from './RequestList'
import { failure, lineKey, moment, Note, plural, workload } from './parts'
import './replenishment.css'

const tabs = [{ id: 'separar', label: 'Separar' }, { id: 'solicitar', label: 'Solicitar' }]
const shortNames: Record<Destination, string> = { '997': 'Farmácia Central', '998': 'Centro Cirúrgico' }
const months = ['jan', 'fev', 'mar', 'abr', 'mai', 'jun', 'jul', 'ago', 'set', 'out', 'nov', 'dez']
const month = (iso: string) => `${months[Number(iso.slice(5, 7)) - 1]}/${iso.slice(0, 4)}`

/** No celular abre na separação; no computador, na solicitação. `?aba=` escolhe a aba. */
function initialTab(search: string) {
  const asked = new URLSearchParams(search).get('aba')
  if (tabs.some(t => t.id === asked)) return asked!
  return window.matchMedia('(max-width: 640px)').matches ? 'separar' : 'solicitar'
}

/** Marca a parte como separada na tela, sem esperar o novo cálculo. */
function applyPick(plan: DailyPlan, site: string, itemId: number, source: string, pick: PickView, lots: ReplenishmentLot[]): DailyPlan {
  return {
    ...plan, sites: plan.sites.map(s => s.code !== site ? s : {
      ...s, products: s.products.map(p => {
        if (p.itemId !== itemId) return p
        const lines = p.lines.map(l => l.source !== source ? l : { ...l, pick, lots, quantity: lots.reduce((sum, lot) => sum + lot.quantity, 0) })
        const finished = p.shortfall === 0 && lines.every(l => l.pick)
        return { ...p, lines, status: finished ? 'Separated' : p.status }
      }),
    }),
  }
}

function Context({ plan }: { plan: DailyPlan }) {
  const period = plan.consumption
  const parts = [
    plan.mirrorAt ? `Espelho de ${moment(plan.mirrorAt)}` : 'Sem espelho de estoque',
    period.from && period.through
      ? `Consumo por setor de ${month(period.from)} a ${month(period.through)} (${plural(period.months, 'mês', 'meses')}${period.partialMonths ? `, ${plural(period.partialMonths, 'parcial', 'parciais')}` : ''})`
      : 'Sem consumo por setor',
    `Meta: ${plural(plan.coverageDays, 'dia', 'dias')} (${plan.coverageDays * 2} plantões)`,
  ]
  return <p className="rp-context">{parts.join(' · ')}</p>
}

function Board({ initial, me }: { initial: DailyPlan; me: string }) {
  const { notify } = useNotifications()
  const { search } = useLocation()
  const navigate = useNavigate()
  const [plan, setPlan] = useState(initial)
  const [site, setSite] = useState<Destination>('997')
  const [tab, setTab] = useState(() => initialTab(search))
  const [busy, setBusy] = useState<ReadonlySet<string>>(() => new Set())
  const [refreshing, setRefreshing] = useState(false)
  const [announcement, setAnnouncement] = useState('')
  const fetching = useRef<AbortController | null>(null)
  const timer = useRef<number | undefined>(undefined)
  // Repetir o envio que falhou usa o mesmo Id: a separação não duplica se o servidor já tinha gravado.
  const tickets = useRef(new Map<string, { id: string; lots: string }>())
  useEffect(() => () => { fetching.current?.abort(); window.clearTimeout(timer.current) }, [])

  async function refresh() {
    window.clearTimeout(timer.current)
    fetching.current?.abort()
    const controller = new AbortController()
    fetching.current = controller
    setRefreshing(true)
    try {
      const next = await loadDailyPlan(controller.signal)
      if (!controller.signal.aborted) setPlan(next)
    } catch (error) {
      if (!controller.signal.aborted) notify(failure(error, 'A lista não atualizou. Confere a conexão e tenta de novo.'), 'error')
    } finally {
      if (!controller.signal.aborted) setRefreshing(false)
    }
  }
  /** Recalcula logo depois das marcações: a sobra do 1059 muda para o outro estoque. */
  function later() {
    window.clearTimeout(timer.current)
    fetching.current?.abort()
    timer.current = window.setTimeout(() => void refresh(), 600)
  }
  const working = (key: string, on: boolean) => setBusy(previous => {
    const next = new Set(previous)
    if (on) next.add(key)
    else next.delete(key)
    return next
  })

  async function send(product: DailyProduct, line: ReplenishmentLine, lots: ReplenishmentLot[]) {
    const source = line.source!
    const key = lineKey(site, product.itemId, source)
    const signature = JSON.stringify(lots.map(l => [l.batch, l.quantity]))
    const previous = tickets.current.get(key)
    const id = previous?.lots === signature ? previous.id : crypto.randomUUID()
    tickets.current.set(key, { id, lots: signature })
    await savePick({ id, destination: site, source, itemId: product.itemId, unit: product.unit,
      lots: lots.map(l => ({ batch: l.batch, quantity: l.quantity })) })
    tickets.current.delete(key)
    setPlan(current => applyPick(current, site, product.itemId, source, { id, at: new Date().toISOString(), actor: me }, lots))
  }

  async function mark(product: DailyProduct, line: ReplenishmentLine, lots = line.lots) {
    if (!line.source) return false
    const key = lineKey(site, product.itemId, line.source)
    working(key, true)
    try {
      await send(product, line, lots)
      setAnnouncement(`${product.name}: ${doneLabel(line.source).toLocaleLowerCase('pt-BR')}.`)
      later()
      return true
    } catch (error) {
      notify(failure(error, 'Não deu pra marcar. Confere a conexão e tenta de novo.'), 'error')
      return false
    } finally {
      working(key, false)
    }
  }

  async function markAll(rows: RequestRow[]) {
    const keys = rows.map(r => lineKey(site, r.product.itemId, r.line.source))
    keys.forEach(key => working(key, true))
    let done = 0
    try {
      for (const { product, line } of rows) {
        await send(product, line, line.lots)
        done++
      }
      notify(`${plural(done, 'produto marcado', 'produtos marcados')}. Menos labuta no Soul MV.`)
    } catch (error) {
      notify(`${failure(error, 'Não deu pra marcar todos.')} ${done ? `${plural(done, 'produto ficou marcado', 'produtos ficaram marcados')}.` : ''}`, 'error')
    } finally {
      keys.forEach(key => working(key, false))
      later()
    }
  }

  async function undo(product: DailyProduct, line: ReplenishmentLine) {
    if (!line.pick) return
    const key = lineKey(site, product.itemId, line.source)
    working(key, true)
    try {
      await undoPick(line.pick.id)
      setAnnouncement(`${product.name}: marcação desfeita.`)
      await refresh()
    } catch (error) {
      notify(failure(error, 'Não deu pra desfazer. Confere a conexão e tenta de novo.'), 'error')
    } finally {
      working(key, false)
    }
  }

  function choose(value: string) {
    setTab(value)
    const params = new URLSearchParams(search)
    params.set('aba', value)
    navigate({ search: params.toString() }, { replace: true })
  }
  /** O botão "Ver em Solicitar" some com a aba; o foco vai para o título da outra aba. */
  function openRequests() {
    choose('solicitar')
    requestAnimationFrame(() => document.getElementById('rp-request-title')?.focus())
  }

  const load = workload(plan, site)
  const counts = Object.fromEntries(destinations.map(code => [code, workload(plan, code).open]))
  const excluded = plan.controlled + plan.direct
  const common = { site, products: load.products, editable: plan.editable, me, busy, mark, undo }
  return <div className="stk-page rp-page">
    <div className="rp-header">
      <div className="rp-sites" role="group" aria-label="Estoque que recebe a reposição">
        {destinations.map(code => <Button key={code} size="sm" variant={site === code ? 'secondary' : 'outline'} aria-pressed={site === code}
          onClick={() => setSite(code)}>
          <span>{shortNames[code]} <strong>{code}</strong></span>
          <span className="rp-count" aria-hidden="true">{counts[code]}</span><span className="sr-only">, {plural(counts[code], 'produto', 'produtos')} a repor</span>
        </Button>)}
      </div>
      <Button size="sm" variant="outline" disabled={refreshing} onClick={() => void refresh()}>
        <RefreshCw aria-hidden="true" className={refreshing ? 'rp-spin' : undefined} />{refreshing ? 'Atualizando…' : 'Atualizar'}
      </Button>
    </div>
    <Context plan={plan} />
    {!plan.mirrorAt && <Note tone="warning">Sem espelho de estoque importado, a reposição não tem saldo para calcular.{' '}
      <Link to="/DataUpdates">Importe o espelho em Atualização de dados</Link>.</Note>}
    {plan.mirrorAt && plan.consumption.months === 0 && <Note tone="warning">Sem consumo por setor dos últimos 12 meses: a meta usa só o
      mínimo manual de cada produto. <Link to="/DataUpdates">Importe o R_SAI_SETOR_ESP_CONSO em Atualização de dados</Link>.</Note>}
    {load.review > 0 && <Note>{plural(load.review, 'produto desta lista está', 'produtos desta lista estão')} com o tipo sugerido pelo
      nome, e o tipo decide se o pedido vai à CAF ou ao Almoxarifado. <Link to="/Configuracoes?aba=types">Confirme em Tipos de produto</Link>.</Note>}
    <div className="stats-grid rp-stats">
      <StatCard title="A repor" value={load.open.toLocaleString('pt-BR')} unit={load.open === 1 ? 'produto' : 'produtos'} icon={PackagePlus}
        tone={load.open ? 'warning' : 'regular'} description={`Para ${plural(plan.coverageDays, 'dia', 'dias')} no ${siteLabel(site)}`} />
      <StatCard title="Sem saldo nas origens" value={load.shortage.toLocaleString('pt-BR')} unit={load.shortage === 1 ? 'produto' : 'produtos'}
        icon={Siren} tone={load.shortage ? 'critical' : 'regular'} description={load.shortage ? 'Nem o 1059 nem a CAF ou o Almoxarifado cobrem' : 'Todas as faltas têm origem'} />
      <StatCard title="Separados" value={load.separated.toLocaleString('pt-BR')} unit={load.separated === 1 ? 'produto' : 'produtos'}
        icon={PackageCheck} tone="regular" description="Saem da lista até o próximo espelho" />
      <StatCard title="Fora da lista" value={excluded.toLocaleString('pt-BR')} unit={excluded === 1 ? 'produto' : 'produtos'} icon={Ban}
        description={`${plural(plan.controlled, 'controlado', 'controlados')} · ${plural(plan.direct, 'direto no 997', 'diretos no 997')}`} />
    </div>
    <Tabs.Root value={tab} onValueChange={choose}>
      <PageTabList label="Reposição" tabs={tabs} />
      <Tabs.Content value="separar"><PickList {...common} openRequests={openRequests} /></Tabs.Content>
      <Tabs.Content value="solicitar"><RequestList {...common} markAll={markAll} today={plan.today} /></Tabs.Content>
    </Tabs.Root>
    <p className="sr-only" role="status" aria-live="polite">{announcement}</p>
  </div>
}

export function ReplenishmentSkeleton() {
  return <div className="stk-page rp-page" role="status">
    <span className="sr-only">Contando ampolas no 1059…</span>
    <div aria-hidden="true" className="rp-loading">
      <div className="rp-header"><Skeleton className="rp-sk-sites" /><Skeleton className="rp-sk-button" /></div>
      <Skeleton className="rp-sk-line" />
      <div className="stats-grid rp-stats">{[0, 1, 2, 3].map(i => <div className="rp-sk-card" key={i}><Skeleton /><Skeleton /><Skeleton /></div>)}</div>
      <Skeleton className="rp-sk-tabs" />
      <div className="rp-panel">{[0, 1, 2, 3].map(i => <div className="rp-sk-row" key={i}><Skeleton /><Skeleton /><Skeleton /></div>)}</div>
    </div>
  </div>
}

export default function ReplenishmentPage({ user }: { user: Session }) {
  const { data, error, retry } = useServiceRead(loadDailyPlan)
  if (error) return <section className="stk-panel" role="alert">
    <p>{error}</p>
    <Button onClick={retry}>Tentar novamente</Button>
  </section>
  if (!data) return <ReplenishmentSkeleton />
  return <Board initial={data} me={user.username} />
}
