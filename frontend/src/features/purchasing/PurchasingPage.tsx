import { useCallback, useState, type FormEvent } from 'react'
import { Tabs } from 'radix-ui'
import { Link, Navigate, useSearchParams } from 'react-router-dom'
import { ArrowLeft, ArrowRight, CheckCircle2, Clock3, Plus, Trash2 } from 'lucide-react'
import { createOrder, deleteOrder, listOrders, type Order, type OrderSummary } from '@/api/purchasing'
import { registrations } from '@/api/imports'
import { useAccess } from '@/auth/SessionProvider'
import { readIndicators } from '@/api/indicators'
import { PageActions } from '@/components/layout/PageActions'
import { useNotifications } from '@/components/layout/Notifications'
import { Button } from '@/components/ui/button'
import { Dialog, DialogClose, DialogContent, DialogDescription, DialogTitle, DialogTrigger } from '@/components/ui/dialog'
import { Input } from '@/components/ui/input'
import { ProductScope } from '@/components/shared/ProductScope'
import { PageTabList } from '@/components/ui/PageTabList'
import { Skeleton } from '@/components/ui/skeleton'
import { brasiliaDay, monthStatus } from '@/features/imports/model'
import { brl, date } from '@/features/stock/presentation'
import { plural } from '@/lib/format'
import { useLatest } from '@/lib/useLatest'
import { useServiceRead } from '@/lib/useServiceRead'
import '@/features/stock/kits.css'
import { useDraft } from '@/lib/drafts'
import { DraftNote } from './DraftNote'
import { OrderReview } from './OrderReview'
import { keepScope } from '@/lib/productScope'
import { deliveriesHref } from '@/modules'
import { Solicitations } from './Solicitations'
import { SuggestionTag } from './SuggestionTag'
import './purchasing.css'

function Sources() {
  const { opens } = useAccess()
  const consumption = useServiceRead(registrations)
  const readStock = useCallback((signal: AbortSignal) => readIndicators('', signal), [])
  const stock = useServiceRead(readStock)
  const today = brasiliaDay()
  const month = today.slice(0, 7)
  const matches = consumption.data?.filter(row => row.kind === 0 && row.month?.startsWith(month))
  const record = matches?.find(row => row.status === 2) ?? matches?.[0]
  const status = monthStatus(record, month, today)
  const sources = [
    { name: 'Estoque', loading: stock.loading, error: stock.error, retry: stock.retry, current: Boolean(stock.data?.updated),
      detail: stock.data?.updated ? 'Espelho de ' + date(stock.data.updated) : 'Sem espelho importado' },
    { name: 'Consumo', loading: consumption.loading, error: consumption.error, retry: consumption.retry, current: status === 'Importado',
      detail: status + (record?.through ? ' · até ' + date(record.through) : '') },
  ]
  return <section className="stk-panel po-sources"><h2>Atualização das bases</h2>
    {sources.map(source => {
      const Icon = source.current ? CheckCircle2 : Clock3
      return <div className="po-source" key={source.name} aria-busy={source.loading}>
        {source.loading ? <span>Consultando {source.name.toLowerCase()}…</span> : source.error ? <>
          <span role="alert">Falha ao consultar {source.name.toLowerCase()}. {source.error}</span>
          <Button variant="outline" size="sm" onClick={source.retry}>Tentar novamente</Button></> : <>
          <Icon size={19} aria-hidden="true" /><div><b>{source.name}</b>
            <small>{source.detail}</small></div>
          {!source.current && opens('/DataUpdates') && <Button asChild variant="outline" size="sm"><Link to="/DataUpdates">Atualizar</Link></Button>}</>}
      </div>
    })}<small>As bases são atualizadas em Atualização de dados.</small>
  </section>
}

// Data e hora locais no formato do campo datetime-local (aaaa-mm-ddThh:mm).
const localNow = () => { const d = new Date(); d.setMinutes(d.getMinutes() - d.getTimezoneOffset()); return d.toISOString().slice(0, 16) }

