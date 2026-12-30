import { useEffect, useRef, useState } from 'react'
import { CircleCheck, ExternalLink, Paperclip, Plus, TriangleAlert } from 'lucide-react'
import { ApiError } from '@/api/client'
import { createOpmeCard, prepareOpmeCard, type OpmeCardPlan, type OpmeProcess } from '@/api/opme'
import { SectionPanel } from '@/components/fiora/shared'
import { Alert, AlertDescription, AlertTitle } from '@/components/ui/alert'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { Skeleton } from '@/components/ui/skeleton'
import { cardTitle } from '@/features/capture/paymentTemplate'
import { useRun } from '@/features/capture/supporting/shared'
import { date, money } from '@/lib/format'
import { kindNames, plain } from './names'
import { Progress } from './parts'
import { NextStep, type StepProps } from './StepParts'
import { attachPending } from './sync'

type Template = OpmeCardPlan['templates'][number]
type Draft = { listId: string; templateId: string; labelIds: string[]; title: string; description: string; due: string }

const subject = (process: OpmeProcess) => ({ name: process.supplier + ' ' + process.number, invoice: { numero: Number(process.number), fornecedor: process.supplier } })
const titleOf = (template: Template, process: OpmeProcess, due: string) => cardTitle(template.name, subject(process), '', due)
/** Mesmas linhas da descrição da Captura: é por elas que o Acompanhamento reconhece a nota. */
export const describe = (template: Template, process: OpmeProcess) => [template.description.trim(), 'Fornecedor: ' + process.supplier,
  'NF-e ' + process.number + ' · Série ' + process.series, process.issued && 'Emissão: ' + date(process.issued), process.total != null && 'Total: ' + money(process.total)].filter(Boolean).join('\n')

