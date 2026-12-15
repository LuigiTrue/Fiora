import { useCallback, useMemo, useState, type FormEvent } from 'react'
import { Tabs } from 'radix-ui'
import { ArrowLeft, Search } from 'lucide-react'
import { Link } from 'react-router-dom'
import { classify, finishStage, openOrder, recalculate, recalculateStage, saveReview, type Order, type OrderLine, type Stage } from '@/api/purchasing'
import { Button } from '@/components/ui/button'
import { Dialog, DialogClose, DialogContent, DialogDescription, DialogTitle, DialogTrigger } from '@/components/ui/dialog'
import { Input } from '@/components/ui/input'
import { PageTabList } from '@/components/ui/PageTabList'
import { Skeleton } from '@/components/ui/skeleton'
import { brl, date, ItemName, qty, Table } from '@/features/stock/presentation'
import { StockSelect } from '@/features/stock/StockSelect'
import { useServiceRead } from '@/lib/useServiceRead'
import { ItemReview } from './ItemReview'

const pageSize = 25
const filters = [
  { value: 'all', label: 'Todos os produtos' }, { value: 'buy', label: 'Compra sugerida' }, { value: 'risk', label: 'Risco de ruptura' },
  { value: 'z', label: 'Criticidade Z' }, { value: 'limited', label: 'Dados insuficientes' }, { value: 'pending', label: 'Pendências' },
  { value: 'adjusted', label: 'Ajustados' },
]
// Destinos de um produto: as etapas deste pedido ou o pedido próprio de um setor.
export const destinations = (order: Order, except?: number) => [
  ...order.stages.map(s => ({ value: String(s.section), label: s.name })),
  ...order.sectors.map(s => ({ value: String(s.section), label: 'Pedido de ' + s.name }))].filter(o => o.value !== String(except))
export const isPending = (l: OrderLine) => l.recheck || (l.reason == null && (l.limited || l.shortage != null || l.suggested == null))
const moment = (iso: string) => new Date(iso).toLocaleString('pt-BR', { dateStyle: 'short', timeStyle: 'short' })
const short = new Intl.DateTimeFormat('pt-BR', { month: 'short', timeZone: 'UTC' })
const monthLabel = (iso: string) => short.format(new Date(iso.slice(0, 10) + 'T00:00:00Z')).replace('.', '')
type Run = (action: () => Promise<Order>) => Promise<boolean>

function matches(line: OrderLine, filter: string, search: string, quantity: number | null) {
  const term = search.trim().toLocaleLowerCase('pt-BR')
  if (term && !line.name.toLocaleLowerCase('pt-BR').includes(term) && !line.code.toLocaleLowerCase('pt-BR').includes(term)) return false
  switch (filter) {
    case 'buy': return (quantity ?? 0) > 0
    case 'risk': return line.shortage != null
    case 'z': return line.critical
    case 'limited': return line.limited
    case 'pending': return isPending(line)
    case 'adjusted': return line.reason != null
    default: return true
  }
}

function Months({ line, months }: { line: OrderLine; months: string[] }) {
  // O maior mês recente fica marcado para comparar com o hábito da planilha (Fase 5, P5).
  const top = Math.max(...line.history.map(m => m?.total ?? -Infinity))
  return <ol className="po-months" aria-label="Consumo dos últimos 3 meses">{months.map((month, i) => {
    const m = line.history[i]
    const largest = m != null && m.total > 0 && m.total === top
    return <li key={month} data-partial={m?.partial || undefined} data-largest={largest || undefined}><small>{monthLabel(month)}</small>
      {m ? qty(m.total) : '—'}{m?.partial && <span className="sr-only"> (parcial, {m.days} dias)</span>}{largest && <span className="sr-only"> (maior mês)</span>}</li>
  })}</ol>
}

