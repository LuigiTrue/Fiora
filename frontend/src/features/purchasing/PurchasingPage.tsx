import { useCallback, useState, type FormEvent } from 'react'
import { Tabs } from 'radix-ui'
import { Link, useSearchParams } from 'react-router-dom'
import { ArrowLeft, ArrowRight, CheckCircle2, Clock3, Plus } from 'lucide-react'
import { createOrder, listOrders, type Order } from '@/api/purchasing'
import { registrations } from '@/api/imports'
import { readIndicators } from '@/api/indicators'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { PageTabList } from '@/components/ui/PageTabList'
import { Skeleton } from '@/components/ui/skeleton'
import { brasiliaDay, monthStatus } from '@/features/imports/model'
import { brl, date } from '@/features/stock/presentation'
import { useServiceRead } from '@/lib/useServiceRead'
import '@/features/stock/kits.css'
import { useDraft } from '@/lib/drafts'
import { DraftNote } from './DraftNote'
import { OrderReview } from './OrderReview'
import { Arrivals } from './Arrivals'
import { SolicitationArrivals } from './SolicitationArrivals'
import { SegmentedChoice } from '@/components/shared/SegmentedChoice'
import { PurchaseOrders } from './PurchaseOrders'
import './purchasing.css'

function Sources() {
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
          {!source.current && <Button asChild variant="outline" size="sm"><Link to="/DataUpdates">Atualizar</Link></Button>}</>}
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
    <Button type="button" variant="ghost" className="po-back" onClick={back}><ArrowLeft size={16} />Todos os pedidos</Button>
    <div className="po-create"><form className="stk-panel cfg-form" onSubmit={submit}>
      <h2>Dados do pedido</h2>
      <p className="po-caption">O Fiora calcula a necessidade dos próximos 30 dias nas quatro etapas (Medicamentos, Materiais, Higienização e Escritório), com o consumo diário, o saldo do último espelho, as perdas por validade e os preços importados. Ficam fora só os produtos marcados como <strong>Pedido pelo setor</strong> em Configurações → Estoques.</p>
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
        {state.saving && <p role="status" className="po-caption">Calculando as quatro etapas. Isso pode levar alguns segundos.</p>}
      </fieldset>
    </form><Sources /></div>
  </>
}

const money = (n: number | null | undefined) => n == null ? 'Indisponível' : brl(n)

type Situation = 'open' | 'done' | 'ocs' | 'acompanhamento'
// Valor de ?aba= de cada aba da lista; Em revisão é a aba sem parâmetro.
const situations: Record<Situation, string | null> = { open: null, done: 'aprovados', ocs: 'ocs', acompanhamento: 'acompanhamento' }
const situationOf = (aba: string | null): Situation =>
  (Object.keys(situations) as Situation[]).find(s => aba != null && situations[s] === aba) ?? 'open'

function Requests({ done, open }: { done: boolean; open: (id: string) => void }) {
  const read = useCallback((signal: AbortSignal) => listOrders(done, signal), [done])
  const { data, loading, error, retry } = useServiceRead(read)
  return loading ? <div className="po-orders" role="status"><span className="sr-only">Abrindo os pedidos…</span>{[1, 2, 3].map(i => <Skeleton key={i} className="po-sk-row" />)}</div>
    : error ? <><p role="alert">Falha ao consultar os pedidos. {error}</p><Button onClick={retry}>Tentar novamente</Button></>
    : data!.length === 0 ? <p className="po-caption po-empty" role="status">{done ? 'Nenhum pedido aprovado.' : 'Nenhum pedido em revisão. Sem novidade, por enquanto. Crie um pedido pra gerar as sugestões.'}</p>
    : <ul className="po-orders">{data!.map(order => <li key={order.id}><button type="button" onClick={() => open(order.id)}>
      <div><strong>{order.description}</strong><small>{order.owner} · criado em {date(order.created)}</small></div>
      <span>{order.complete ? 'Aprovado' : `${order.finishedStages} de ${order.stages} etapas concluídas`}</span>
      <span>{money(order.cost)}{order.partial && <small>parcial: há itens sem preço</small>}</span>
      <ArrowRight size={16} aria-hidden="true" />
    </button></li>)}</ul>
}

