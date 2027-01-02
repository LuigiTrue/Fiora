import { useCallback, useEffect, useMemo, useRef, useState, type FormEvent, type MouseEvent } from 'react'
import { Tabs } from 'radix-ui'
import { ArrowLeft, ArrowRight, ChevronRight, Search, Truck, X } from 'lucide-react'
import { Link } from 'react-router-dom'
import { applyConfiguration, classify, finishStage, linkSolicitation, openOrder, recalculate, recalculateStage, saveReview, unlinkSolicitation, type LinkedSolicitation, type Order, type OrderLine, type Stage } from '@/api/purchasing'
import { Button } from '@/components/ui/button'
import { Dialog, DialogClose, DialogContent, DialogDescription, DialogTitle, DialogTrigger } from '@/components/ui/dialog'
import { Input } from '@/components/ui/input'
import { PageTabList } from '@/components/ui/PageTabList'
import { Skeleton } from '@/components/ui/skeleton'
import { brl, date, ItemName, qty, Table } from '@/features/stock/presentation'
import { StockSelect } from '@/features/stock/StockSelect'
import { useAccess, useSession } from '@/auth/SessionProvider'
import { AccessLink } from '@/components/shared/AccessLink'
import { Unit } from '@/components/shared/Quantity'
import { clearDraft, readDraft, useDraft, writeDraft } from '@/lib/drafts'
import { useServiceRead } from '@/lib/useServiceRead'
import { deliveriesHref, withReturn } from '@/modules'
import { monthLabel, plural, stamp as moment } from '@/lib/format'
import { DraftNote } from './DraftNote'
import { ItemDialog } from './ItemDialog'
import { hasDraft } from './ItemReview'
import { SolicitationUpload } from './SolicitationUpload'
import { SuggestionTag } from './SuggestionTag'

const pageSize = 25
const filters = [
  { value: 'all', label: 'Todos os produtos' }, { value: 'confirmed', label: 'Confirmados na SC' }, { value: 'unconfirmed', label: 'Pendentes de SC' },
  { value: 'buy', label: 'Compra sugerida' }, { value: 'risk', label: 'Risco de ruptura' }, { value: 'z', label: 'Criticidade Z' },
  { value: 'limited', label: 'Dados insuficientes' }, { value: 'pending', label: 'Pendências de cálculo' }, { value: 'adjusted', label: 'Ajustados' },
]
// Tipos ativos do cadastro. Quem pede pelo setor se marca em Configurações → Estoques.
const typeOptions = (order: Order) => order.types.filter(t => t.active).map(t => ({ value: String(t.id), label: t.name }))
const legacySectors: Record<number, string> = { [-2]: 'Pedido da Nutrição', [-3]: 'Pedido da CME', [-4]: 'Pedido da Hemodiálise' }
/** Nome de uma seção do pedido: tipo, sem tipo ou pedido pelo setor (−5; −2 a −4 vêm de pedidos antigos). */
const sectionName = (order: Order, section: number) => section === -5 ? 'Pedido pelo setor' : section === -1 ? 'Sem tipo'
  : legacySectors[section] ?? order.stages.find(s => s.section === section)?.name ?? order.types.find(t => t.id === section)?.name ?? 'Tipo ' + section
const here = () => window.location.pathname + window.location.search
const storesHref = (code?: string) => withReturn('/Configuracoes?aba=stores' + (code ? '&estoque=' + encodeURIComponent(code) : ''), here())
export const isPending = (l: OrderLine) => l.recheck || (l.reason == null && (l.limited || l.shortage != null || l.suggested == null))
/** Ações do pedido rodam em fila, depois das quantidades pendentes, com a versão mais recente do pedido. */
export type Run = (action: (version: number) => Promise<Order>) => Promise<boolean>

