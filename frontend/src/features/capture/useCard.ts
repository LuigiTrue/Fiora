import { useEffect, useRef, useState } from 'react'
import { ApiError } from '@/api/client'
import { completeChecklist, continueWithCard, createCard, prepareCard, type CardDraft, type CardLink, type CardPlan } from '@/api/trello'
import { verifyWith } from '@/features/tracking/useVerification'
import { plural } from '@/lib/format'
import type { Destination } from './destination'
import { failure, useRun } from './supporting/shared'
import { syncDocuments } from './syncDocuments'
import type { Result } from './workflow'

const unconfirmed = 'O Trello não confirmou o cartão. Confira o quadro antes de criar outro.'

/**
 * Cartão da nota no Trello. A busca por um cartão existente acontece uma vez, quando a nota é aberta na Captura. O que ela encontra vira
 * uma pergunta, nunca um bloqueio.
 */
export function useCard(result: Result, patch: (change: Partial<Result>) => void, sandbox: boolean | undefined, folder: () => Promise<Destination | undefined>) {
  const { busy, setBusy, problem, run } = useRun()
  const [plan, setPlan] = useState<CardPlan>()
  /** A pessoa escolheu criar outro cartão: só os documentos assinados por todos seguem para ele. */
  const [another, setAnother] = useState(false)
  const [summary, setSummary] = useState('')
  const [warnings, setWarnings] = useState<string[]>([])
  const started = useRef(false)
  const { key } = result

  /** Guarda a resposta e diz se há um cartão para receber os anexos. */
  function settle(response: CardPlan) {
    if (response.status === 'unknown') {
      setPlan(undefined)
      setAnother(false)
      throw new Error(unconfirmed)
    }
    // Uma recusa traz só o aviso; as listas e os modelos já lidos continuam valendo.
    setPlan(old => old && response.lists.length === 0 && !response.templates ? { ...old, status: response.status, card: response.card, notice: response.notice } : response)
    if (response.status !== 'created' && response.status !== 'partial') { setAnother(false); return }
    if (response.card) patch({ card: response.card })
    return response.card
  }

  async function prepare() {
    if (sandbox === undefined) return
    setSummary('')
    setWarnings([])
    await run('Procurando um cartão desta nota no Trello…', async signal => { settle(await prepareCard(key, sandbox, signal)) }, 60,
      'O Trello não respondeu. Tente de novo em alguns segundos.')
  }
  useEffect(() => {
    if (sandbox === undefined || started.current) return
    started.current = true
    if (!result.card) void prepare()
    return () => { started.current = false }
  }, [key, sandbox === undefined])

  async function attach(link: CardLink, directory: Destination | undefined, notes: string[], signal: AbortSignal) {
    const done: string[] = []
    setBusy('Verificando as assinaturas…')
    try {
      const report = await verifyWith(link.id, setBusy, signal)
      if (report.attached) done.push(plural(report.attached, 'documento assinado anexado', 'documentos assinados anexados') + '.')
      notes.push(...report.problems)
    } catch (error) {
      signal.throwIfAborted()
      notes.push(failure(error, 'As assinaturas não foram verificadas. Use Sincronizar anexos.'))
    }
    if (directory || result.downloads) {
      setBusy('Copiando os documentos para o cartão…')
      try { done.push(await syncDocuments(directory, { cardId: link.id }, signal, { ...result, destination: directory }, undefined, another)) }
      catch (error) { signal.throwIfAborted(); notes.push(failure(error, 'Os documentos não foram copiados. Use Sincronizar anexos.')) }
    }
    setSummary(done.filter(Boolean).join(' '))
    setWarnings([...new Set(notes)])
  }

  /** Roda uma ação que termina em um cartão e leva os documentos para ele. A pasta é pedida antes, enquanto o clique ainda vale. */
  async function act(title: string, ask: (signal: AbortSignal) => Promise<CardPlan>) {
    setSummary('')
    setWarnings([])
    await run(title, async signal => {
      const notes: string[] = []
      const directory = await folder().catch(error => { notes.push(failure(error, 'A pasta da nota não abriu.') + ' Os anexos da pasta não foram copiados.'); return undefined })
      let response: CardPlan
      try { response = await ask(signal) }
      catch (error) {
        signal.throwIfAborted()
        if (error instanceof ApiError && error.status < 500) throw error
        // Sem resposta, o cartão pode ter sido criado: confira antes de oferecer outro.
        setPlan(undefined)
        setAnother(false)
        throw new Error(unconfirmed)
      }
      const link = settle(response)
      if (link) await attach(link, directory, notes, signal)
    }, 300, unconfirmed)
  }

  const asking = !result.card && !another && (plan?.status === 'existing' || plan?.status === 'registered')
  return { busy, problem, plan, asking, another, summary, warnings, partial: plan?.status === 'partial', ready: sandbox !== undefined, sandbox,
    prepare, accept: () => setAnother(true),
    create: (draft: CardDraft) => act('Criando o cartão no Trello…', signal => createCard(key, sandbox!, draft, another, signal)),
    use: (link: CardLink) => act('Vinculando o cartão…', signal => continueWithCard(key, sandbox!, link.id, signal)),
    finish: () => act('Concluindo o checklist…', signal => completeChecklist(key, sandbox!, signal)),
    synchronize: () => act('Verificando as assinaturas…', () => Promise.resolve<CardPlan>({ ...plan!, status: plan?.status === 'partial' ? 'partial' : 'created', card: result.card })) }
}
export type CardState = ReturnType<typeof useCard>
