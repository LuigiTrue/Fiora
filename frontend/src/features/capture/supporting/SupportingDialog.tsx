import { useCallback, useEffect, useRef, useState } from 'react'
import { FileStack } from 'lucide-react'
import { Dialog, DialogContent, DialogDescription, DialogTitle } from '@/components/ui/dialog'
import { Button } from '@/components/ui/button'
import { Skeleton } from '@/components/ui/skeleton'
import { ApiError } from '@/api/client'
import { driveStatus, type DriveStatus } from '@/api/drive'
import { supportingRegistered, type SupportingKind } from '@/api/supporting'
import type { Person, Receipt } from '@/api/autentique'
import { Working } from '../Processing'
import { quotationNumber } from '../paymentTemplate'
import { syncDocuments } from '../syncDocuments'
import { defaults, People, useDefaults } from '../signing/People'
import type { Result, useWorkflow } from '../workflow'
import type { Destination } from '../destination'
import { rememberFolder } from '../resume'
import { resolveFolder } from './files'
import { QuotationSection, type SectionState } from './QuotationSection'
import { EntrySection } from './EntrySection'
import './supporting.css'

type Props = { result: Result; username: string; update: ReturnType<typeof useWorkflow>['quotes']; close: () => void }
const body = 'grid min-w-0 content-start gap-5 overflow-y-auto px-5 py-4'
const footer = 'flex flex-wrap justify-end gap-2 border-t border-border px-5 py-3'
const idle: SectionState = { saved: false, sent: false, busy: false }
const email = /^[^\s@]+@[^\s@.]+(?:\.[^\s@.]+)+$/

// O responsável pelo recebimento da NF assina também a cotação e o comprovante de entrada.
function receiver(result: Result, list: Person[]) {
  return result.signing?.signers.find(p => p.field === 'RECEBIMENTO') ??
    result.receipt?.signers.find(s => s.person.field === 'RECEBIMENTO')?.person ?? defaults(list)[0]
}