function Parameters({ stage, order, run }: { stage: Stage; order: Order; run: Run }) {
  const [form, setForm] = useState({ lead: stage.lead?.toString() ?? '', safety: String(stage.safety), percent: stage.percent, lag: String(stage.lag), serviceLevel: stage.serviceLevel })
  function submit(event: FormEvent) {
    event.preventDefault()
    void run(() => recalculateStage(order.id, stage.section, { version: order.version, lead: form.lead === '' ? null : Number(form.lead),
      safety: Number(form.safety), percent: form.percent, lag: Number(form.lag), serviceLevel: form.serviceLevel }))
  }
  return <details className="po-params"><summary>Parâmetros da etapa</summary>
    <form onSubmit={submit}>
      <p className="po-caption">A necessidade cobre 30 dias após a referência. O prazo de reposição estima quando o novo pedido chega.
        {form.serviceLevel ? ' A reserva de cada produto vem do nível de serviço da matriz ABC × criticidade e do padrão de demanda; a segurança manual vale só para o produto sem histórico suficiente.'
          : ' A segurança manual vale igual para todos os produtos da etapa. A memória de cada produto mostra também a proteção pelo nível de serviço, para comparar.'}</p>
      <div className="po-param-grid">
        <span className="cfg-field">Proteção<StockSelect label="Proteção" value={form.serviceLevel ? 's' : 'm'} onChange={v => setForm({ ...form, serviceLevel: v === 's' })}
          options={[{ value: 'm', label: 'Segurança manual' }, { value: 's', label: 'Nível de serviço do item' }]} /></span>
        <label className="cfg-field">Prazo de reposição (dias)<Input type="number" min={0} max={365} value={form.lead} placeholder="Não informado"
          onChange={e => setForm({ ...form, lead: e.target.value })} /></label>
        <label className="cfg-field">{form.serviceLevel ? 'Segurança sem base estatística' : 'Segurança'}<Input type="number" min={0} step="any" required value={form.safety}
          onChange={e => setForm({ ...form, safety: e.target.value })} /></label>
        <span className="cfg-field">Unidade da segurança<StockSelect label="Unidade da segurança" value={form.percent ? 'p' : 'd'}
          onChange={v => setForm({ ...form, percent: v === 'p' })} options={[{ value: 'd', label: 'Dias de consumo' }, { value: 'p', label: '% da necessidade' }]} /></span>
        <label className="cfg-field">Defasagem do diário (dias)<Input type="number" min={0} max={90} required value={form.lag}
          onChange={e => setForm({ ...form, lag: e.target.value })} /></label>
      </div>
      <Button type="submit" variant="outline" disabled={!order.canEdit}>Recalcular etapa</Button>
    </form>
  </details>
}

