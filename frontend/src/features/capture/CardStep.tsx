import { useEffect, useState } from 'react'
import { CircleCheck, ExternalLink, Plus, RefreshCw, TriangleAlert } from 'lucide-react'
import { ApiError } from '@/api/client'
import { checkMarkers, checkSolicitation } from '@/api/solicitations'
import { paymentMarkers, paymentSuggestion } from '@/api/tracking'
import type { CardPlan } from '@/api/trello'
import { SectionPanel } from '@/components/fiora/shared'
import { Alert, AlertDescription, AlertTitle } from '@/components/ui/alert'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { Skeleton } from '@/components/ui/skeleton'
import { Progress } from '@/features/opme/parts'
import { date } from '@/lib/format'
import { cardDescription, cardTitle, dueDates, quotationOf, quotationOptions, withSection } from './paymentTemplate'
import type { CardState } from './useCard'
import type { NoteState, StepProps } from './useNote'

/** Pergunta feita quando a nota pesquisada já tem cartão ou registro. Aparece uma vez, na etapa em que a pessoa estiver. */
export function ExistingCard({ card, accept }: { card: CardState; accept: () => void }) {
  const { plan, busy } = card
  if (!plan) return null
  const found = plan.card
  return <Alert><TriangleAlert aria-hidden="true" />
    <AlertTitle>{found ? 'Já existe um cartão cadastrado para esta nota. Deseja continuar?' : 'Já há um registro desta nota. Deseja continuar?'}</AlertTitle>
    <AlertDescription>
      <p>{found ? 'Você pode continuar com ele ou criar outro. No cartão novo entram só os documentos com todas as assinaturas no Autentique.'
        : plan.notice + ' Nenhum cartão aberto foi identificado. Continuar permite criar um novo.'}</p>
      {/* O aviso padrão repete o título; os demais (nota paga, cartão arquivado) aparecem por inteiro. */}
      {found && plan.notice && !/^Já existe um cartão cadastrado para esta nota no Trello\.$/.test(plan.notice) && <p>{plan.notice.replace('Já existe um cartão cadastrado para esta nota no Trello. ', '')}</p>}
    </AlertDescription>
    <div className="opme-actions col-start-2 mt-2">
      {found && <Button variant="outline" asChild><a href={found.url} target="_blank" rel="noopener noreferrer"><ExternalLink aria-hidden="true" />Abrir cartão</a></Button>}
      <Button variant={found ? 'outline' : 'default'} disabled={!!busy} onClick={accept}>{found ? 'Criar outro cartão' : 'Continuar'}</Button>
      {found && <Button disabled={!!busy} onClick={() => void card.use(found)}>Usar este cartão</Button>}
    </div>
  </Alert>
}

/** Etapa 4: cria o cartão pelo modelo do quadro e leva os documentos da nota. */
export function CardStep({ note }: StepProps) {
  const { result, card } = note
  const { plan, busy, problem, partial } = card
  const link = result.card
  const form = !link && !card.asking && plan && plan.status !== 'created'
  return <SectionPanel title={link ? 'Cartão no Trello' : 'Criar o cartão no Trello'} description={plan && !link ? 'Quadro ' + plan.boardName + '. Quem participa dele vê estas informações.' : undefined}>
    <div className="opme-body">
      {link ? <>
        <p className="opme-done"><CircleCheck size={18} aria-hidden="true" /><span><strong>{partial ? 'Cartão criado, checklist pendente' : 'Cartão vinculado a esta nota'}</strong>
          {card.summary && <small role="status">{card.summary}</small>}</span>
          <Button size="sm" variant="outline" asChild><a href={link.url} target="_blank" rel="noopener noreferrer"><ExternalLink aria-hidden="true" />Abrir cartão</a></Button></p>
      </> : card.asking ? <ExistingCard card={card} accept={card.accept} />
        : form ? plan.templates?.length ? <CardForm note={note} plan={plan} />
          : <Progress problem="O quadro não tem cartão modelo ativo. Marque um cartão como modelo no Trello e confira de novo." />
        : busy || !card.ready && !note.settings.error ? <div className="opme-stack" aria-hidden="true"><Skeleton className="opme-sk-field" /><Skeleton className="opme-sk-field" /><Skeleton className="opme-sk-block" /></div> : null}
      {card.warnings.length > 0 && !busy && <ul className="opme-problems" role="alert">{card.warnings.map(text => <li key={text}>{text}</li>)}</ul>}
      <Progress busy={busy} problem={problem || (!link && note.settings.error ? note.settings.error : '')} />
      {link ? <div className="opme-actions">
        <Button variant="outline" disabled={!!busy} onClick={() => void card.synchronize()}><RefreshCw aria-hidden="true" />Sincronizar anexos</Button>
        {partial ? <Button disabled={!!busy} onClick={() => void card.finish()}>Concluir checklist</Button> : <Button disabled><CircleCheck aria-hidden="true" />Cartão criado</Button>}
      </div> : !card.ready && note.settings.error ? <div className="opme-actions"><Button variant="outline" onClick={note.settings.retry}>Tentar de novo</Button></div>
        : !card.asking && !form && !busy && card.ready && <div className="opme-actions"><Button variant="outline" onClick={() => void card.prepare()}>Conferir cartão</Button></div>}
    </div>
  </SectionPanel>
}