export function SupportingDialog({ result, username, update, close }: Props) {
  const { data, error, retry } = useDefaults()
  const [drive, setDrive] = useState<DriveStatus | null>()
  const [registered, setRegistered] = useState<Partial<Record<SupportingKind, Receipt>>>()
  const [signer, setSigner] = useState<Person>()
  const [quotation, setQuotation] = useState(() => result.quotationNumber || quotationNumber(result.additionalInfo))
  const [states, setStates] = useState<Record<SupportingKind, SectionState>>({ cotacao: idle, entrada: idle })
  const [busy, setBusy] = useState('')
  const [summary, setSummary] = useState('')
  const [folder, setFolder] = useState<Destination | undefined>(result.destination)
  const active = useRef<AbortController | null>(null)
  const reportQuotation = useCallback((state: SectionState) => setStates(c => ({ ...c, cotacao: state })), [])
  const reportEntry = useCallback((state: SectionState) => setStates(c => ({ ...c, entrada: state })), [])

  useEffect(() => {
    const controller = new AbortController()
    driveStatus(controller.signal).then(setDrive).catch(() => { if (!controller.signal.aborted) setDrive(null) })
    // Sem HTTPS ou sem registro, a consulta falha e a etapa segue sem recibos anteriores.
    Promise.all((['cotacao', 'entrada'] as const).map(kind => supportingRegistered(kind, result.key, controller.signal).catch(() => undefined)))
      .then(([cotacao, entrada]) => { if (!controller.signal.aborted) setRegistered({ cotacao, entrada }) })
    return () => { controller.abort(); active.current?.abort() }
  }, [result.key])

  const person = signer ?? (data ? receiver(result, data.signers) : undefined)
  const issue = person && (!person.name.trim() || !email.test(person.email.trim())) ? 'Confira o nome e o e-mail do responsável pelo recebimento.' : ''
  const unavailable = !data ? undefined : !data.enabled ? 'A integração com o Autentique está desativada. Os documentos ainda podem ser salvos na pasta.'
    : !data.configured ? 'A credencial do Autentique não foi configurada. Os documentos ainda podem ser salvos na pasta.' : issue || undefined
  const sending = data && person ? { key: result.key, sandbox: data.sandbox,
    signer: { ...person, name: person.name.trim(), email: person.email.trim() } } : undefined
  const working = states.cotacao.busy || states.entrada.busy

  async function nfFolder() {
    if (folder) return folder
    const resolved = await resolveFolder(result)
    if (resolved && !result.destination) {
      setFolder(resolved)
      if (result.root) await rememberFolder(username, result.key, resolved.name).catch(() => undefined)
    }
    return resolved
  }
  const changed = Object.values(states).some(s => s.saved || s.sent)

  async function finish(skip = false) {
    if (working || active.current) return
    const patch = { ...(/^[0-9]{7}$/.test(quotation) ? { quotationNumber: quotation } : {}), ...(folder ? { destination: folder } : {}) }
    const status = skip || !changed ? 'skipped' : 'done'
    if (skip || !changed || !result.card || !folder) {
      update(status, patch)
      close()
      return
    }
    // O cartão já existe: os documentos novos da pasta seguem para ele agora.
    const controller = new AbortController()
    active.current = controller
    setBusy('Anexando os documentos ao cartão…')
    const message = await syncDocuments(folder, { cardId: result.card.id },
      AbortSignal.any([controller.signal, AbortSignal.timeout(120000)]), result)
      .catch(e => e instanceof ApiError ? e.message : 'Sincronização interrompida. Use Sincronizar anexos no cartão.')
    if (controller.signal.aborted) return
    active.current = null
    setBusy('')
    update(status, patch)
    setSummary(message || 'Documentos conferidos.')
  }

  const mismatch = data && result.receipt && result.receipt.sandbox !== data.sandbox
  return <Dialog open>
    <DialogContent showCloseButton={false} onEscapeKeyDown={e => e.preventDefault()} onInteractOutside={e => e.preventDefault()}
      className="max-h-[94dvh] grid-rows-[auto_minmax(0,1fr)_auto] gap-0 overflow-hidden p-0 sm:max-w-4xl">
      <header className="flex items-center gap-3 border-b border-border px-5 py-4">
        <FileStack className="shrink-0 text-(--action-ink)" aria-hidden />
        <div className="min-w-0">
          <DialogTitle>Cotação e comprovante de entrada</DialogTitle>
          <DialogDescription className="m-0 mt-1 wrap-anywhere">NF-e {result.invoice.numero} · {result.invoice.fornecedor}</DialogDescription>
        </div>
        <span className="ml-auto shrink-0 text-xs font-semibold text-(--action-ink)">Etapa 4 de 5</span>
      </header>
      {busy ? <Working title={busy} /> : summary ? <div className={body}><p role="status" className="m-0 wrap-anywhere">{summary}</p></div> : <div className={body}>
        <div className="grid min-w-0 gap-1">
          <p className="sd-caption">Os documentos são salvos na pasta da NF e seguem para o cartão. No Autentique, cada um recebe só a assinatura do responsável pelo recebimento{data ? ' · ' + (data.sandbox ? 'Sandbox' : 'Produção') : ''}.</p>
          {mismatch && <p className="sd-caption sd-warning">A NF foi enviada em {result.receipt!.sandbox ? 'Sandbox' : 'Produção'}, mas o Autentique está em {data.sandbox ? 'Sandbox' : 'Produção'} agora.</p>}
          {error ? <div role="alert" className="flex flex-wrap items-center gap-2 text-sm">{error}<Button type="button" variant="outline" size="sm" onClick={retry}>Tentar novamente</Button></div>
            : !person ? <Skeleton className="h-16 w-full" aria-label="Carregando o responsável pelo recebimento" />
            : <People people={[person]} options={data?.signers ?? []} change={list => setSigner(list[0])} />}
        </div>
        {registered === undefined ? <div className="grid gap-3" role="status" aria-label="Carregando a etapa">
          <Skeleton className="h-6 w-40" /><Skeleton className="h-10 w-full" /><Skeleton className="h-6 w-56" /><Skeleton className="h-10 w-full" />
        </div> : <>
          <QuotationSection result={result} drive={drive} sending={sending} unavailable={unavailable} registered={registered.cotacao}
            quotation={quotation} setQuotation={setQuotation} report={reportQuotation} folder={nfFolder} />
          <EntrySection result={result} username={username} sending={sending} unavailable={unavailable}
            registered={registered.entrada} report={reportEntry} folder={nfFolder} />
        </>}
      </div>}
      <div className={footer}>
        {summary ? <Button type="button" onClick={close}>Fechar</Button> : <>
          {!changed && <Button type="button" variant="outline" disabled={!!busy || working} onClick={() => void finish(true)}>Pular etapa</Button>}
          <Button type="button" disabled={!!busy || working} onClick={() => void finish()}>
            {result.card ? changed ? 'Concluir e anexar ao cartão' : 'Concluir' : 'Continuar para o cartão'}</Button>
        </>}
      </div>
    </DialogContent>
  </Dialog>
}