function StagePanel({ order, stage, edits, setEdit, run }: { order: Order; stage: Stage; edits: Record<number, string>; setEdit: (id: number, v: string) => void; run: Run }) {
  const [search, setSearch] = useState('')
  const [filter, setFilter] = useState('all')
  const [page, setPage] = useState({ n: 1, key: '' })
  const quantity = (l: OrderLine) => edits[l.itemId] !== undefined && edits[l.itemId] !== '' ? Number(edits[l.itemId]) : l.approved
  const lines = order.lines.filter(l => l.section === stage.section)
  const rows = lines.filter(l => matches(l, filter, search, quantity(l)))
  const key = filter + search + stage.section
  const pages = Math.max(1, Math.ceil(rows.length / pageSize))
  const current = Math.min(page.key === key ? page.n : 1, pages)
  const total = lines.reduce((sum, l) => sum + ((quantity(l) ?? 0) > 0 && l.price != null ? quantity(l)! * l.price : 0), 0)
  return <>
    <div className="stk-panel-title"><h3 className="po-stage-title">{stage.name}</h3>
      <span>{stage.complete ? 'Etapa concluída' : stage.pending > 0 ? `${qty(stage.pending)} ${stage.pending === 1 ? 'pendência' : 'pendências'}` : 'Sem pendências'}
        {stage.generated && ' · calculada em ' + new Date(stage.generated).toLocaleString('pt-BR', { dateStyle: 'short', timeStyle: 'short' })}</span></div>
    {order.canEdit && <Parameters key={order.version} stage={stage} order={order} run={run} />}
    <div className="stk-tools">
      <label className="stk-search"><Search size={16} aria-hidden="true" /><Input type="search" value={search} maxLength={255}
        aria-label="Nome ou código do produto" placeholder="Nome ou código do produto" onChange={e => setSearch(e.target.value)} /></label>
      <StockSelect label="Filtrar produtos da etapa" value={filter} onChange={setFilter} options={filters} />
    </div>
    <Table title={'Produtos da etapa ' + stage.name} columns={['Produto', 'Últimos 3 meses', 'Saldo', 'Necessidade (30 dias)', 'Aprovada', 'Situação', 'Ação']}>
      {rows.slice((current - 1) * pageSize, current * pageSize).map(line => {
        const value = quantity(line)
        return <tr key={line.itemId}>
          <th scope="row"><ItemName name={line.name} code={line.code + ' · ' + line.unit} />
            {(line.critical || line.shortage) && <span className="po-flags">{line.critical && <span className="stk-tag" data-tone="critical">Criticidade Z</span>}
              {line.shortage && <span className="stk-tag" data-tone="risk">Ruptura em {date(line.shortage)}</span>}</span>}</th>
          <td data-label="Últimos 3 meses"><Months line={line} months={order.historyMonths} /></td>
          <td data-label="Saldo">{qty(line.stock)}{(line.incoming ?? 0) > 0 && <small className="stk-code">+{qty(line.incoming)} em trânsito</small>}</td>
          <td data-label="Necessidade (30 dias)">{line.demand == null ? 'Sem base' : qty(line.demand)}</td>
          <td data-label="Aprovada">{order.canEdit && (line.suggested ?? 0) > 0
            ? <Input className="po-qty" type="number" min={0} step="any" inputMode="decimal" aria-label={'Quantidade aprovada de ' + line.name}
              value={edits[line.itemId] ?? line.approved?.toString() ?? ''} onChange={e => setEdit(line.itemId, e.target.value)} />
            : qty(line.approved)}
            <small className="stk-code">{line.suggested == null ? 'Sem sugestão' : 'Sugerida ' + qty(line.suggested)}
              {line.price != null && (value ?? 0) > 0 && ' · ' + brl(value! * line.price)}</small></td>
          <td data-label="Situação">{line.status}{edits[line.itemId] !== undefined && <small className="stk-code">Alteração não salva</small>}</td>
          <td data-label="Ação"><ItemReview order={order} line={line} run={run} /></td>
        </tr>
      })}
    </Table>
    {rows.length === 0 ? <p role="status" className="stk-empty">{lines.length === 0 ? 'Sem novidade: nada desta etapa precisa de revisão.' : 'Nenhum produto com esses filtros. Tenta tirar algum.'}</p>
      : <div className="stk-tools"><span>{qty(rows.length)} {rows.length === 1 ? 'produto' : 'produtos'} · Página {current} de {pages}</span>
        <Button variant="outline" disabled={current <= 1} onClick={() => setPage({ n: current - 1, key })}>Anterior</Button>
        <Button variant="outline" disabled={current >= pages} onClick={() => setPage({ n: current + 1, key })}>Próxima</Button></div>}
    <footer className="po-review-foot"><div><small>Valor previsto da etapa</small><strong>{brl(total)}</strong></div>
      {order.canEdit && !stage.complete && <Button variant="outline" onClick={() => void run(() => finishStage(order.id, stage.section, order.version))}>Concluir etapa</Button>}
    </footer>
  </>
}

