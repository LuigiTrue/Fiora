import { useEffect, useRef, useState } from 'react'
import type { Draft, Receipt } from '@/api/autentique'
import type { PaymentDraft } from './paymentTemplate'
import type { CardLink } from '@/api/trello'
import type { Invoice } from '@/api/capture'
import { saveReference } from '@/api/tracking'
import { rememberFolder } from './resume'
import { download, invoiceFiles, type Documents } from './documents'
import { permitted, type Destination } from './destination'
import { saveAttestation, type Saved } from './storage'
import { remember, type Layout } from './attestation/layout'
import type { generate, openPdf } from './attestation/pdf'

export const stages = {
  capture: 'Captura da NF', attest: 'Geração dos atestos', sign: 'Envio para assinatura',
  quotes: 'Cotação e entrada', card: 'Criação do card',
}
export type Stage = keyof typeof stages
export type Status = 'pending' | 'running' | 'waiting' | 'done' | 'error' | 'skipped' | 'unavailable'
type Step = { status: Status; error?: string; externalId?: string }
export type Result = {
  key: string
  invoice: Omit<Invoice, 'pdf' | 'xml'>
  additionalInfo?: string
  quotationNumber?: string
  files: Documents
  name: string
  saved?: Saved
  downloads?: boolean
  root?: Destination
  selected?: string
  destination?: Destination
  warning?: string
  fromFolder?: boolean
  draft?: Layout
  documentTitle?: string
  signing?: Draft
  cardDraft?: PaymentDraft
  card?: CardLink
  receipt?: Receipt
  uncertain?: boolean
  processed?: Awaited<ReturnType<typeof generate>>
  steps: Record<Stage, Step>
}

export function start(key: string, invoice: Result['invoice'], files: Documents, name: string): Result {
  const xml = new DOMParser().parseFromString(new TextDecoder().decode(files.xml), 'application/xml')
  const additionalInfo = xml.getElementsByTagNameNS('*', 'infCpl')[0]?.textContent?.trim()
  return { key, invoice, files, name, additionalInfo, steps: {
    capture: { status: 'waiting' }, attest: { status: 'pending' }, sign: { status: 'pending' },
    quotes: { status: 'pending' }, card: { status: 'pending' },
  } }
}

export function transition(item: Result, stage: Stage, status: Status, error?: string): Result {
  return { ...item, steps: { ...item.steps, [stage]: { ...item.steps[stage], status, error } } }
}

function signingState(item: Result, status: Status, error?: string) {
  const next = transition(item, 'sign', status, error)
  next.steps.sign.externalId = item.receipt?.documentId ?? undefined
  if (item.receipt?.status === 'sent') {
    if (!['done', 'skipped'].includes(next.steps.quotes.status)) next.steps.quotes = { status: 'waiting' }
    next.steps.card = { status: 'waiting' }
  }
  return next
}

type Editor = Awaited<ReturnType<typeof openPdf>> & { module: typeof import('./attestation/Editor') }

