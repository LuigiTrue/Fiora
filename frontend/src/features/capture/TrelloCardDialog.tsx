import { useEffect, useRef, useState } from 'react'
import { CircleCheck, Columns3, ExternalLink, Plus, RefreshCw } from 'lucide-react'
import { ApiError } from '@/api/client'
import { completeChecklist, createCard, prepareCard, type CardPlan } from '@/api/trello'
import { paymentMarkers, paymentSuggestion } from '@/api/tracking'
import { checkMarkers, checkSolicitation } from '@/api/solicitations'
import { Button } from '@/components/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogTitle } from '@/components/ui/dialog'
import { Input } from '@/components/ui/input'
import { Skeleton } from '@/components/ui/skeleton'
import { Working } from './Processing'
import { cardTitle, dueDates, preview, quotationOptions } from './paymentTemplate'
import { syncDocuments } from './syncDocuments'
import type { Result, useWorkflow } from './workflow'

type Props = {
  result: Result
  update: ReturnType<typeof useWorkflow>['card']
  viewReceipt: () => void
  close: () => void
}

/** Troca o bloco entre os marcadores, ou acrescenta no fim. Devolve nulo se não couber na descrição do cartão. */
function withSection(description: string, start: string, end: string, block: string) {
  const from = description.indexOf(start)
  const to = from < 0 ? -1 : description.indexOf(end, from)
  const base = from >= 0 && to >= 0 ? (description.slice(0, from) + description.slice(to + end.length)).replace(/\n{3,}/g, '\n\n').trimEnd() : description
  const next = block ? base + '\n\n' + start + '\n' + block + '\n' + end : base
  return next.length <= 3000 ? next : null
}

const operations = {
  prepare: 'Copiando o cartão modelo do Trello…',
  create: 'Criando o cartão no Trello…',
  checklist: 'Conferindo o checklist do cartão…',
}