function Unclassified({ order, run }: { order: Order; run: Run }) {
  const [search, setSearch] = useState('')
  const term = search.trim().toLocaleLowerCase('pt-BR')
  const rows = order.unclassified.filter(i => !term || i.name.toLocaleLowerCase('pt-BR').includes(term) || i.code.toLocaleLowerCase('pt-BR').includes(term))
  return <>
    <div className="stk-panel-title"><h3 className="po-stage-title">Produtos sem etapa</h3><span>{qty(order.unclassified.length)} {order.unclassified.length === 1 ? 'produto' : 'produtos'}</span></div>
    <p className="stk-caption">Produtos ativos sem categoria de compra. Escolha a etapa deste pedido ou o setor que faz o pedido do produto. A escolha vale também para os próximos pedidos.</p>
    <div className="stk-tools"><label className="stk-search"><Search size={16} aria-hidden="true" /><Input type="search" value={search} maxLength={255}
      aria-label="Nome ou código do produto" placeholder="Nome ou código do produto" onChange={e => setSearch(e.target.value)} /></label></div>
    <Table title="Produtos sem etapa" columns={['Produto', 'Destino']}>
      {rows.slice(0, 50).map(item => <tr key={item.itemId}><th scope="row"><ItemName name={item.name} code={item.code + ' · ' + item.unit} />
        {item.suggestion && <small className="stk-caption">{item.suggestion}</small>}</th>
        <td data-label="Destino">{order.canEdit ? <StockSelect label={'Destino de ' + item.name} value="" onChange={v => void run(() => classify(order.id, item.itemId, order.version, Number(v)))}
          options={[{ value: '', label: 'Escolher destino' }, ...suggestedFirst(destinations(order), item.suggestedSection)]} /> : 'Sem etapa'}</td></tr>)}
    </Table>
    {rows.length > 50 && <p className="stk-caption">Mostrando 50 de {qty(rows.length)}. Use a busca para encontrar os demais.</p>}
  </>
}

// O setor indicado pelo saldo aparece primeiro, marcado como sugestão.
const suggestedFirst = (options: { value: string; label: string }[], section: number | null) => section == null ? options : [
  ...options.filter(o => o.value === String(section)).map(o => ({ ...o, label: o.label + ' (sugerido)' })),
  ...options.filter(o => o.value !== String(section))]

function SectorItems({ order, run }: { order: Order; run: Run }) {
  const [search, setSearch] = useState('')
  const [sector, setSector] = useState('all')
  const term = search.trim().toLocaleLowerCase('pt-BR')
  const rows = order.sectorItems.filter(i => (sector === 'all' || String(i.section) === sector) &&
    (!term || i.name.toLocaleLowerCase('pt-BR').includes(term) || i.code.toLocaleLowerCase('pt-BR').includes(term)))
  return <>
    <div className="stk-panel-title"><h3 className="po-stage-title">Pedidos dos setores</h3><span>{qty(order.sectorItems.length)} {order.sectorItems.length === 1 ? 'produto' : 'produtos'}</span></div>
    <p className="stk-caption">Nutrição, CME e Hemodiálise fazem o próprio pedido. Estes produtos ficam fora da sugestão. Se um deles for comprado por nós, leve-o para uma etapa e ele é calculado na hora.</p>
    <div className="stk-tools">
      <label className="stk-search"><Search size={16} aria-hidden="true" /><Input type="search" value={search} maxLength={255}
        aria-label="Nome ou código do produto" placeholder="Nome ou código do produto" onChange={e => setSearch(e.target.value)} /></label>
      <StockSelect label="Setor" value={sector} onChange={setSector}
        options={[{ value: 'all', label: 'Todos os setores' }, ...order.sectors.map(s => ({ value: String(s.section), label: s.name }))]} />
    </div>
    {rows.length === 0 ? <p className="stk-caption">Nenhum produto com esse nome, código ou setor.</p>
      : <Table title="Produtos dos pedidos dos setores" columns={['Produto', 'Setor', ...(order.canEdit ? ['Mover para'] : [])]}>
        {rows.slice(0, 50).map(item => <tr key={item.itemId}><th scope="row"><ItemName name={item.name} code={item.code + ' · ' + item.unit} /></th>
          <td data-label="Setor">{item.sector}</td>
          {order.canEdit && <td data-label="Mover para"><StockSelect label={'Mover ' + item.name} value=""
            onChange={v => void run(() => classify(order.id, item.itemId, order.version, Number(v)))}
            options={[{ value: '', label: 'Manter no setor' }, ...destinations(order, item.section)]} /></td>}</tr>)}
      </Table>}
    {rows.length > 50 && <p className="stk-caption">Mostrando 50 de {qty(rows.length)}. Use a busca para encontrar os demais.</p>}
  </>
}