export function useWorkflow(username: string) {
  const [result, setResult] = useState<Result>()
  const [dialog, setDialog] = useState<'sign' | 'quotes' | 'card'>()
  const [editor, setEditor] = useState<Editor>()
  const [operation, setOperation] = useState('')
  const [problem, setProblem] = useState('')
  const active = useRef<AbortController | null>(null)
  useEffect(() => () => { active.current?.abort() }, [])
  useEffect(() => () => { if (editor) void editor.pdf.destroy() }, [editor])

  async function execute(item: Result, title: string, work: (signal: AbortSignal) => Promise<void>) {
    if (active.current) return
    const controller = new AbortController()
    active.current = controller
    const { signal } = controller
    const timeout = setTimeout(() => controller.abort(), 60000)
    setOperation(title)
    setProblem('')
    setResult(transition(item, 'attest', 'running'))
    try {
      await Promise.race([work(signal), new Promise<never>((_, reject) =>
        signal.addEventListener('abort', () => reject(new Error('Tempo esgotado. Tente novamente.')), { once: true }))])
      return true
    } catch (error) {
      const message = error instanceof Error && error.constructor === Error ? error.message :
        'Confira a permissão, o destino e o PDF original. Tente novamente ou cancele.'
      setProblem(message)
      setResult(transition(item, 'attest', 'error', message))
      return false
    } finally {
      clearTimeout(timeout)
      active.current = null
      setOperation('')
    }
  }

  function edit(item: Result) {
    if (item.processed || item.receipt) return
    void execute(item, 'Preparando o editor de atestos…', async signal => {
      const [module, { openPdf }] = await Promise.all([import('./attestation/Editor'), import('./attestation/pdf')])
      signal.throwIfAborted()
      const document = await openPdf(item.files.pdf, signal)
      signal.throwIfAborted()
      setEditor({ ...document, module })
      setResult(transition(item, 'attest', 'waiting'))
    })
  }

  function captured(item: Result) {
    const saved = transition(item, 'capture', 'done')
    if (!item.receipt && item.processed) {
      setResult(transition(transition(saved, 'attest', 'done'), 'sign', 'waiting'))
      setDialog('sign')
      return
    }
    if (!item.receipt) return edit(saved)

    // O recibo comprova o envio anterior, mesmo sem o PDF processado em memória.
    const sent = item.receipt.status === 'sent'
    const previous = transition(saved, 'attest', 'done')
    setProblem('')
    setResult(signingState({ ...previous, uncertain: !sent }, sent ? 'done' : 'error',
      sent ? undefined : 'Envio ainda não confirmado. Confira o registro antes de prosseguir.'))
    if (sent) setDialog(item.card ? 'card' : 'quotes')
  }

  function cancel(draft?: Layout) {
    if (!result || active.current) return
    setEditor(undefined)
    setProblem('')
    setResult(transition({ ...result, draft }, 'attest', 'skipped'))
  }

  async function confirm(layout: Layout) {
    if (!result || !editor || active.current || result.processed) return
    const target = result.destination ?? result.root
    await execute(result, 'Gerando o PDF com atestos…', async signal => {
      if (target && !await permitted(target)) throw new Error('Autorize a gravação na pasta da nota e tente novamente.')
      const { generate } = await import('./attestation/pdf')
      const processed = await generate(result.files.pdf, editor.pdf, editor.pages, layout, signal)
      signal.throwIfAborted()
      let completed = result
      if (target) {
        setOperation('Gravando o PDF com atestos e o XML…')
        const directory = result.destination ?? await target.getDirectoryHandle(result.selected ?? result.name,
          { create: !result.selected }) as Destination
        await saveAttestation(directory, result.name, result.key, { pdf: processed.pdf, xml: result.files.xml }, signal)
        completed = { ...result, destination: directory, saved: { folder: directory.name, pdf: true, xml: true } }
        if (result.root) await rememberFolder(username, result.key, directory.name).catch(() => undefined)
        if (result.invoice.tracked) await saveReference(result.key, result.name + '.pdf').catch(() => {
          completed.warning = 'Arquivos salvos. Não foi possível registrar o nome do PDF na central.'
        })
      } else if (result.downloads) {
        for (const file of invoiceFiles(result.name, result.files, processed.pdf)) download(file, file.name)
      } else throw new Error('Pasta de destino indisponível.')
      signal.throwIfAborted()
      remember(username, layout, editor.pages)
      const attested = transition({ ...completed, processed, draft: layout }, 'attest', 'done')
      setResult(transition(attested, 'sign', 'waiting'))
      setEditor(undefined)
      setDialog('sign')
    })
  }
  function signing(draft: Draft | undefined, status: Status, receipt?: Receipt, error?: string, uncertain = false) {
    setResult(current => {
      if (!current?.processed || current.receipt?.status === 'sent') return current
      return signingState({ ...current, signing: draft, receipt, uncertain }, status, error)
    })
    if (receipt?.status === 'sent') setDialog('quotes')
  }

  // Etapa 4: cotação e comprovante de entrada. Pular não bloqueia o cartão.
  function quotes(status: Status, patch: Partial<Pick<Result, 'quotationNumber' | 'destination'>> = {}, error?: string) {
    setResult(current => current && transition({ ...current, ...patch }, 'quotes', status, error))
  }

  function card(status: Status, draft: PaymentDraft | undefined, link?: CardLink, error?: string) {
    setResult(current => {
      if (!current || current.receipt?.status !== 'sent' || current.card) return current
      const next = transition({ ...current, cardDraft: draft, quotationNumber: draft?.quotation ?? current.quotationNumber, card: link }, 'card', status, error)
      next.steps.card.externalId = link?.id
      return next
    })
  }

  function finishSigning() {
    setDialog(undefined)
  }

  return { result, setResult, editor, operation, problem, edit, captured, cancel, confirm,
    dialog, openSigning: () => setDialog('sign'), signing, finishSigning, card, openCard: () => setDialog('card'),
    quotes, openQuotes: () => setDialog('quotes') }
}