export function TrelloCardDialog({ result, update, viewReceipt, close }: Props) {
  const { key, receipt } = result
  const sandbox = receipt!.sandbox
  const [dates] = useState(() => dueDates(result))
  const [draft, setDraft] = useState(result.cardDraft)
  const [quotes] = useState(() => quotationOptions(result.additionalInfo))
  const [summary, setSummary] = useState('')
  const [plan, setPlan] = useState<CardPlan>()
  const [busy, setBusy] = useState(operations.prepare)
  const [error, setError] = useState('')
  const [check, setCheck] = useState(false)
  const [conference, setConference] = useState<{ quotation: string; text: string; busy?: boolean }>()
  const active = useRef<AbortController | null>(null)
  const card = plan?.card
  const partial = plan?.status === 'partial'
  const templates = plan?.templates?.length ? plan.templates : plan?.template ? [plan.template] : []
  const template = templates.find(t => t.id === draft?.templateId) ?? plan?.template
  const ready = plan?.status === 'ready' && template && draft && !check
  const valid = ready && (quotes.length < 2 && !draft.quotation || /^[0-9]{7}$/.test(draft.quotation)) && plan.lists.some(l => l.id === draft.listId) && draft.due &&
    draft.title.trim() && draft.title.length <= 512 && draft.description.trim() && draft.description.length <= 3000

  async function submit(action: keyof typeof operations, syncExisting = false) {
    if (active.current || (action === 'create' && !valid)) return
    const controller = new AbortController()
    active.current = controller
    const signal = AbortSignal.any([controller.signal, AbortSignal.timeout(45000)])
    setError('')
    setBusy(operations[action])
    if (action !== 'prepare') update('running', draft)
    try {
      const response = action === 'create' && draft
        ? await createCard(key, sandbox, draft, signal)
        : await (action === 'checklist' ? completeChecklist : prepareCard)(key, sandbox, signal)
      signal.throwIfAborted()
      setPlan(response)
      setCheck(response.status === 'unknown')
      if (response.status === 'created' && response.card) {
        update('done', draft, response.card)
        if (result.root && !result.destination) {
          setSummary('Cartão criado. Para sincronizar os documentos locais, use Retomar da pasta e selecione a subpasta da nota.')
          return
        }
        if (result.downloads && action === 'prepare' && !syncExisting) {
          setSummary('Cartão já criado. Use Sincronizar anexos para enviar os arquivos desta captura.')
          return
        }
        setBusy('Conferindo assinaturas e anexos…')
        const message = await syncDocuments(result.destination, { cardId: response.card.id },
          AbortSignal.any([controller.signal, AbortSignal.timeout(120000)]), result)
          .catch(e => e instanceof ApiError ? e.message : 'Sincronização interrompida. Confira os anexos e tente novamente.')
        setSummary(message)
      }
      else if (response.status === 'partial' || response.status === 'unknown') {
        const message = response.card
          ? 'O cartão existe, mas o checklist está pendente. Tente concluir apenas o checklist ou confira no Trello.'
          : 'Criação ainda não confirmada. Confira o quadro antes de prosseguir. O Fiora não enviará outro cartão.'
        setError(message)
        update('error', draft, undefined, message)
      } else if (response.template) {
        // Mantém o modelo escolhido antes, se ele ainda estiver ativo no quadro.
        const chosen = response.templates?.find(t => t.id === draft?.templateId) ?? response.template
        const fresh = preview(result, chosen, dates)
        const same = draft && draft.templateId === fresh.templateId && draft.taskIds.join() === fresh.taskIds.join()
        const next = same ? { ...draft } : fresh
        // Dados bancários das informações complementares, quando a NF trouxer. O operador revisa na descrição.
        if (!same && result.additionalInfo) {
          const payment = await paymentSuggestion(result.additionalInfo, signal).catch(() => undefined)
          const section = payment?.block ? '\n\n' + paymentMarkers.start + '\n' + payment.block + '\n' + paymentMarkers.end : ''
          if (section && next.description.length + section.length <= 3000) next.description += section
        }
        if (!same) next.description = await compare(next.quotation, next.description, signal)
        if (response.lists.length === 1) next.listId = response.lists[0].id
        else if (!response.lists.some(l => l.id === next.listId)) next.listId = ''
        next.labelIds = next.labelIds?.filter(id => response.labels.some(l => l.id === id)) ?? []
        setDraft(next)
        update('waiting', next)
      }
    } catch (e) {
      if (controller.signal.aborted) return
      const uncertain = action === 'create' && (!(e instanceof ApiError) || ![400, 401, 403, 422, 429].includes(e.status))
      const message = uncertain ? 'Confira se o cartão foi criado antes de continuar.' :
        e instanceof ApiError ? e.message : 'O Trello não respondeu. Tenta de novo em alguns segundos.'
      setError(message)
      setCheck(uncertain || action === 'prepare' || (e instanceof ApiError && e.status === 400))
      update('error', draft, undefined, message)
    } finally {
      if (active.current === controller) { active.current = null; setBusy('') }
    }
  }

  useEffect(() => {
    void submit('prepare')
    return () => { active.current?.abort(); active.current = null }
  }, [])

  /**
   * Confere a NF com a solicitação de compra da cotação e põe o resultado na descrição. A conferência também
   * registra a entrega no Fiora; repetir com a mesma NF substitui a anterior. Sem cotação ou sem XML, nada muda.
   */
  async function compare(quotation: string, description: string, signal?: AbortSignal) {
    if (!/^[0-9]{7}$/.test(quotation) || !result.files?.xml) {
      setConference(quotation ? undefined : { quotation, text: 'Informe a cotação para conferir a NF com a solicitação de compra.' })
      return description
    }
    setConference({ quotation, text: 'Conferindo com a solicitação de compra…', busy: true })
    try {
      const found = await checkSolicitation(key, quotation, new TextDecoder().decode(result.files.xml), signal)
      const next = withSection(description, checkMarkers.start, checkMarkers.end, found.block)
      setConference({ quotation, text: next == null ? found.message + ' A conferência não coube na descrição: confira em Pedidos de compras → SC.'
        : found.block ? found.message + ' O resultado está no fim da descrição.' : found.message })
      return next ?? description
    } catch (e) {
      if (signal?.aborted) throw e
      setConference({ quotation, text: e instanceof ApiError ? e.message : 'A conferência com a solicitação não respondeu. Tente de novo.' })
      return description
    }
  }

  async function recompare() {
    if (!draft || conference?.busy) return
    const quotation = draft.quotation
    const description = await compare(quotation, draft.description)
    setDraft(current => current && current.quotation === quotation ? { ...current, description } : current)
  }

  function change(quotation: string, due: string) {
    if (!draft || !template) return
    const automatic = draft.title === cardTitle(template.name, result, draft.quotation, draft.due)
    setDraft({ ...draft, quotation, due, title: automatic ? cardTitle(template.name, result, quotation, due) : draft.title })
  }

  function pick(id: string) {
    const next = templates.find(t => t.id === id)
    if (!draft || !plan || !next) return
    const fresh = preview(result, next, dates)
    setDraft({ ...fresh, quotation: draft.quotation, due: draft.due, listId: draft.listId,
      title: cardTitle(next.name, result, draft.quotation, draft.due),
      labelIds: fresh.labelIds?.filter(id => plan.labels.some(l => l.id === id)) ?? [] })
  }

  function leave(next: () => void) {
    if (active.current) return
    if (!card) update(error ? 'error' : 'skipped', draft, undefined, error)
    next()
  }

  return <Dialog open>
    <DialogContent showCloseButton={false} onEscapeKeyDown={e => e.preventDefault()} onInteractOutside={e => e.preventDefault()}
      className="max-h-[94dvh] min-w-0 grid-cols-[minmax(0,1fr)] grid-rows-[auto_minmax(0,1fr)_auto] gap-0 overflow-hidden p-0 sm:max-w-3xl">
      <header className="flex flex-wrap items-center gap-x-3 gap-y-1 border-b border-border px-5 py-4">
        <Columns3 className="shrink-0 text-(--action-ink)" />
        <div className="min-w-0 flex-[1_1_12rem]">
          <DialogTitle className="wrap-anywhere">{partial ? 'Checklist pendente' : card ? 'Cartão criado' : 'Criar cartão no Trello'}</DialogTitle>
          <DialogDescription className="m-0 mt-1 wrap-anywhere">NF-e {result.invoice.numero} · {result.invoice.fornecedor}</DialogDescription>
        </div>
        <span className="ml-auto shrink-0 text-xs font-semibold text-(--action-ink)">Etapa 5 de 5</span>
      </header>
      {busy ? <div aria-busy="true" className="overflow-y-auto">
        <Working title={busy} />
        {busy === operations.prepare && <div aria-hidden className="grid gap-3 px-5 pb-5">
          <Skeleton className="h-5 w-2/3" />
          <Skeleton className="h-11 w-full" />
          <Skeleton className="h-20 w-full" />
        </div>}
      </div> : <>
        <div className="grid min-w-0 gap-4 overflow-y-auto px-5 py-4">
          <div className="flex flex-wrap items-center justify-between gap-1 rounded-lg bg-muted px-3 py-2">
            <span className="flex items-center gap-2 text-sm font-medium text-(--action-ink)"><CircleCheck size={16} />
              {result.signing ? 'Envio para assinatura confirmado' : 'Nota já enviada para assinatura'}</span>
            <Button variant="ghost" onClick={() => leave(viewReceipt)}>Ver envio</Button>
          </div>
          {card ? <div className="grid gap-2 wrap-anywhere">
            <strong>{plan?.boardName}</strong>
            <span>{summary || 'Cartão registrado no Trello.'}</span>
          </div> : ready ? <>
            <div className="grid gap-1 wrap-anywhere text-sm">
              <span>Quadro · <strong>{plan?.boardName}</strong></span>
              <span className="text-muted-foreground">{sandbox
                ? 'O Autentique está em Sandbox. O cartão será publicado no quadro real do Trello.'
                : 'Os membros do quadro poderão ver as informações abaixo.'}</span>
            </div>
            <label className="grid min-w-0 gap-1 font-medium">Modelo do cartão
              <select required className="w-full" value={draft.templateId} disabled={templates.length < 2}
                onChange={e => pick(e.target.value)}>
                {templates.map(t => <option key={t.id} value={t.id}>{t.name}</option>)}
              </select>
              <span className="text-xs font-normal text-muted-foreground">{templates.length > 1
                ? 'Trocar o modelo refaz o título, a descrição, as etiquetas e o checklist.'
                : 'Só tem esse modelo ativo no quadro. Pra ter outra opção, marque outro cartão como modelo no Trello.'}</span>
            </label>
            <div className="grid gap-3 sm:grid-cols-[3fr_2fr_2fr]">
              <label className="grid min-w-0 gap-1 font-medium">Lista de destino
                <select required className="w-full" value={draft.listId} onChange={e => setDraft({ ...draft, listId: e.target.value })}>
                  <option value="">{plan.lists.length ? 'Selecione a lista' : 'Nenhuma lista ativa'}</option>
                  {plan.lists.map(l => <option key={l.id} value={l.id}>{l.name}</option>)}
                </select>
              </label>
              <label className="grid min-w-0 gap-1 font-medium">Nº da cotação
                <Input className="h-11" maxLength={7} inputMode="numeric" placeholder="7 dígitos" value={draft.quotation}
                  onChange={e => change(e.target.value.replace(/[^0-9]/g, ''), draft.due)} />
              </label>
              <label className="grid min-w-0 gap-1 font-medium">Vencimento do boleto
                <Input type="date" className="h-11" required list="nf-dates" value={draft.due} onChange={e => change(draft.quotation, e.target.value)} />
              </label>
            </div>
            {quotes.length > 1 && <div className="flex flex-wrap items-center gap-2 text-sm">
              Selecione a cotação ou informe outro número.
              {quotes.map(q => <Button size="sm" variant={draft.quotation === q ? 'secondary' : 'outline'}
                key={q} aria-pressed={draft.quotation === q} onClick={() => change(q, draft.due)}>{q}</Button>)}
            </div>}
            {draft.quotation && draft.quotation.length !== 7 && <span role="alert">Informe sete dígitos para a cotação.</span>}
            <datalist id="nf-dates">{dates.map(d => <option key={d} value={d} />)}</datalist>
            {dates.length > 0 && <div className="flex flex-wrap items-center gap-2 text-sm">
              <span>{dates.length > 1 ? 'Escolha a parcela do XML ou informe outra data.' : 'Confira a data do XML com o boleto.'}</span>
              {dates.map(d => <Button key={d} size="sm" variant="outline" onClick={() => change(draft.quotation, d)}>
                {d.split('-').reverse().join('/')}</Button>)}
            </div>}
            <label className="grid gap-1 font-medium">Título do cartão
              <textarea rows={2} className="field-sizing-content min-h-16 w-full resize-y font-sans rounded-lg border border-input bg-card px-3 py-2 text-sm" maxLength={512} required value={draft.title} onChange={e => setDraft({ ...draft, title: e.target.value })} />
            </label>
            {draft.title !== cardTitle(template.name, result, draft.quotation, draft.due) &&
              <Button className="justify-self-start" variant="outline" size="sm" onClick={() => setDraft({ ...draft,
                title: cardTitle(template.name, result, draft.quotation, draft.due) })}>Restaurar título do modelo</Button>}
            <label className="grid gap-1 font-medium">Descrição
              <textarea rows={5} required maxLength={3000} className="w-full resize-y font-sans rounded-lg border border-input bg-card px-3 py-2 text-sm font-normal"
                value={draft.description} onChange={e => setDraft({ ...draft, description: e.target.value })} />
            </label>
            {conference && <div role="status" aria-live="polite" className="flex flex-wrap items-center gap-2 text-sm text-muted-foreground">
              <span className="min-w-0 flex-[1_1_16rem] wrap-anywhere">{conference.text}</span>
              {!conference.busy && /^[0-9]{7}$/.test(draft.quotation) && conference.quotation !== draft.quotation &&
                <Button size="sm" variant="outline" onClick={() => void recompare()}>Conferir com a cotação {draft.quotation}</Button>}
            </div>}
            {!conference && /^[0-9]{7}$/.test(draft.quotation) && result.files?.xml &&
              <Button className="justify-self-start" size="sm" variant="outline" onClick={() => void recompare()}>Conferir com a solicitação de compra</Button>}
            {plan.labels.length > 0 && <fieldset className="m-0 min-w-0 border-0 p-0">
              <legend className="mb-2 font-medium">Etiquetas (opcional)</legend>
              <div className="flex flex-wrap gap-2">
                {plan.labels.map(label => {
                  const ids = draft.labelIds ?? []
                  const selected = ids.includes(label.id)
                  return <Button key={label.id} size="sm" variant={selected ? 'secondary' : 'outline'} aria-pressed={selected}
                    className="h-auto max-w-full py-1.5 whitespace-normal wrap-anywhere"
                    onClick={() => setDraft({ ...draft, labelIds: selected ? ids.filter(id => id !== label.id) : [...ids, label.id] })}>
                    {selected && <CircleCheck />}{label.name || label.color || 'Sem nome'}</Button>
                })}
              </div>
            </fieldset>}
            {!valid && <span className="text-sm text-muted-foreground">Confira a lista, a cotação, o vencimento, o título e a descrição.</span>}
            <span className="text-xs text-muted-foreground">{result.root && !result.destination
              ? 'Use Retomar da pasta para anexar documentos locais a este cartão.'
              : result.downloads
              ? 'O Fiora anexará os arquivos desta captura e a versão disponível do Autentique. Adicione outros documentos diretamente no Trello.'
              : 'Os documentos de “' + (result.destination?.name ?? result.name) + '” serão anexados ao cartão.'} Preencha o checklist no Trello após a conferência.</span>
          </> : null}
          {error && <div role="alert" className="text-sm text-destructive">{error}</div>}
        </div>
        <footer className="flex flex-wrap justify-end gap-2 border-t border-border px-5 py-3 [&>*]:max-w-full [&>*]:whitespace-normal">
          <Button variant="outline" onClick={() => leave(close)}>{card && !partial ? 'Finalizar processamento' : 'Agora não'}</Button>
          {card ? <Button asChild><a href={card.url} target="_blank" rel="noopener noreferrer"><ExternalLink />Abrir no Trello</a></Button>
            : ready ? <Button disabled={!valid} onClick={() => void submit('create')}><Plus />Criar cartão</Button>
              : <Button onClick={() => void submit('prepare')}>Conferir cartão</Button>}
          {card && !partial && <Button variant="outline" onClick={() => void submit('prepare', true)}><RefreshCw />Sincronizar anexos</Button>}
          {partial && <Button onClick={() => void submit('checklist')}>Concluir checklist</Button>}
        </footer>
      </>}
    </DialogContent>
  </Dialog>
}