function matches(line: OrderLine, filter: string, search: string, quantity: number | null) {
  const term = search.trim().toLocaleLowerCase('pt-BR')
  if (term && !line.name.toLocaleLowerCase('pt-BR').includes(term) && !line.code.toLocaleLowerCase('pt-BR').includes(term)) return false
  switch (filter) {
    case 'confirmed': return line.confirmed
    case 'unconfirmed': return !line.confirmed && (quantity ?? 0) > 0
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
  // O maior mês recente sai em vermelho, para comparar com o hábito da planilha (Fase 5, P5).
  const top = Math.max(...line.history.map(m => m?.total ?? -Infinity))
  return <ol className="po-months" aria-label="Consumo dos últimos 3 meses">{months.map((month, i) => {
    const m = line.history[i]
    const largest = m != null && m.total > 0 && m.total === top
    return <li key={month} data-partial={m?.partial || undefined} data-largest={largest || undefined}><small>{monthLabel(month)}</small>
      {m ? qty(m.total) : '—'}{m?.partial && <span className="sr-only"> (parcial, {m.days} dias)</span>}{largest && <span className="sr-only"> (maior mês)</span>}</li>
  })}</ol>
}

function Parameters({ stage, order, run }: { stage: Stage; order: Order; run: Run }) {
  // O que foi digitado e ainda não recalculou fica em rascunho; some ao recalcular ou ao descartar.
  const saved = { lead: stage.lead?.toString() ?? '', safety: String(stage.safety), percent: stage.percent, lag: String(stage.lag), serviceLevel: stage.serviceLevel }
  const { value: form, set: setForm, restored, clear } = useDraft('pedido:' + order.id + ':tipo:' + stage.section + ':parametros', saved)
  function submit(event: FormEvent) {
    event.preventDefault()
    void run(version => recalculateStage(order.id, stage.section, { version, lead: form.lead === '' ? null : Number(form.lead),
      safety: Number(form.safety), percent: form.percent, lag: Number(form.lag), serviceLevel: form.serviceLevel })).then(ok => { if (ok) clear(form) })
  }
  return <details className="po-params" open={restored || undefined}><summary>Parâmetros do tipo</summary>
    <form onSubmit={submit}>
      {restored && <DraftNote discard={() => clear(saved)} />}
      <p className="po-caption">A necessidade cobre 30 dias após a referência.
        {form.serviceLevel ? ' A reserva vem da matriz ABC × criticidade de cada produto.' : ' A segurança manual vale igual para todos os produtos do tipo.'}</p>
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
      <Button type="submit" variant="outline" disabled={!order.canEdit}>Recalcular tipo</Button>
    </form>
  </details>
}

function StagePanel({ order, stage, edits, setEdit, run, error }: { order: Order; stage: Stage; edits: Record<number, string>; setEdit: (id: number, v: string) => void; run: Run; error?: string }) {
  const canApprove = useAccess().can('PurchasingApprove') && order.canEdit
  const username = useSession().user?.username ?? ''
  const [search, setSearch] = useState('')
  const [filter, setFilter] = useState('all')
  const [page, setPage] = useState({ n: 1, key: '' })
  // Produto aberto e a sequência da grade naquele momento: salvar uma quantidade não muda a ordem do carrossel.
  const [viewing, setViewing] = useState<{ id: number; ids: number[]; drafted: boolean }>()
  const quantity = (l: OrderLine) => edits[l.itemId] !== undefined && edits[l.itemId] !== '' ? Number(edits[l.itemId]) : l.approved
  const lines = order.lines.filter(l => l.section === stage.section)
  const rows = lines.filter(l => matches(l, filter, search, quantity(l)))
  const key = filter + search + stage.section
  const pages = Math.max(1, Math.ceil(rows.length / pageSize))
  const current = Math.min(page.key === key ? page.n : 1, pages)
  const total = lines.reduce((sum, l) => sum + ((quantity(l) ?? 0) > 0 && l.price != null ? quantity(l)! * l.price : 0), 0)
  const viewed = viewing && order.lines.find(l => l.itemId === viewing.id)
  function open(line: OrderLine) { setViewing({ id: line.itemId, ids: rows.map(l => l.itemId), drafted: hasDraft(username, order, line) }) }
  function move(id: number) {
    setViewing(v => v && { ...v, id })
    // A grade acompanha, para o foco voltar à linha do último produto visto.
    const at = rows.findIndex(l => l.itemId === id)
    if (at >= 0) setPage({ n: Math.floor(at / pageSize) + 1, key })
  }
  function onRow(event: MouseEvent, line: OrderLine) {
    if ((event.target as HTMLElement).closest('a, button, input, label') || window.getSelection()?.toString()) return
    open(line)
  }
  return <>
    <div className="stk-panel-title"><h3 className="po-stage-title">{stage.name}</h3>
      <span>{stage.complete ? 'Tipo concluído' : stage.pending > 0 ? `${qty(stage.pending)} ${stage.pending === 1 ? 'pendência' : 'pendências'} de cálculo` : 'Sem pendências de cálculo'}
        {stage.generated && ' · calculado em ' + moment(stage.generated)}</span></div>
    {order.canEdit && <Parameters key={stage.section} stage={stage} order={order} run={run} />}
    <div className="stk-tools">
      <label className="stk-search"><Search size={16} aria-hidden="true" /><Input type="search" value={search} maxLength={255}
        aria-label="Nome ou código do produto" placeholder="Nome ou código do produto" onChange={e => setSearch(e.target.value)} /></label>
      <StockSelect label="Filtrar produtos do tipo" value={filter} onChange={setFilter} options={filters} />
    </div>
    <Table title={'Produtos do tipo ' + stage.name} columns={['Produto', 'Últimos 3 meses', 'Saldo', 'Necessidade (30 dias)', 'Aprovada', <span className="sr-only">Detalhes</span>]}>
      {rows.slice((current - 1) * pageSize, current * pageSize).map(line => <tr key={line.itemId} className="po-line" data-confirmed={line.confirmed || undefined} onClick={e => onRow(e, line)}>
        <th scope="row"><button type="button" id={'po-item-' + line.itemId} className="po-open" aria-haspopup="dialog" onClick={() => open(line)}>{line.name}</button>
          <small className="stk-code">{line.code}{line.unit.trim() && <> · <Unit unit={line.unit} /></>}</small>
          {(line.confirmed || line.critical || line.shortage) && <span className="po-flags">{line.confirmed && <SuggestionTag status="Aprovado" />}
            {line.critical && <span className="stk-tag" data-tone="critical">Criticidade Z</span>}
            {line.shortage && <span className="stk-tag" data-tone="risk">Ruptura em {date(line.shortage)}</span>}</span>}</th>
        <td data-label="Últimos 3 meses"><Months line={line} months={order.historyMonths} /></td>
        <td data-label="Saldo">{qty(line.stock)}{(line.incoming ?? 0) > 0 && <small className="stk-code">+{qty(line.incoming)} em trânsito</small>}</td>
        <td data-label="Necessidade (30 dias)">{line.demand == null ? 'Sem base' : qty(line.demand)}</td>
        <td data-label="Aprovada">{order.canEdit && (line.suggested ?? 0) > 0
          ? <Input className="po-qty" type="number" min={0} step="any" inputMode="decimal" aria-label={'Quantidade aprovada de ' + line.name}
            value={edits[line.itemId] ?? line.approved?.toString() ?? ''} onChange={e => setEdit(line.itemId, e.target.value)} />
          : line.approved == null ? 'Sem sugestão' : qty(line.approved)}</td>
        <td className="po-go"><ChevronRight size={18} aria-hidden="true" /></td>
      </tr>)}
    </Table>
    {rows.length === 0 ? <p role="status" className="stk-empty">{lines.length === 0 ? 'Sem novidade: nada deste tipo precisa de revisão.' : 'Nenhum produto com esses filtros. Tenta tirar algum.'}</p>
      : <div className="stk-tools"><span>{qty(rows.length)} {rows.length === 1 ? 'produto' : 'produtos'} · Página {current} de {pages}</span>
        <Button variant="outline" disabled={current <= 1} onClick={() => setPage({ n: current - 1, key })}>Anterior</Button>
        <Button variant="outline" disabled={current >= pages} onClick={() => setPage({ n: current + 1, key })}>Próxima</Button></div>}
    <footer className="po-review-foot"><div><small>Valor previsto do tipo</small><strong>{brl(total)}</strong></div>
      {canApprove && !stage.complete && <Button variant="outline" onClick={() => void run(version => finishStage(order.id, stage.section, version))}>Concluir tipo</Button>}
    </footer>
    {viewing && viewed && <ItemDialog order={order} line={viewed} ids={viewing.ids} quantity={quantity(viewed)} error={error} drafted={viewing.drafted}
      run={run} move={move} close={() => setViewing(undefined)} />}
  </>
}

function Unclassified({ order, run }: { order: Order; run: Run }) {
  // O tipo fica no cadastro do produto: sem a permissão de cadastro, a lista é só leitura.
  const editable = order.canEdit && order.canClassify
  const [search, setSearch] = useState('')
  const term = search.trim().toLocaleLowerCase('pt-BR')
  const rows = order.unclassified.filter(i => !term || i.name.toLocaleLowerCase('pt-BR').includes(term) || i.code.toLocaleLowerCase('pt-BR').includes(term))
  return <>
    <div className="stk-panel-title"><h3 className="po-stage-title">Produtos sem tipo</h3><span>{qty(order.unclassified.length)} {order.unclassified.length === 1 ? 'produto' : 'produtos'}</span></div>
    <p className="stk-caption">{editable ? 'Escolha o tipo: ele fica gravado no cadastro do produto e vale para o sistema inteiro. '
      : 'Ficam fora do cálculo até alguém definir o tipo em Configurações → Produtos. '}Se um setor faz o pedido, marque em <AccessLink to={storesHref()}>Configurações → Estoques</AccessLink>.</p>
    <div className="stk-tools"><label className="stk-search"><Search size={16} aria-hidden="true" /><Input type="search" value={search} maxLength={255}
      aria-label="Nome ou código do produto" placeholder="Nome ou código do produto" onChange={e => setSearch(e.target.value)} /></label></div>
    <Table title="Produtos sem tipo" columns={['Produto', 'Tipo']}>
      {rows.slice(0, 50).map(item => <tr key={item.itemId}><th scope="row"><ItemName name={item.name} code={item.code} unit={item.unit} /></th>
        <td data-label="Tipo">{editable ? <StockSelect label={'Tipo de ' + item.name} value="" onChange={v => void run(version => classify(order.id, item.itemId, version, Number(v)))}
          options={[{ value: '', label: 'Escolher tipo' }, ...typeOptions(order)]} /> : 'Sem tipo'}</td></tr>)}
    </Table>
    {rows.length === 0 && <p role="status" className="stk-empty">Nenhum produto com esses filtros. Tenta tirar algum.</p>}
    {rows.length > 50 && <p className="stk-caption">Mostrando 50 de {qty(rows.length)}. Use a busca para encontrar os demais.</p>}
  </>
}

function SectorOrders({ order }: { order: Order }) {
  const { can } = useAccess()
  const [search, setSearch] = useState('')
  const [stock, setStock] = useState('all')
  const term = search.trim().toLocaleLowerCase('pt-BR')
  // Pedidos antigos guardavam só o nome do setor; esses produtos aparecem pelo nome, sem estoque.
  const legacy = [...new Set(order.sectorItems.filter(i => !i.stocks.length).map(i => i.sector))]
  const groups = [...order.sectors.map(s => ({ key: s.code, name: s.name, code: s.code as string | null, count: order.sectorItems.filter(i => i.stocks.includes(s.code)).length })),
    ...legacy.map(name => ({ key: 'setor:' + name, name, code: null, count: order.sectorItems.filter(i => !i.stocks.length && i.sector === name).length }))]
  const inGroup = (i: Order['sectorItems'][number], key: string) => key.startsWith('setor:') ? !i.stocks.length && i.sector === key.slice(6) : i.stocks.includes(key)
  const rows = order.sectorItems.filter(i => (stock === 'all' || inGroup(i, stock)) &&
    (!term || i.name.toLocaleLowerCase('pt-BR').includes(term) || i.code.toLocaleLowerCase('pt-BR').includes(term)))
  return <>
    <div className="stk-panel-title"><h3 className="po-stage-title">Pedido dos setores</h3><span>{qty(order.sectorItems.length)} {order.sectorItems.length === 1 ? 'produto' : 'produtos'}</span></div>
    <p className="stk-caption">Produtos que o próprio setor pede. Ficam fora da sugestão deste pedido.</p>
    {groups.length > 0 && <ul className="po-sector-stocks" aria-label="Estoques que fazem pedido próprio">
      {groups.map(g => <li key={g.key}><span><strong>{g.name}</strong><small className="stk-code">{g.code ? 'Estoque ' + g.code : 'Separado antes da configuração por estoque'}</small></span>
        <span className="po-sector-count">{qty(g.count)} {g.count === 1 ? 'produto' : 'produtos'}</span>
        {can('CatalogEdit') && <Link to={storesHref(g.code ?? undefined)} aria-label={'Cadastrar produtos de ' + g.name}>Cadastrar produtos<ArrowRight size={14} aria-hidden="true" /></Link>}</li>)}
    </ul>}
    <div className="stk-tools">
      {order.sectorItems.length > 0 && <>
        <label className="stk-search"><Search size={16} aria-hidden="true" /><Input type="search" value={search} maxLength={255}
          aria-label="Nome ou código do produto" placeholder="Nome ou código do produto" onChange={e => setSearch(e.target.value)} /></label>
        {groups.length > 1 && <StockSelect label="Estoque" value={stock} onChange={setStock}
          options={[{ value: 'all', label: 'Todos os estoques' }, ...groups.map(g => ({ value: g.key, label: g.name }))]} />}</>}
      {can('CatalogEdit') && <Button asChild variant="outline"><Link to={storesHref()}>Configurar estoques</Link></Button>}
    </div>
    {order.sectorItems.length === 0
      ? <p role="status" className="stk-empty">Nenhum produto marcado como pedido pelo setor. Todos os produtos entram no cálculo.
        Se algum setor faz o próprio pedido, marque os produtos dele em Configurações → Estoques.</p>
      : rows.length === 0 ? <p role="status" className="stk-empty">Nenhum produto com esse nome ou código neste estoque.</p>
      : <Table title="Produtos pedidos pelos setores" columns={['Produto', 'Pedido por']}>
        {rows.slice(0, 50).map(item => <tr key={item.itemId}><th scope="row"><ItemName name={item.name} code={item.code} unit={item.unit} /></th>
          <td data-label="Pedido por">{item.sector}</td></tr>)}
      </Table>}
    {rows.length > 50 && <p className="stk-caption">Mostrando 50 de {qty(rows.length)}. Use a busca ou o filtro de estoque para encontrar os demais.</p>}
  </>
}

/** Mudanças de tipo e de marcação de estoque feitas em Configurações depois da criação do pedido. Só entram no pedido quando o usuário aplica. */
function ConfigChanges({ order, run, applied }: { order: Order; run: Run; applied: () => void }) {
  const changes = order.configChanges
  const leaving = changes.filter(c => c.to === -5).length
  const entering = changes.filter(c => c.from < -1 && c.to !== -5).length
  const moving = changes.length - leaving - entering
  const list = new Intl.ListFormat('pt-BR')
  const parts = [leaving && `${qty(leaving)} ${leaving === 1 ? 'produto passa' : 'produtos passam'} para o pedido do setor`,
    entering && `${qty(entering)} ${entering === 1 ? 'produto volta' : 'produtos voltam'} para o cálculo`,
    moving && `${qty(moving)} ${moving === 1 ? 'produto muda' : 'produtos mudam'} de tipo`].filter(p => typeof p === 'string')
  return <div className="po-notice po-config">
    <div><strong>O cadastro mudou depois da criação do pedido.</strong> {list.format(parts)}.
      <details className="po-config-list"><summary>Ver produtos</summary>
        <ul>{changes.map(c => <li key={c.itemId}><span>{c.name} <small className="stk-code">{c.code}</small></span>
          <span>{sectionName(order, c.from)} → {sectionName(order, c.to)}</span></li>)}</ul></details></div>
    {order.canEdit && <Button variant="outline" size="sm" onClick={() => void run(version => applyConfiguration(order.id, version)).then(ok => { if (ok) applied() })}>Aplicar ao pedido</Button>}
  </div>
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
    <div><dt>Pendências de cálculo</dt><dd>{qty(pending)}</dd></div>
  </dl>
}

/** Desfaz o vínculo feito com a SC errada. Refazer exige o PDF de novo, então confirma antes. */
function Unlink({ solicitation, run }: { solicitation: LinkedSolicitation; run: (id: number) => void }) {
  return <Dialog><DialogTrigger asChild><Button variant="ghost" size="icon-sm" aria-label={'Desvincular a SC ' + solicitation.number}><X aria-hidden="true" /></Button></DialogTrigger>
    <DialogContent><DialogTitle>Desvincular a SC {solicitation.number}?</DialogTitle>
      <DialogDescription>Os produtos dela voltam a ficar pendentes nesta sugestão. A SC continua guardada e no acompanhamento das entregas.</DialogDescription>
      <footer className="po-confirm"><DialogClose asChild><Button variant="outline">Manter vínculo</Button></DialogClose>
        <DialogClose asChild><Button variant="destructive" onClick={() => run(solicitation.id)}>Desvincular</Button></DialogClose></footer>
    </DialogContent></Dialog>
}

// Gravações de um pedido, uma de cada vez. A fila fica fora do componente porque a gravação feita ao sair da tela
// termina depois que ele desmonta; ao voltar, o pedido só é lido quando ela acaba.
const queues = new Map<string, Promise<unknown>>()
function enqueue<T>(id: string, task: () => Promise<T>) {
  const next = (queues.get(id) ?? Promise.resolve()).then(task)
  queues.set(id, next.catch(() => undefined))
  return next
}
const quantitiesDraft = (id: string) => 'pedido:' + id + ':quantidades'
// Só números válidos vão para o servidor; o campo vazio é uma digitação em andamento, não uma alteração.
const numeric = (edits: Record<number, string>) => Object.fromEntries(Object.entries(edits)
  .filter(([, v]) => v.trim() !== '' && Number.isFinite(Number(v)) && Number(v) >= 0).map(([k, v]) => [k, Number(v)])) as Record<number, number>
const without = (edits: Record<number, string>, saved: Record<number, number>) =>
  Object.fromEntries(Object.entries(edits).filter(([k, v]) => !(k in saved) || Number(v) !== saved[Number(k)])) as Record<number, string>
const failure = (error: unknown) => error instanceof Error ? error.message : 'O pedido não foi atualizado. Confere a conexão e tenta de novo.'
/** Produtos com compra que já estão numa SC vinculada, sobre o total com compra. */
function approval(order: Order) {
  const buying = order.lines.filter(l => (l.approved ?? 0) > 0)
  return { confirmed: buying.filter(l => l.confirmed).length, total: buying.length }
}
const autosaveDelay = 2000
const clock = (iso: string) => new Date(iso).toLocaleTimeString('pt-BR', { hour: '2-digit', minute: '2-digit' })

/**
 * `tab` e `onTab` guardam a aba no endereço (?aba=), para o atalho de Configurações voltar ao mesmo lugar.
 * As quantidades digitadas ficam em rascunho neste navegador e vão para o pedido 2 s depois da última digitação,
 * ao trocar de tela ou de aba do navegador e antes de qualquer outra ação do pedido.
 */
export function OrderReview({ id, initial, back, tab = '0', onTab }: { id: string; initial?: Order; back: () => void; tab?: string; onTab: (tab: string) => void }) {
  const username = useSession().user?.username ?? ''
  const { can } = useAccess()
  const read = useCallback(async (signal: AbortSignal) => { await queues.get(id); return openOrder(id, signal) }, [id])
  const [fresh, setFresh] = useState(!initial)
  const fetched = useServiceRead(read, fresh)
  const [current, setCurrent] = useState<Order | undefined>(initial)
  const order = current ?? fetched.data
  const latest = useRef(initial)
  useEffect(() => { if (order && (!latest.current || order.version >= latest.current.version)) latest.current = order }, [order])
  const [draft] = useState(() => (username && readDraft<Record<number, string>>(username, quantitiesDraft(id))) || {})
  const [edits, setEdits] = useState<Record<number, string>>(draft)
  const pending = useRef(edits)
  useEffect(() => {
    pending.current = edits
    if (!username) return
    if (Object.keys(edits).length) writeDraft(username, quantitiesDraft(id), edits)
    else clearDraft(username, quantitiesDraft(id))
  }, [edits, id, username])
  // Ao abrir, o rascunho perde o que já está no pedido ou deixou de valer (produto sem sugestão, pedido aprovado).
  const [checked, setChecked] = useState(false)
  const [restored, setRestored] = useState(0)
  if (order && !checked) {
    setChecked(true)
    const lines = new Map(order.lines.map(l => [l.itemId, l]))
    const kept = order.canEdit ? Object.fromEntries(Object.entries(draft).filter(([k, v]) => {
      const line = lines.get(Number(k))
      return line && (line.suggested ?? 0) > 0 && v.trim() !== '' && Number(v) !== line.approved
    })) : {}
    setEdits(kept)
    setRestored(Object.keys(numeric(kept)).length)
  }
  const [state, setState] = useState<{ busy: boolean; error?: string; notice?: string }>({ busy: false })
  const [saving, setSaving] = useState<{ status: 'idle' | 'saving' | 'saved' | 'failed'; at?: string; error?: string }>({ status: 'idle' })
  const dirty = Object.keys(numeric(edits)).length

  // Grava as quantidades pendentes. Roda dentro da fila, com a versão mais recente.
  const persist = useCallback(async (keepalive = false) => {
    const target = latest.current
    const quantities = numeric(pending.current)
    if (!target?.canEdit || !Object.keys(quantities).length) return true
    setSaving({ status: 'saving' })
    try {
      const next = await saveReview(id, target.version, quantities, false, keepalive)
      latest.current = next
      pending.current = without(pending.current, quantities)
      // Depois de sair da tela o componente não grava mais o rascunho: a limpeza é feita aqui.
      if (username) {
        const rest = without(readDraft<Record<number, string>>(username, quantitiesDraft(id)) ?? {}, quantities)
        if (Object.keys(rest).length) writeDraft(username, quantitiesDraft(id), rest)
        else clearDraft(username, quantitiesDraft(id))
      }
      setCurrent(next)
      setEdits(e => without(e, quantities))
      setSaving({ status: 'saved', at: new Date().toISOString() })
      return true
    } catch (error) {
      setSaving({ status: 'failed', error: failure(error) })
      return false
    }
  }, [id, username])
  const flush = useCallback((keepalive = false) => enqueue(id, () => persist(keepalive)), [id, persist])
  const run: Run = useCallback(action => enqueue(id, async () => {
    await persist()
    setState({ busy: true })
    try {
      const next = await action(latest.current!.version)
      latest.current = next
      setCurrent(next)
      setState({ busy: false })
      return true
    } catch (error) { setState({ busy: false, error: failure(error) }); return false }
  }), [id, persist])

  useEffect(() => {
    if (!dirty || !order?.canEdit) return
    const timer = setTimeout(() => void flush(), autosaveDelay)
    return () => clearTimeout(timer)
  }, [edits, dirty, order?.canEdit, flush])
  useEffect(() => {
    const hidden = () => { if (document.visibilityState === 'hidden') void flush(true) }
    const leaving = () => void flush(true)
    document.addEventListener('visibilitychange', hidden)
    window.addEventListener('pagehide', leaving)
    return () => {
      document.removeEventListener('visibilitychange', hidden)
      window.removeEventListener('pagehide', leaving)
      void flush(true)
    }
  }, [flush])

  // O vínculo não muda a versão do pedido e vale também com a revisão concluída. O erro aparece no próprio envio.
  const link = (file: File, quotation: string) => enqueue(id, async () => {
    await persist()
    const before = new Set(latest.current!.solicitations.map(s => s.id))
    const next = await linkSolicitation(id, file, quotation)
    latest.current = next
    setCurrent(next)
    const added = next.solicitations.filter(s => !before.has(s.id)).map(s => s.number)
    const { confirmed, total } = approval(next)
    setState({ busy: false, notice: added.length === 0 ? 'Esta SC já estava vinculada. Os itens dela foram lidos de novo.'
      : `SC ${added.join(', ')} vinculada. ${confirmed === 0 ? 'Nenhum produto desta sugestão está nela: confira se é a SC certa.' : `${confirmed} de ${plural(total, 'produto')} com aprovação.`}` })
  })

  // Recarrega sem perder o que foi digitado: as quantidades voltam a ser gravadas na versão nova.
  function reload() {
    latest.current = undefined
    setCurrent(undefined)
    setFresh(true)
    setState({ busy: false })
    setSaving({ status: 'idle' })
    setEdits(e => ({ ...e }))
    fetched.retry()
  }
  async function approve() {
    if (await run(version => saveReview(id, version, numeric(pending.current), true))) {
      setEdits({})
      setState({ busy: false, notice: 'Revisão concluída. Use as quantidades na SC do Soul MV e vincule o PDF dela aqui.' })
    }
  }
  const tabs = useMemo(() => order ? [...order.stages.map(s => ({ id: String(s.section), label: s.pending > 0 && !s.complete ? `${s.name} (${s.pending})` : s.name })),
    ...(order.unclassified.length ? [{ id: 'sem-tipo', label: `Sem tipo (${order.unclassified.length})` }] : []),
    { id: 'setores', label: order.sectorItems.length ? `Pedido dos setores (${order.sectorItems.length})` : 'Pedido dos setores' }] : [], [order])

  if (!order) return <>
    <Button type="button" variant="ghost" className="po-back" onClick={back}><ArrowLeft size={16} />Todas as sugestões</Button>
    {fetched.error ? <section className="stk-panel"><p role="alert">Falha ao abrir o pedido. {fetched.error}</p><Button onClick={fetched.retry}>Tentar novamente</Button></section>
      : <div role="status" className="po-loading"><span className="sr-only">Abrindo o pedido…</span><Skeleton className="po-sk-title" /><Skeleton className="po-sk-summary" /><Skeleton className="po-sk-table" /></div>}
  </>

  // Quando a lista da aba esvazia (último produto classificado ou movido), volta para o primeiro tipo.
  const active = tabs.some(t => t.id === tab) ? tab : tabs[0]?.id ?? tab
  const stage = order.stages.find(s => String(s.section) === active)
  const { confirmed, total } = approval(order)
  return <div className="po-order" aria-busy={state.busy}>
    <Button type="button" variant="ghost" className="po-back" onClick={back}><ArrowLeft size={16} />Todas as sugestões</Button>
    <header className="po-order-head"><div><h2 className="po-order-title">{order.description}</h2>
      <small>Referência {date(order.reference)} · {order.owner} · criado em {date(order.created)}{order.complete && ' · revisão concluída'}</small>
      {order.transfersCheckedAt && <small>Transferências conferidas{order.transfersCheckedBy && ' por ' + order.transfersCheckedBy} em {moment(order.transfersCheckedAt)}</small>}
      {order.notes && <p className="po-caption">{order.notes}</p>}
      <div className="po-approval"><SuggestionTag status={order.status} />{total > 0 && <span>{confirmed} de {plural(total, 'produto')} na SC</span>}
        {order.solicitations.length > 0 && <ul aria-label="SCs vinculadas">{order.solicitations.map(s => <li key={s.id}>SC {s.number}
          {can('PurchasingEdit') && <Unlink solicitation={s} run={sc => void run(() => unlinkSolicitation(order.id, sc))} />}</li>)}</ul>}</div></div>
      <div className="po-order-actions">
        {order.solicitations.length > 0 && can('SolicitationsView') && <Button asChild variant="outline"><Link to={deliveriesHref()}><Truck size={16} aria-hidden="true" />Acompanhar entregas</Link></Button>}
        {can('PurchasingEdit') && can('SolicitationsEdit') && <SolicitationUpload trigger={<Button variant="outline" disabled={state.busy}>Vincular SC</Button>} title="Vincular SC à sugestão"
          description="Envie o PDF da SC feita no Soul MV com esta sugestão. Os produtos que estão nela ficam aprovados." submit="Ler e vincular" send={link} />}
        {order.canEdit && <Button variant="outline" disabled={state.busy} onClick={() => void run(version => recalculate(order.id, version))}>Recalcular pedido</Button>}
      </div>
    </header>
    <Summary order={order} edits={edits} />
    {order.mirrorBeforeTransfers && !order.complete && <p role="status" className="po-notice">O espelho em uso foi importado
      {order.mirrorImportedAt && ' em ' + moment(order.mirrorImportedAt)}, antes da conferência das transferências. O saldo pode não incluir o que foi recebido.
      Gere e importe um espelho novo e recalcule o pedido.</p>}
    {order.pendingStocks.length > 0 && !order.complete && <p role="status" className="po-notice"><span>
      {order.pendingStocks.length === 1 ? 'O estoque ' : 'Os estoques '}{order.pendingStocks.map(s => s.code + ' ' + s.name).join(', ')}
      {order.pendingStocks.length === 1 ? ' tem saldo no espelho e ainda não foi classificado. O saldo dele' : ' têm saldo no espelho e ainda não foram classificados. O saldo deles'} fica
      fora do pedido. Classifique os estoques e recalcule o pedido.</span>
      {can('CatalogEdit') && <Link to={storesHref()}>Classificar estoques</Link>}</p>}
    {order.configChanges.length > 0 && !order.complete && <ConfigChanges order={order} run={run}
      applied={() => setState({ busy: false, notice: 'Configuração aplicada. Os produtos que mudaram foram recalculados.' })} />}
    {!order.currentProjection && !order.complete && <p role="status" className="po-notice">Este pedido foi calculado com regras anteriores. Recalcule o pedido antes de revisar.</p>}
    {state.error && <div role="alert" className="po-notice" data-tone="error"><span>{state.error}</span><Button variant="outline" size="sm" onClick={reload}>Recarregar pedido</Button></div>}
    {restored > 0 && dirty > 0 && <p role="status" className="po-notice">{restored === 1
      ? 'Voltou 1 quantidade digitada antes de sair desta tela. ' + (saving.status === 'failed' ? 'Ela continua guardada neste navegador.' : 'Ela é salva no pedido em instantes.')
      : `Voltaram ${restored} quantidades digitadas antes de sair desta tela. ` + (saving.status === 'failed' ? 'Elas continuam guardadas neste navegador.' : 'Elas são salvas no pedido em instantes.')}</p>}
    <p role="status" className="po-caption po-state">{state.busy ? 'Salvando e recalculando…' : state.notice}</p>
    <section className="stk-panel po-review">
      <Tabs.Root value={active} onValueChange={onTab}>
        <PageTabList label="Tipos de produto do pedido" tabs={tabs} />
        {stage && <Tabs.Content value={active}><StagePanel order={order} stage={stage} edits={edits} run={run} error={state.error}
          setEdit={(itemId, v) => setEdits(e => ({ ...e, [itemId]: v }))} /></Tabs.Content>}
        {active === 'sem-tipo' && <Tabs.Content value="sem-tipo"><Unclassified order={order} run={run} /></Tabs.Content>}
        {active === 'setores' && <Tabs.Content value="setores"><SectorOrders order={order} /></Tabs.Content>}
      </Tabs.Root>
      {order.canEdit && <footer className="po-review-foot po-order-foot">
        <div><small role="status">{dirty ? saving.status === 'saving' ? 'Salvando as quantidades…'
          : saving.status === 'failed' ? `Guardadas neste navegador, ainda não salvas no pedido. ${saving.error}`
          : `${dirty} ${dirty === 1 ? 'alteração' : 'alterações'}: salva sozinha em instantes ou ao sair da tela`
          : saving.status === 'saved' && saving.at ? 'Quantidades salvas às ' + clock(saving.at) : 'Todas as quantidades estão salvas'}</small></div>
        {dirty > 0 && saving.status === 'failed'
          ? <Button variant="outline" disabled={state.busy} onClick={reload}>Tentar de novo</Button>
          : <Button variant="outline" disabled={!dirty || state.busy || saving.status === 'saving'} onClick={() => void flush()}>Salvar agora</Button>}
        {can('PurchasingApprove') && <Dialog><DialogTrigger asChild><Button disabled={state.busy}>Concluir revisão</Button></DialogTrigger>
          <DialogContent><DialogTitle>Concluir a revisão?</DialogTitle>
            <DialogDescription>As quantidades de todos os tipos ficam gravadas e a sugestão deixa de aceitar alterações. A SC pode ser vinculada depois.{dirty > 0 && ` As ${dirty} alterações ainda não salvas entram na conclusão.`}</DialogDescription>
            <footer className="po-confirm"><DialogClose asChild><Button variant="outline">Voltar à revisão</Button></DialogClose>
              <DialogClose asChild><Button onClick={() => void approve()}>Concluir revisão</Button></DialogClose></footer>
          </DialogContent></Dialog>}
      </footer>}
    </section>
  </div>
}