function CreateOrder({ back, created }: { back: () => void; created: (order: Order) => void }) {
  // O formulário fica em rascunho até criar o pedido. O id do rascunho mantém a criação idempotente.
  const blank = () => ({ id: crypto.randomUUID(), description: '', reference: brasiliaDay(), notes: '', transfers: '' })
  const { value: form, set: setForm, restored, clear } = useDraft('pedido:novo', blank)
  const [state, setState] = useState<{ saving: boolean; error?: string }>({ saving: false })
  async function submit(event: FormEvent) {
    event.preventDefault()
    setState({ saving: true })
    // O campo datetime-local vem na hora do navegador; a API recebe o instante com fuso.
    try {
      const order = await createOrder({ id: form.id, reference: form.reference, description: form.description.trim(), notes: form.notes.trim(),
        transfersCheckedAt: new Date(form.transfers).toISOString() })
      clear(blank())
      created(order)
    }
    catch (error) { setState({ saving: false, error: error instanceof Error ? error.message : 'O pedido não foi criado. Confere a conexão e tenta de novo.' }) }
  }
  return <>
    <Button type="button" variant="ghost" className="po-back" onClick={back}><ArrowLeft size={16} />Todas as sugestões</Button>
    <div className="po-create"><form className="stk-panel cfg-form" onSubmit={submit}>
      <h2>Dados do pedido</h2>
      <p className="po-caption">O Fiora calcula a necessidade dos próximos 30 dias e separa o pedido por <strong>Tipo</strong> de produto, como em Configurações → Classificação. Usa o consumo diário, o saldo do último espelho, as perdas por validade e os preços importados. Ficam fora só os produtos marcados como <strong>Pedido pelo setor</strong> em Configurações → Estoques.</p>
      {restored && <DraftNote discard={() => clear(blank())} />}
      <fieldset disabled={state.saving}>
        <label className="cfg-field">Nome do pedido<Input name="description" required maxLength={200} value={form.description}
          onChange={e => setForm({ ...form, description: e.target.value })} placeholder="Ex.: Pedido mensal de janeiro" /></label>
        <label className="cfg-field">Data de referência<Input name="reference" type="date" required max={brasiliaDay()} value={form.reference}
          onChange={e => setForm({ ...form, reference: e.target.value })} /></label>
        <label className="cfg-field">Transferências em aberto conferidas em<Input name="transfers" type="datetime-local" required
          max={localNow()} value={form.transfers} aria-describedby="po-transfers-help" onChange={e => setForm({ ...form, transfers: e.target.value })} />
          <small id="po-transfers-help" className="po-caption">No Soul MV, receba ou confira as transferências em aberto (M_RECEB_TRANSFERENCIA) antes de gerar o espelho. Informe quando terminou.</small></label>
        <label className="cfg-field">Observações (opcional)<textarea className="po-notes" name="notes" rows={3} maxLength={1000} value={form.notes}
          onChange={e => setForm({ ...form, notes: e.target.value })} /></label>
        {state.error && <p role="alert" className="stk-error">{state.error}</p>}
        <footer className="cfg-actions"><Button type="submit">{state.saving ? 'Gerando sugestões…' : <>Criar e gerar sugestões <ArrowRight size={16} /></>}</Button></footer>
        {state.saving && <p role="status" className="po-caption">Calculando cada tipo de produto. Isso pode levar alguns segundos.</p>}
      </fieldset>
    </form><Sources /></div>
  </>
}

const money = (n: number | null | undefined) => n == null ? 'Indisponível' : brl(n)

type Situation = 'open' | 'sc'
// Valor de ?aba= de cada aba da lista; Sugestões é a aba sem parâmetro. `ocs` é o endereço antigo da aba de SCs e `aprovados`, o da
// lista que se juntou a Sugestões.
const situations: Record<Situation, string | null> = { open: null, sc: 'sc' }
/** Só valem as abas liberadas: sem os pedidos, a lista abre nas SCs; sem as SCs, em Sugestões. */
const situationOf = (aba: string | null, orders: boolean, requests: boolean): Situation =>
  requests && (!orders || aba === 'sc' || aba === 'ocs') ? 'sc' : 'open'

function Delete({ order, done }: { order: OrderSummary; done: () => void }) {
  const { notify } = useNotifications()
  async function remove() {
    try {
      await deleteOrder(order.id)
      notify(`Sugestão “${order.description}” apagada.`)
      done()
    } catch (e) { notify(e instanceof Error ? e.message : 'A sugestão não foi apagada. Tente de novo.') }
  }
  return <Dialog><DialogTrigger asChild><Button variant="ghost" size="icon" aria-label={'Apagar a sugestão ' + order.description}><Trash2 aria-hidden="true" /></Button></DialogTrigger>
    <DialogContent><DialogTitle>Apagar a sugestão “{order.description}”?</DialogTitle>
      <DialogDescription>Os produtos, cálculos e ajustes dela são apagados e não voltam. As SCs vinculadas e o acompanhamento das entregas continuam como estão.</DialogDescription>
      <footer className="po-confirm"><DialogClose asChild><Button variant="outline">Manter sugestão</Button></DialogClose>
        <DialogClose asChild><Button variant="destructive" onClick={() => void remove()}>Apagar sugestão</Button></DialogClose></footer>
    </DialogContent></Dialog>
}