type Conference = { quotation: string; text: string; block?: string | null; busy?: boolean }

function CardForm({ note, plan }: { note: NoteState; plan: CardPlan }) {
  const { result, patch, card } = note
  const templates = plan.templates ?? []
  const quotation = quotationOf(result)
  const dates = dueDates(result)
  const quotes = quotationOptions(result.additionalInfo)
  const [templateId, setTemplateId] = useState(templates[0].id)
  const template = templates.find(t => t.id === templateId) ?? templates[0]
  const [listId, setListId] = useState(plan.lists.length === 1 ? plan.lists[0].id : '')
  const [labels, setLabels] = useState<string[]>()
  const [due, setDue] = useState(dates.length === 1 ? dates[0] : '')
  // Vazios enquanto valem os textos do modelo: eles acompanham o fornecedor, a cotação e o vencimento.
  const [title, setTitle] = useState<string>()
  const [description, setDescription] = useState<string>()
  const [payment, setPayment] = useState<string | null>()
  const [conference, setConference] = useState<Conference>()
  const labelIds = (labels ?? template.labelIds).filter(id => plan.labels.some(l => l.id === id))
  const ownTitle = cardTitle(template.name, result, quotation, due)
  const parts = (base: string) => { const paid = withSection(base, paymentMarkers, payment) ?? base; return withSection(paid, checkMarkers, conference?.block) ?? paid }
  const heading = title ?? ownTitle
  const text = description ?? parts(cardDescription(result, template))
  const cut = conference?.block && !text.includes(checkMarkers.start)
  const numbered = /^[0-9]{7}$/.test(quotation)
  const valid = plan.lists.some(l => l.id === listId) && due && heading.trim() && text.trim() && (numbered || !quotation && quotes.length < 2) && !!result.invoice.fornecedor.trim()

  // Dados bancários das informações complementares, quando a nota trouxer. A pessoa revisa na descrição.
  useEffect(() => {
    const controller = new AbortController()
    if (result.additionalInfo) paymentSuggestion(result.additionalInfo, controller.signal).then(found => setPayment(found.block)).catch(() => undefined)
    return () => controller.abort()
  }, [result.additionalInfo])

  /**
   * Confere a NF com a solicitação de compra da cotação e põe o resultado na descrição. A conferência também registra a entrega no
   * Fiora; repetir com a mesma NF substitui a anterior.
   */
  async function compare(signal?: AbortSignal) {
    if (!numbered) return setConference(undefined)
    if (!result.files.xml) return setConference({ quotation, text: 'Sem o XML, a NF não é conferida com a solicitação de compra. Gere a nota no Portal Danfe para conferir.' })
    setConference({ quotation, text: 'Conferindo com a solicitação de compra…', busy: true })
    try {
      const found = await checkSolicitation(result.key, quotation, new TextDecoder().decode(result.files.xml), signal)
      setConference({ quotation, block: found.block, text: found.message })
      setDescription(old => old && (withSection(old, checkMarkers, found.block) ?? old))
    } catch (error) {
      if (!signal?.aborted) setConference({ quotation, text: error instanceof ApiError ? error.message : 'A conferência com a solicitação não respondeu. Tente de novo.' })
    }
  }
  useEffect(() => {
    const controller = new AbortController()
    void compare(controller.signal)
    return () => controller.abort()
  }, [])

  const quote = (value: string) => patch({ quotationNumber: value })
  const stale = numbered && !conference?.busy && conference?.quotation !== quotation
  return <form className="opme-stack" onSubmit={e => {
    e.preventDefault()
    if (valid && !card.busy) void card.create({ listId, labelIds, title: heading.trim(), description: text.trim(), due, templateId: template.id, taskIds: template.tasks.map(t => t.id), checkedIds: [], quotation })
  }}>
    {card.sandbox && <p className="sd-caption">O Autentique está em Sandbox, mas o cartão é criado no quadro real do Trello.</p>}
    <fieldset disabled={!!card.busy} className="opme-stack">
      <label className="opme-field">Modelo do cartão<select value={template.id} disabled={templates.length < 2} onChange={e => { setTemplateId(e.target.value); setLabels(undefined); setTitle(undefined); setDescription(undefined) }}>
        {templates.map(t => <option key={t.id} value={t.id}>{t.name}</option>)}</select>
        {templates.length > 1 && <small>Trocar o modelo refaz o título, a descrição, as etiquetas e o checklist.</small>}</label>
      <div className="opme-fields">
        <label className="opme-field">Lista de destino<select required value={listId} onChange={e => setListId(e.target.value)}><option value="">{plan.lists.length ? 'Selecione a lista' : 'Nenhuma lista ativa'}</option>
          {plan.lists.map(l => <option key={l.id} value={l.id}>{l.name}</option>)}</select></label>
        <label className="opme-field">Número da cotação<Input autoComplete="off" inputMode="numeric" maxLength={7} placeholder="7 números" value={quotation} aria-invalid={!!quotation && !numbered}
          onChange={e => quote(e.target.value.replace(/[^0-9]/g, ''))} />{!!quotation && !numbered && <small data-warning>A cotação tem 7 números.</small>}</label>
        <label className="opme-field">Vencimento do boleto<Input type="date" required value={due} onChange={e => setDue(e.target.value)} />
          {dates.length > 0 && <small>{dates.length > 1 ? 'A nota tem mais de uma parcela.' : 'Confira com o boleto.'}</small>}</label>
      </div>
      {quotes.length > 1 && <Picks legend="Cotações citadas na nota" options={quotes.map(q => [q, q])} value={quotation} pick={quote} />}
      {dates.length > 1 && <Picks legend="Parcelas da nota" options={dates.map(d => [d, date(d)])} value={due} pick={setDue} />}
      <label className="opme-field">Título do cartão<textarea autoComplete="off" rows={2} required maxLength={512} value={heading} onChange={e => setTitle(e.target.value)} /></label>
      {title !== undefined && title !== ownTitle && <Button className="justify-self-start" size="sm" variant="ghost" onClick={() => setTitle(undefined)}>Restaurar título do modelo</Button>}
      <label className="opme-field">Descrição<textarea autoComplete="off" rows={7} required maxLength={3000} value={text} onChange={e => setDescription(e.target.value)} /></label>
      {(conference || stale) && <div className="nf-place"><p role="status" className="sd-caption">{conference ? conference.text + (cut ? ' O resultado não coube na descrição: confira em Pedidos de compras.' : conference.block ? ' O resultado está no fim da descrição.' : '')
        : 'A nota ainda não foi conferida com a solicitação de compra.'}</p>
        {stale && <Button size="sm" variant="outline" onClick={() => void compare()}>Conferir cotação {quotation}</Button>}</div>}
      {plan.labels.length > 0 && <fieldset className="opme-labels"><legend>Etiquetas (opcional)</legend>{plan.labels.map(label => { const on = labelIds.includes(label.id)
        return <Button key={label.id} type="button" size="sm" variant={on ? 'secondary' : 'outline'} aria-pressed={on} onClick={() => setLabels(on ? labelIds.filter(id => id !== label.id) : [...labelIds, label.id])}>
          {label.name || label.color || 'Sem nome'}</Button> })}</fieldset>}
    </fieldset>
    <p className="sd-caption">{card.another ? 'Só entram no cartão os documentos assinados por todos' + (result.root || result.destination ? ' e os demais arquivos da pasta da nota.' : '.')
      : result.root || result.destination ? 'Os documentos da pasta da nota e as versões assinadas por todos seguem para o cartão.' : 'Os arquivos desta captura e as versões assinadas por todos seguem para o cartão.'}</p>
    <div className="opme-actions">
      {!valid && <small className="nf-hint">{result.invoice.fornecedor.trim() ? 'Preencha a lista e o vencimento, e confira a cotação.' : 'Informe o fornecedor na etapa Nota fiscal.'}</small>}
      <Button type="submit" disabled={!!card.busy || !valid}><Plus aria-hidden="true" />Criar cartão</Button>
    </div>
  </form>
}

function Picks({ legend, options, value, pick }: { legend: string; options: [string, string][]; value: string; pick: (value: string) => void }) {
  return <fieldset className="opme-labels"><legend>{legend}</legend>{options.map(([id, label]) =>
    <Button key={id} type="button" size="sm" variant={value === id ? 'secondary' : 'outline'} aria-pressed={value === id} onClick={() => pick(id)}>{label}</Button>)}</fieldset>
}
