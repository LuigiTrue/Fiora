import { useEffect, useRef, useState } from 'react'
import { CircleCheck, Copy, ExternalLink, FilePenLine, Send } from 'lucide-react'
import { Dialog, DialogContent, DialogDescription, DialogTitle } from '@/components/ui/dialog'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { Skeleton } from '@/components/ui/skeleton'
import { ApiError } from '@/api/client'
import { send, check, registered, type Receipt } from '@/api/autentique'
import { labels, type FieldId } from '../attestation/layout'
import { Working } from '../Processing'
import { money, stamp } from '@/lib/format'
import type { Result, useWorkflow } from '../workflow'
import { defaults, invalid, normalize, People, useDefaults } from './People'

/** O que o envio usa da nota. A Captura passa o resultado inteiro; o OPME monta só estes campos. */
export type SigningTarget = Pick<Result, 'key' | 'name' | 'documentTitle' | 'signing' | 'receipt' | 'uncertain' | 'processed'> & {
  invoice: Pick<Result['invoice'], 'numero' | 'fornecedor' | 'valorTotal'>
  steps: { sign: { error?: string } }
}
type Props = { result: SigningTarget; processedUrl?: string; update: ReturnType<typeof useWorkflow>['signing']; close: () => void
  /** Posição do envio no fluxo e texto do botão que fecha o comprovante. */
  step?: string; finish?: string }
const uncertainMessage = 'O envio ainda não foi confirmado. Confira o registro no Autentique antes de prosseguir.'
const body = 'grid min-w-0 gap-4 overflow-y-auto px-5 py-4'
const footer = 'flex flex-wrap justify-end gap-2 border-t border-border px-5 py-3'

function ReceiptView({ receipt, close, enter, finish }: { receipt: Receipt; close: () => void; enter: boolean; finish: string }) {
  const [message, setMessage] = useState('')
  const links = ['RECEBIMENTO', 'ATESTO_1', 'ATESTO_2'].flatMap(id => receipt.signers.filter(s => s.person.field === id && s.link))
  async function copy(text: string) {
    try { await navigator.clipboard.writeText(text); setMessage('Cópia concluída.') }
    catch { setMessage('O navegador bloqueou a cópia. Autorize o acesso à área de transferência.') }
  }
  return <>
    <div className={enter ? body + ' fv-enter-receipt' : body}>
      <div className="grid gap-1 wrap-anywhere">
        <strong>{receipt.title} · {receipt.sandbox ? 'Sandbox' : 'Produção'}</strong>
        <span className="text-sm text-muted-foreground">ID {receipt.documentId} · {stamp(receipt.sentAt)}</span>
      </div>
      <p className="m-0">As três solicitações foram registradas. Cada responsável precisa assinar individualmente.</p>
      <div className="divide-y divide-border border-y border-border">
        {receipt.signers.map(({person, link}) => <div key={person.field} className="flex flex-wrap items-center justify-between gap-2 py-3">
          <div className="grid min-w-0 gap-1 wrap-anywhere">
            <strong>{labels[person.field as FieldId]} · {person.name}</strong>
            <span className="text-muted-foreground">{person.email}</span>
            {link && <span className="select-all text-xs text-(--action-ink)">{link}</span>}
          </div>
          {link ? <Button variant="outline" onClick={() => void copy(link)}><Copy />Copiar link</Button>
            : <span className="text-muted-foreground">Link indisponível</span>}
        </div>)}
      </div>
      <div className="flex flex-wrap items-center justify-between gap-2">
        {links.length === 3 && <Button variant="outline" onClick={() => void copy(receipt.title + '\n\n' +
          links.map(s => labels[s.person.field as FieldId].toUpperCase() + ':\n' + s.link).join('\n\n'))}>
          <Copy />Copiar todos os links</Button>}
        {receipt.documentUrl && <Button variant="ghost" asChild>
          <a href={receipt.documentUrl} target="_blank" rel="noopener noreferrer"><ExternalLink />Documento no Autentique</a>
        </Button>}
      </div>
      <span role="status" className="text-muted-foreground">{message || 'Compartilhe cada link somente com o respectivo signatário.'}</span>
    </div>
    <div className={footer}><Button onClick={close}>{finish}</Button></div>
  </>
}