function Requests({ open }: { open: (id: string) => void }) {
  const canEdit = useAccess().can('PurchasingEdit')
  const { data: first, loading, error, retry } = useServiceRead(listOrders)
  // Apagar relê a lista sem trocar tudo pelo Skeleton.
  const data = useLatest(first)
  return !data && loading ? <div className="po-orders" role="status"><span className="sr-only">Abrindo as sugestões…</span>{[1, 2, 3].map(i => <Skeleton key={i} className="po-sk-row" />)}</div>
    : error ? <><p role="alert">Falha ao consultar as sugestões. {error}</p><Button onClick={retry}>Tentar novamente</Button></>
    : data!.length === 0 ? <p className="po-caption po-empty" role="status">{'Nenhuma sugestão por aqui.' + (canEdit ? ' Crie um pedido pra gerar a primeira.' : '')}</p>
    : <ul className="po-orders">{data!.map(order => <li key={order.id}><button type="button" className="po-order-row" onClick={() => open(order.id)}>
      <span><strong>{order.description}</strong><small>{order.owner} · criada em {date(order.created)} · {order.complete ? 'revisão concluída' : `${order.finishedStages} de ${order.stages} tipos concluídos`}</small></span>
      <span><SuggestionTag status={order.status} />{order.approved + order.pending > 0 && <small>{order.approved} de {plural(order.approved + order.pending, 'produto')} na SC</small>}</span>
      <span>{money(order.cost)}{order.partial && <small>parcial: há itens sem preço</small>}</span>
      <ArrowRight size={16} aria-hidden="true" />
    </button>{canEdit && <Delete order={order} done={retry} />}</li>)}</ul>
}

function Orders({ start, open, tab, setTab }: { start: () => void; open: (id: string) => void; tab: Situation; setTab: (tab: Situation) => void }) {
  const { can } = useAccess()
  const orders = can('PurchasingView')
  // Só as SCs: uma aba sozinha não escolhe nada, e o título da tela já diz do que se trata.
  if (!orders) return <section className="stk-panel"><ProductScope><Solicitations /></ProductScope></section>
  return <Tabs.Root value={tab} onValueChange={v => setTab(v as Situation)}>
    {can('PurchasingEdit') && <PageActions><Button onClick={start}><Plus size={16} aria-hidden="true" />Novo pedido</Button></PageActions>}
    <section className="stk-panel">
      <PageTabList label="Sugestões e solicitações" tabs={[{ id: 'open', label: 'Sugestões' },
        ...(can('SolicitationsView') ? [{ id: 'sc', label: 'Solicitações de Compras (SC)' }] : [])]} />
      <Tabs.Content value="open"><Requests open={open} /></Tabs.Content>
      <Tabs.Content value="sc"><ProductScope><Solicitations /></ProductScope></Tabs.Content>
    </section>
  </Tabs.Root>
}

export default function PurchasingPage() {
  // O pedido aberto fica no endereço (?pedido=…&aba=…): o atalho para Configurações volta direto para ele.
  const [params, setParams] = useSearchParams()
  const { can } = useAccess()
  const id = params.get('pedido')
  const [creating, setCreating] = useState(false)
  const [created, setCreated] = useState<Order>()
  // Ao abrir um pedido, a aba de origem fica guardada para o botão de voltar.
  const [origin, setOrigin] = useState<Situation>('open')
  const tab = id ? origin : situationOf(params.get('aba'), can('PurchasingView'), can('SolicitationsView'))
  const listParams = (situation: Situation): Record<string, string> => { const aba = situations[situation]; return aba ? { aba } : {} }
  function open(order: string, initial?: Order) {
    if (!id) setOrigin(tab)
    setCreating(false)
    setCreated(initial)
    setParams(keepScope(params, { pedido: order }))
  }
  function list() {
    setCreating(false)
    setCreated(undefined)
    setParams(keepScope(params, listParams(origin)))
  }
  // Endereço da antiga aba Acompanhamento, que virou tela própria.
  if (!id && params.get('aba') === 'acompanhamento') return <Navigate replace to={deliveriesHref()} />
  return <div className="stk-page po-page">
    {id ? <OrderReview key={id} id={id} initial={created?.id === id ? created : undefined} back={list}
      tab={params.get('aba') ?? undefined} onTab={aba => setParams(keepScope(params, { pedido: id, aba }), { replace: true })} />
      : creating ? <CreateOrder back={() => setCreating(false)} created={order => open(order.id, order)} />
      : <Orders tab={tab} setTab={next => setParams(keepScope(params, listParams(next)), { replace: true })} start={() => setCreating(true)} open={order => open(order)} />}
  </div>
}