function Orders({ start, open, tab, setTab, followed, follow }: {
  start: () => void; open: (id: string) => void; tab: Situation; setTab: (tab: Situation) => void; followed: string | null; follow: (id: string | null) => void
}) {
  // O acompanhamento é um painel de gestão com os cartões da Ficha do produto: fica abaixo do quadro das abas, não dentro dele.
  const [source, setSource] = useState<'pedidos' | 'solicitacoes'>('pedidos')
  return <Tabs.Root value={tab} onValueChange={v => setTab(v as Situation)}>
    <section className="stk-panel"><header className="po-panel-head"><h2>Pedidos de compras</h2>
      <Button variant="outline" onClick={start}><Plus size={16} />Novo pedido</Button></header>
      <PageTabList label="Situação dos pedidos" tabs={[{ id: 'open', label: 'Em revisão' }, { id: 'done', label: 'Aprovados' }, { id: 'ocs', label: 'Ordens de compra' },
        { id: 'acompanhamento', label: 'Acompanhamento' }]} />
      <Tabs.Content value="open"><Requests done={false} open={open} /></Tabs.Content>
      <Tabs.Content value="done"><Requests done open={open} /></Tabs.Content>
      <Tabs.Content value="ocs"><PurchaseOrders /></Tabs.Content>
      {tab === 'acompanhamento' && <div className="po-arrivals-caption">
        <SegmentedChoice legend="Acompanhar" size="sm" value={source} onChange={setSource}
          options={[{ value: 'pedidos', label: 'Pedidos aprovados' }, { value: 'solicitacoes', label: 'Solicitações do MV' }]} />
        <p className="po-caption">{source === 'pedidos' ? 'Chegada dos produtos dos pedidos aprovados, pelo que as notas fiscais registraram em Registro de Produtos.'
          : 'Chegada dos produtos das solicitações de compra do Soul MV, pelas entradas importadas do Soul MV, pelas NFs conferidas e pelo Registro de Produtos.'}</p>
      </div>}
    </section>
    <Tabs.Content value="acompanhamento">{source === 'pedidos' ? <Arrivals request={followed} choose={follow} open={open} /> : <SolicitationArrivals />}</Tabs.Content>
  </Tabs.Root>
}

export default function PurchasingPage() {
  // O pedido aberto fica no endereço (?pedido=…&aba=…): o atalho para Configurações volta direto para ele.
  const [params, setParams] = useSearchParams()
  const id = params.get('pedido')
  const [creating, setCreating] = useState(false)
  const [created, setCreated] = useState<Order>()
  // Na lista, a aba e o pedido acompanhado vêm do endereço (?aba=…&acompanhar=…), inclusive quando um link de outra tela os muda.
  // Ao abrir um pedido, a lista de origem fica guardada para o botão de voltar.
  const [origin, setOrigin] = useState<{ tab: Situation; followed: string | null }>({ tab: 'open', followed: null })
  const tab = id ? origin.tab : situationOf(params.get('aba'))
  const followed = id ? origin.followed : params.get('acompanhar')
  const listParams = (situation: Situation, request: string | null): Record<string, string> => {
    const aba = situations[situation]
    return !aba ? {} : situation === 'acompanhamento' && request ? { aba, acompanhar: request } : { aba }
  }
  function open(order: string, initial?: Order) {
    if (!id) setOrigin({ tab, followed })
    setCreating(false)
    setCreated(initial)
    setParams({ pedido: order })
  }
  function list() {
    setCreating(false)
    setCreated(undefined)
    setParams(listParams(origin.tab, origin.followed))
  }
  return <div className="stk-page po-page">
    {id ? <OrderReview key={id} id={id} initial={created?.id === id ? created : undefined} back={list}
      tab={params.get('aba') ?? undefined} onTab={aba => setParams({ pedido: id, aba }, { replace: true })} />
      : creating ? <CreateOrder back={() => setCreating(false)} created={order => open(order.id, order)} />
      : <Orders tab={tab} setTab={next => setParams(listParams(next, followed), { replace: true })} followed={followed}
        follow={request => setParams(listParams('acompanhamento', request), { replace: true })} start={() => setCreating(true)} open={order => open(order)} />}
  </div>
}