function SendForm({ result, update, close, processedUrl }: Props) {
  const { data, error, retry } = useDefaults()
  const [draft, setDraft] = useState(result.signing)
  const [conflict, setConflict] = useState(false)
  const [busy, setBusy] = useState('')
  const [problem, setProblem] = useState(result.steps.sign.error)
  const active = useRef<AbortController | null>(null)
  const processed = result.processed!
  useEffect(() => () => { active.current?.abort() }, [])
  const form = draft ?? { title: result.documentTitle ?? result.name, signers: defaults(data?.signers ?? []), sandbox: data?.sandbox ?? true }
  const issue = !form.title.trim() ? 'Informe o título do documento.' : invalid(form.signers)
  const unavailable = data && (!data.enabled ? 'A integração com o Autentique está desativada.' :
    !data.configured ? 'A credencial do Autentique ainda não foi configurada no servidor.' :
    form.sandbox !== data.sandbox ? 'O ambiente mudou. Cancele e reabra o envio.' : '')
  const checking = !!result.uncertain
  const disabled = conflict || !data || !!unavailable || (!checking && !!issue)

  function cancel() {
    if (active.current) return
    update(data ? { ...form, sandbox: checking ? form.sandbox : data.sandbox } : draft,
      checking ? 'error' : 'skipped', result.receipt, checking ? uncertainMessage : undefined, checking)
    close()
  }

  async function submit() {
    if (active.current || disabled) return
    const controller = new AbortController()
    active.current = controller
    const timer = setTimeout(() => controller.abort(), 55000)
    const request = { ...form, title: form.title.trim(), signers: normalize(form.signers) }
    setDraft(request)
    setBusy(checking ? 'Conferindo o envio no Autentique…' : 'Enviando o PDF ao Autentique…')
    update(request, 'running', result.receipt, undefined, checking)
    try {
      const receipt = checking ? await check(result.key, request.sandbox, controller.signal)
        : await send(result, request, controller.signal)
      const sent = receipt.status === 'sent'
      const message = sent ? undefined : uncertainMessage
      setProblem(message)
      update(request, sent ? 'done' : 'error', receipt, message, !sent)
    } catch (e) {
      if (!checking && e instanceof ApiError && e.status === 422) {
        // Outra aba pode ter concluído o envio enquanto o editor estava aberto.
        const previous = await registered(result.key, controller.signal).catch(() => undefined)
        if (previous?.status === 'sent' && previous.sandbox === request.sandbox) {
          update(undefined, 'done', previous)
          return
        }
        setConflict(true)
      }
      const unknown = checking ? !(e instanceof ApiError && e.status === 404)
        : !(e instanceof ApiError && [400,401,403,413,415,422].includes(e.status))
      const message = e instanceof ApiError ? e.message : uncertainMessage
      setProblem(message)
      update(request, 'error', result.receipt, message, unknown)
    } finally { clearTimeout(timer); active.current = null; setBusy('') }
  }

  return <form className="grid min-h-0 grid-rows-[minmax(0,1fr)_auto]" onSubmit={e => { e.preventDefault(); void submit() }}>
    {busy ? <Working title={busy} /> : <>
      <div className={body}>
        <div className="flex flex-wrap items-center justify-between gap-2 rounded-lg bg-muted px-3 py-2">
          <div className="grid min-w-0 gap-1 wrap-anywhere">
            <strong>{result.name}.pdf</strong>
            <span className="text-muted-foreground">{processed.pageCount} {processed.pageCount === 1 ? 'página' : 'páginas'} · {
              money(result.invoice.valorTotal)}</span>
          </div>
          <Button variant="outline" asChild><a href={processedUrl} target="_blank" rel="noopener noreferrer">
            <ExternalLink />Visualizar documento</a></Button>
        </div>
        {error ? <div role="alert">{error} <Button type="button" variant="outline" onClick={retry}>Tentar novamente</Button></div>
          : !data ? <Skeleton className="h-64 w-full" aria-label="Carregando signatários" /> : <>
            <label className="grid gap-1 font-medium">Título no Autentique
              <Input required maxLength={150} className="h-10" disabled={checking || conflict} value={form.title}
                onChange={e => { setDraft({ ...form, title: e.target.value }); setProblem('') }} /></label>
            <fieldset disabled={checking || conflict} className="m-0 min-w-0 border-0 p-0">
              <legend className="font-semibold">Signatários · {form.sandbox ? 'Sandbox' : 'Produção'}</legend>
              <p className="mt-1 mb-0 text-muted-foreground">Convites simultâneos por e-mail. As alterações valem só para esta nota.</p>
              <People people={form.signers} options={data.signers}
                change={signers => { setDraft({ ...form, signers }); setProblem('') }} />
            </fieldset>
            {(unavailable || problem || issue) && <span role="status" className={unavailable || problem ? 'text-destructive' : 'text-muted-foreground'}>
              {unavailable || problem || issue}</span>}
          </>}
      </div>
      <div className={footer}>
        <Button type="button" variant="outline" onClick={cancel}>Cancelar</Button>
        <Button type="submit" disabled={disabled}><Send />{checking ? 'Conferir envio' : 'Enviar para assinatura'}</Button>
      </div>
    </>}
  </form>
}

export function SigningDialog(props: Props) {
  const { result, close, step = 'Etapa 3 de 5', finish = 'Finalizar processamento' } = props
  const done = result.receipt?.status === 'sent'
  const [sentOnOpen] = useState(done)
  const Icon = done ? CircleCheck : FilePenLine
  return <Dialog open>
    <DialogContent showCloseButton={false} onEscapeKeyDown={e => e.preventDefault()} onInteractOutside={e => e.preventDefault()}
      className="max-h-[94dvh] grid-rows-[auto_minmax(0,1fr)_auto] gap-0 overflow-hidden p-0 sm:max-w-3xl">
      <header className="flex items-center gap-3 border-b border-border px-5 py-4">
        <Icon className="shrink-0 text-(--action-ink)" />
        <div className="min-w-0">
          <DialogTitle>{done ? 'Envio confirmado' : 'Enviar para assinatura'}</DialogTitle>
          <DialogDescription className="m-0 mt-1 wrap-anywhere">NF-e {result.invoice.numero} · {result.invoice.fornecedor}</DialogDescription>
        </div>
        <span className="ml-auto shrink-0 text-xs font-semibold text-(--action-ink)">{step}</span>
      </header>
      {done ? <ReceiptView receipt={result.receipt!} close={close} enter={!sentOnOpen} finish={finish} /> : <SendForm {...props} />}
    </DialogContent>
  </Dialog>
}