function Summary({ order, edits }: { order: Order; edits: Record<number, string> }) {
  const lines = order.lines.map(l => ({ l, q: edits[l.itemId] !== undefined && edits[l.itemId] !== '' ? Number(edits[l.itemId]) : l.approved }))
  const buying = lines.filter(x => (x.q ?? 0) > 0)
  const unpriced = buying.filter(x => x.l.price == null).length
  const total = buying.reduce((sum, x) => sum + (x.l.price ?? 0) * x.q!, 0)
  const pending = order.stages.reduce((sum, s) => sum + s.pending, 0) + order.unclassified.length
  return <dl className="po-summary po-summary-4">
    <div><dt>Valor previsto</dt><dd>{buying.length && unpriced === buying.length ? 'Indisponível' : brl(total)}</dd>
      {unpriced > 0 && <small>{qty(unpriced)} {unpriced === 1 ? 'produto sem preço' : 'produtos sem preço'}</small>}</div>
    <div><dt>Produtos com compra</dt><dd>{qty(buying.length)}</dd></div>
    <div><dt>Risco de ruptura</dt><dd>{qty(order.lines.filter(l => l.shortage).length)}</dd></div>
    <div><dt>Pendências</dt><dd>{qty(pending)}</dd></div>
  </dl>
}

export function OrderReview({ id, initial, back }: { id: string; initial?: Order; back: () => void }) {
  const read = useCallback((signal: AbortSignal) => openOrder(id, signal), [id])
  const fetched = useServiceRead(read, !initial)
  const [current, setCurrent] = useState<Order | undefined>(initial)
  const order = current ?? fetched.data
  const [edits, setEdits] = useState<Record<number, string>>({})
  const [tab, setTab] = useState('0')
  const [state, setState] = useState<{ busy: boolean; error?: string; notice?: string }>({ busy: false })
  const dirty = Object.keys(edits).length

  const run: Run = useCallback(async action => {
    setState({ busy: true })
    try { setCurrent(await action()); setState({ busy: false }); return true }
    catch (error) { setState({ busy: false, error: error instanceof Error ? error.message : 'O pedido não foi atualizado. Confere a conexão e tenta de novo.' }); return false }
  }, [])
  function reload() { setCurrent(undefined); setEdits({}); setState({ busy: false }); fetched.retry() }
  async function review(approve: boolean) {
    const quantities = Object.fromEntries(Object.entries(edits).filter(([, v]) => v !== '').map(([k, v]) => [k, Number(v)]))
    if (await run(() => saveReview(order!.id, order!.version, quantities, approve))) {
      setEdits({})
      setState({ busy: false, notice: approve ? 'Pedido aprovado. Use as quantidades aprovadas na solicitação do SOULMV.' : 'Quantidades salvas.' })
    }
  }
  const tabs = useMemo(() => order ? [...order.stages.map(s => ({ id: String(s.section), label: s.pending > 0 && !s.complete ? `${s.name} (${s.pending})` : s.name })),
    ...(order.unclassified.length ? [{ id: 'none', label: `Sem etapa (${order.unclassified.length})` }] : []),
    ...(order.sectorItems.length ? [{ id: 'sectors', label: `Pedidos dos setores (${order.sectorItems.length})` }] : [])] : [], [order])

  if (!order) return <>
    <Button type="button" variant="ghost" className="po-back" onClick={back}><ArrowLeft size={16} />Todos os pedidos</Button>
    {fetched.error ? <section className="stk-panel"><p role="alert">Falha ao abrir o pedido. {fetched.error}</p><Button onClick={fetched.retry}>Tentar novamente</Button></section>
      : <div role="status" className="po-loading"><span className="sr-only">Abrindo o pedido…</span><Skeleton className="po-sk-title" /><Skeleton className="po-sk-summary" /><Skeleton className="po-sk-table" /></div>}
  </>

  // Quando a lista da aba esvazia (último produto classificado ou movido), volta para a primeira etapa.
  const active = tabs.some(t => t.id === tab) ? tab : tabs[0]?.id ?? tab
  const stage = order.stages.find(s => String(s.section) === active)
  return <div className="po-order" aria-busy={state.busy}>
    <Button type="button" variant="ghost" className="po-back" onClick={back}><ArrowLeft size={16} />Todos os pedidos</Button>
    <header className="po-order-head"><div><h2 className="po-order-title">{order.description}</h2>
      <small>Referência {date(order.reference)} · {order.owner} · criado em {date(order.created)}{order.complete && ' · Aprovado'}</small>
      {order.transfersCheckedAt && <small>Transferências conferidas{order.transfersCheckedBy && ' por ' + order.transfersCheckedBy} em {moment(order.transfersCheckedAt)}</small>}
      {order.notes && <p className="po-caption">{order.notes}</p>}</div>
      {order.canEdit && <Button variant="outline" disabled={state.busy} onClick={() => void run(() => recalculate(order.id, order.version))}>Recalcular pedido</Button>}
    </header>
    <Summary order={order} edits={edits} />
    {order.mirrorBeforeTransfers && !order.complete && <p role="status" className="po-notice">O espelho em uso foi importado
      {order.mirrorImportedAt && ' em ' + moment(order.mirrorImportedAt)}, antes da conferência das transferências. O saldo pode não incluir o que foi recebido.
      Gere e importe um espelho novo e recalcule o pedido.</p>}
    {order.pendingStocks.length > 0 && !order.complete && <p role="status" className="po-notice"><span>
      {order.pendingStocks.length === 1 ? 'O estoque ' : 'Os estoques '}{order.pendingStocks.map(s => s.code + ' ' + s.name).join(', ')}
      {order.pendingStocks.length === 1 ? ' tem saldo no espelho e ainda não foi classificado. O saldo dele' : ' têm saldo no espelho e ainda não foram classificados. O saldo deles'} fica
      fora do pedido. Classifique os estoques e recalcule o pedido.</span>
      <Link to="/Configuracoes?aba=stores">Classificar estoques</Link></p>}
    {!order.currentProjection && !order.complete && <p role="status" className="po-notice">Este pedido foi calculado com regras anteriores. Recalcule o pedido antes de revisar.</p>}
    {state.error && <div role="alert" className="po-notice" data-tone="error"><span>{state.error}</span><Button variant="outline" size="sm" onClick={reload}>Recarregar pedido</Button></div>}
    <p role="status" className="po-caption">{state.busy ? 'Salvando e recalculando…' : state.notice}</p>
    <section className="stk-panel po-review">
      <Tabs.Root value={active} onValueChange={setTab}>
        <PageTabList label="Etapas do pedido" tabs={tabs} />
        {stage && <Tabs.Content value={active}><StagePanel order={order} stage={stage} edits={edits} run={run}
          setEdit={(itemId, v) => setEdits(e => ({ ...e, [itemId]: v }))} /></Tabs.Content>}
        {active === 'none' && <Tabs.Content value="none"><Unclassified order={order} run={run} /></Tabs.Content>}
        {active === 'sectors' && <Tabs.Content value="sectors"><SectorItems order={order} run={run} /></Tabs.Content>}
      </Tabs.Root>
      {order.canEdit && <footer className="po-review-foot po-order-foot">
        <div><small>{dirty ? `${dirty} ${dirty === 1 ? 'alteração não salva' : 'alterações não salvas'}` : 'Todas as quantidades estão salvas'}</small></div>
        <Button variant="outline" disabled={!dirty || state.busy} onClick={() => void review(false)}>Salvar quantidades</Button>
        <Dialog><DialogTrigger asChild><Button disabled={state.busy}>Aprovar pedido completo</Button></DialogTrigger>
          <DialogContent><DialogTitle>Aprovar o pedido completo?</DialogTitle>
            <DialogDescription>As quantidades aprovadas de todas as etapas serão gravadas e o pedido deixa de aceitar alterações.{dirty > 0 && ` As ${dirty} alterações não salvas entram na aprovação.`}</DialogDescription>
            <footer className="po-confirm"><DialogClose asChild><Button variant="outline">Voltar à revisão</Button></DialogClose>
              <DialogClose asChild><Button onClick={() => void review(true)}>Aprovar pedido</Button></DialogClose></footer>
          </DialogContent></Dialog>
      </footer>}
    </section>
  </div>
}