/** Etapa 3: cria o cartão com o modelo do OPME e anexa os documentos. Registro anterior avisa e pergunta, sem travar. */
export function CardStep({ flow, next }: StepProps) {
  const { process, opened, key } = flow
  const { busy, setBusy, problem, run } = useRun()
  const [plan, setPlan] = useState<OpmeCardPlan>()
  const [draft, setDraft] = useState<Draft>()
  const [accepted, setAccepted] = useState(false)
  const [warnings, setWarnings] = useState<string[]>([])
  const started = useRef(false)
  const card = process?.card
  const template = plan?.templates.find(t => t.id === draft?.templateId)
  const missing = process?.missing ?? []
  const absent = missing.filter(kind => !process?.documents.some(d => d.kind === kind && d.name))

  function show(response: OpmeCardPlan, current: OpmeProcess) {
    if (response.process) flow.setProcess(response.process)
    setPlan(response)
    const first = response.templates[0]
    if (first && !draft) {
      const due = current.due ?? ''
      setDraft({ listId: response.listId ?? (response.lists.length === 1 ? response.lists[0].id : ''), templateId: first.id, labelIds: first.labelIds.filter(id => response.labels.some(l => l.id === id)),
        due, title: titleOf(first, current, due), description: describe(first, current) })
    }
  }

  async function prepare() {
    setWarnings([])
    await run('Conferindo o quadro do Trello…', async signal => {
      // O cartão não depende das outras etapas: sem registro, ele nasce com os dados da nota.
      const current = process ?? await flow.save({}, signal)
      show(await prepareOpmeCard(current.key, signal), current)
    }, 60, 'O Trello não respondeu. Tente de novo em alguns segundos.')
  }
  useEffect(() => {
    if (started.current || !key) return
    started.current = true
    if (!card) void prepare()
    return () => { started.current = false }
  }, [key])

  async function attach(current: OpmeProcess, signal: AbortSignal) {
    if (!opened?.dir) { setWarnings(['A pasta do paciente não está aberta. Autorize a pasta e anexe os documentos.']); return }
    const result = await attachPending(current, opened.dir, signal, name => setBusy('Anexando ' + name + '…'))
    flow.setProcess(result.process)
    setWarnings(result.problems)
  }

  async function create(useCard?: string) {
    if (!draft || !process) return
    await run('Criando o cartão no Trello…', async signal => {
      let response: OpmeCardPlan
      try {
        response = await createOpmeCard({ key: process.key, listId: draft.listId, templateId: draft.templateId, taskIds: template?.tasks.map(t => t.id) ?? [], labelIds: draft.labelIds,
          title: draft.title.trim(), description: draft.description.trim(), due: draft.due || undefined, confirmed: accepted, useCard }, signal)
      } catch (error) {
        signal.throwIfAborted()
        if (error instanceof ApiError && error.status < 500) throw error
        // Sem resposta, o cartão pode ter sido criado: confira antes de oferecer outro.
        setAccepted(false)
        setPlan(undefined)
        throw new Error('O Trello não confirmou o cartão. Confira o quadro antes de criar outro.')
      }
      if (response.process) flow.setProcess(response.process)
      if (response.status !== 'criado' || !response.process) { setAccepted(false); setPlan(old => old && { ...old, status: response.status, notice: response.notice, card: response.card }); return }
      setPlan(undefined)
      await attach(response.process, signal)
    }, 300, 'O cartão não foi confirmado. Confira o quadro antes de criar outro.')
  }

  function pick(id: string) {
    const chosen = plan?.templates.find(t => t.id === id)
    if (!chosen || !draft || !process) return
    setDraft({ ...draft, templateId: id, labelIds: chosen.labelIds.filter(l => plan!.labels.some(x => x.id === l)), title: titleOf(chosen, process, draft.due), description: describe(chosen, process) })
  }
  function due(value: string) {
    if (!draft || !process) return
    const automatic = template && draft.title === titleOf(template, process, draft.due)
    setDraft({ ...draft, due: value, title: automatic ? titleOf(template, process, value) : draft.title })
  }

  const asking = !card && plan && !accepted && (plan.status === 'registro' || plan.status === 'encontrado')
  const valid = draft && template && draft.listId && draft.due && draft.title.trim() && draft.description.trim()
  return <SectionPanel title={card ? 'Cartão no Trello' : 'Criar o cartão no Trello'} description={plan && !card ? 'Quadro ' + plan.boardName + '. Quem participa dele vê estas informações.' : undefined}>
    <div className="opme-body">
      {!key && <Progress problem="Informe a chave de acesso na etapa Nota fiscal para criar o cartão." />}
      {card ? <>
        <p className="opme-done"><CircleCheck size={18} aria-hidden="true" /><span><strong>Cartão criado</strong>
          <small>{missing.length ? 'Falta anexar: ' + missing.map(kind => kindNames[kind]).join(', ') + '.' : 'Todos os documentos estão no cartão.'}</small></span>
          <Button size="sm" variant="outline" asChild><a href={card.url} target="_blank" rel="noopener noreferrer"><ExternalLink aria-hidden="true" />Abrir cartão</a></Button></p>
      </> : asking ? <Alert><TriangleAlert aria-hidden="true" />
        <AlertTitle>{plan.status === 'encontrado' ? 'Já existe um cartão desta nota. Deseja continuar?' : 'Já há um registro desta nota. Deseja continuar?'}</AlertTitle>
        <AlertDescription>
          <p>{plan.notice}{plan.status === 'encontrado' ? ' Você pode anexar os documentos nele ou criar outro.' : ' Nenhum cartão aberto foi identificado. Continuar cria um cartão novo.'}</p>
          <div className="opme-actions">{plan.card && <Button variant="outline" asChild><a href={plan.card.url} target="_blank" rel="noopener noreferrer"><ExternalLink aria-hidden="true" />Abrir cartão</a></Button>}
            <Button variant={plan.card ? 'outline' : 'default'} disabled={!!busy} onClick={() => setAccepted(true)}>{plan.card ? 'Criar outro cartão' : 'Continuar'}</Button>
            {plan.card && <Button disabled={!!busy} onClick={() => void create(plan.card!.id)}>Usar este cartão</Button>}</div>
        </AlertDescription></Alert>
      : plan && draft && process ? plan.templates.length ? <form id="opme-cartao" className="opme-stack" onSubmit={e => { e.preventDefault(); if (valid && !busy) void create() }}>
        {absent.length > 0 && <Alert role="status"><TriangleAlert aria-hidden="true" /><AlertTitle>Documentos pendentes</AlertTitle>
          <AlertDescription>Falta {absent.map(kind => kindNames[kind]).join(', ')}. O cartão pode ser criado agora; o que for salvo depois é anexado nele.</AlertDescription></Alert>}
        {!plan.templates.some(t => plain(t.name).includes('OPME')) && <Alert role="status"><TriangleAlert aria-hidden="true" /><AlertTitle>Modelo do OPME não encontrado</AlertTitle>
          <AlertDescription>O Fiora não achou no quadro um cartão modelo com OPME no nome, à vista ou oculto. Confira o modelo abaixo antes de criar o cartão.</AlertDescription></Alert>}
        <fieldset disabled={!!busy} className="opme-stack">
          <label className="opme-field">Modelo do cartão<select value={draft.templateId} onChange={e => pick(e.target.value)}>{plan.templates.map(t => <option key={t.id} value={t.id}>{t.name}</option>)}</select></label>
          <div className="opme-fields">
            <label className="opme-field">Lista de destino<select required value={draft.listId} onChange={e => setDraft({ ...draft, listId: e.target.value })}><option value="">Selecione a lista</option>
              {plan.lists.map(l => <option key={l.id} value={l.id}>{l.name}</option>)}</select></label>
            <label className="opme-field">Vencimento<Input type="date" required value={draft.due} onChange={e => due(e.target.value)} /></label>
          </div>
          <label className="opme-field">Título do cartão<textarea autoComplete="off" rows={3} required maxLength={512} value={draft.title} onChange={e => setDraft({ ...draft, title: e.target.value })} /></label>
          <label className="opme-field">Descrição<textarea autoComplete="off" rows={6} required maxLength={3000} value={draft.description} onChange={e => setDraft({ ...draft, description: e.target.value })} />
            {process.payment && <small>Os dados para pagamento entram no fim da descrição.</small>}</label>
          {plan.labels.length > 0 && <fieldset className="opme-labels"><legend>Etiquetas (opcional)</legend>{plan.labels.map(label => { const on = draft.labelIds.includes(label.id)
            return <Button key={label.id} type="button" size="sm" variant={on ? 'secondary' : 'outline'} aria-pressed={on} onClick={() => setDraft({ ...draft, labelIds: on ? draft.labelIds.filter(id => id !== label.id) : [...draft.labelIds, label.id] })}>
              {label.name || label.color || 'Sem nome'}</Button> })}</fieldset>}
        </fieldset>
      </form> : <Progress problem="O quadro não tem cartão modelo ativo. Marque o cartão do OPME como modelo no Trello e confira de novo." />
      : busy ? <div className="opme-stack" aria-hidden="true"><Skeleton className="opme-sk-field" /><Skeleton className="opme-sk-field" /><Skeleton className="opme-sk-block" /></div> : null}
      {warnings.length > 0 && !busy && <ul className="opme-problems" role="alert">{warnings.map(text => <li key={text}>{text}</li>)}</ul>}
      <Progress busy={busy} problem={problem} />
      <div className="opme-actions">
        {card && missing.length > absent.length && <Button disabled={!!busy} onClick={() => void run('Anexando os documentos…', signal => attach(process!, signal), 300, 'Os documentos não foram anexados. Tente de novo.')}><Paperclip aria-hidden="true" />Anexar pendentes</Button>}
        {!card && !asking && (plan?.templates.length ? <Button type="submit" form="opme-cartao" disabled={!!busy || !valid}><Plus aria-hidden="true" />Criar cartão</Button>
          : !busy && key && <Button variant="outline" onClick={() => void prepare()}>Conferir cartão</Button>)}
        <NextStep next={next} primary={!!card && missing.length === absent.length}>Ir para assinaturas</NextStep>
      </div>
    </div>
  </SectionPanel>
}
