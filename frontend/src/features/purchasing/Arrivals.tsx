import { useCallback, useMemo, useState, type MouseEvent } from 'react'
import { Link } from 'react-router-dom'
import {
  CalendarDays, CircleDashed, Clock3, Coins, FileQuestion, FileText, PackageCheck, PackageOpen, Receipt, ShoppingCart, Truck, type LucideIcon,
} from 'lucide-react'
import { Quantity } from '@/components/shared/Quantity'
import { readArrivals, type ArrivalLine, type ArrivalOverview, type ArrivalStatus } from '@/api/arrivals'
import { ocLabel, ocsLabel } from '@/api/purchaseOrders'
import { SectionPanel, StatCard } from '@/components/fiora/shared'
import { Button } from '@/components/ui/button'
import { Skeleton } from '@/components/ui/skeleton'
import { Empty, ExportButtons, SearchField, TableFooter, day, matches, plural, usePaged } from '@/features/home-dashboard/parts'
import { ItemName, Table } from '@/features/stock/presentation'
import { StockSelect } from '@/features/stock/StockSelect'
import { count, money, percent } from '@/lib/format'
import { useServiceRead } from '@/lib/useServiceRead'
import { trackingPath } from '@/modules'
import { unitLabel } from '@/lib/units'
import '@/features/home-dashboard/home.css'
import '@/features/product/product.css'
import './arrivals.css'

type Tone = 'critical' | 'warning' | 'regular' | 'neutral'
const statuses: Record<ArrivalStatus, { label: string; tone: Tone; icon: LucideIcon }> = {
  Atrasado: { label: 'Atrasado', tone: 'critical', icon: Clock3 },
  SemOc: { label: 'Sem OC', tone: 'warning', icon: FileQuestion },
  Parcial: { label: 'Chegada parcial', tone: 'neutral', icon: PackageOpen },
  Aguardando: { label: 'A caminho', tone: 'neutral', icon: Truck },
  Recebido: { label: 'Recebido', tone: 'regular', icon: PackageCheck },
}
/** Filtro da tabela: uma situação ou "a caminho" (parcial e aguardando juntos). */
type Filter = ArrivalStatus | 'Caminho' | ''
const filters: { value: Filter; label: string }[] = [
  { value: '', label: 'Todas as situações' }, { value: 'Atrasado', label: 'Atrasados' }, { value: 'Caminho', label: 'A caminho ou parciais' },
  { value: 'SemOc', label: 'Sem OC' }, { value: 'Recebido', label: 'Recebidos' },
]
const fits = (line: ArrivalLine, filter: Filter) => !filter || line.status === filter || (filter === 'Caminho' && (line.status === 'Parcial' || line.status === 'Aguardando'))

function Status({ line }: { line: ArrivalLine }) {
  const { label, tone, icon: Icon } = statuses[line.status]
  const detail = line.status === 'Atrasado' ? `${plural(line.daysLate, 'dia')} de atraso`
    : line.status === 'SemOc' ? 'Sem OC registrada para o pedido'
    : line.status === 'Recebido' ? (line.lastArrival ? 'Completo em ' + day(line.lastArrival) : 'Completo')
    : line.promisedOn ? 'Prevista para ' + day(line.promisedOn) : ''
  return <span className="hd-cell"><span className="pd-status arv-status" data-tone={tone}><Icon size={14} aria-hidden="true" />{label}</span>
    {detail && <small>{detail}</small>}</span>
}

/** Andamento por etapa: a fração dos itens com tudo recebido, na escala de 0 a 100%. Clicar filtra a tabela. */
function Stages({ data, stage, choose }: { data: ArrivalOverview; stage: number | null; choose: (stage: number | null) => void }) {
  return <SectionPanel className="hd-block" title="Andamento por etapa"
    description="Itens com tudo recebido sobre os itens aprovados da etapa. Escolha uma etapa para filtrar a tabela dos itens.">
    <ol className="arv-meters" aria-label="Itens recebidos por etapa. Escolha uma etapa para filtrar a tabela.">
      {data.stages.map(s => {
        const share = s.items ? s.received / s.items : 0
        const open = s.partial + s.waiting
        const parts = [s.late && plural(s.late, 'atrasado'), open && `${count(open)} a caminho`, s.withoutOrder && `${count(s.withoutOrder)} sem OC`].filter(Boolean)
        const done = `${count(s.received)} de ${count(s.items)} ${s.items === 1 ? 'item recebido' : 'itens recebidos'}`
        return <li key={s.section}><button type="button" className="arv-meter" aria-pressed={stage === s.section}
          aria-label={`${s.name}: ${done}, ${percent(share, { fraction: true })}.${parts.length ? ' ' + parts.join(', ') + '.' : ''} ${stage === s.section ? 'Limpar o filtro.' : 'Filtrar a tabela.'}`}
          onClick={() => choose(stage === s.section ? null : s.section)}>
          <span className="arv-meter-head"><strong>{s.name}</strong><span>{percent(share, { fraction: true })}</span></span>
          <span className="arv-track" aria-hidden="true"><i style={{ width: `${(share * 100).toFixed(2)}%` }} /></span>
          <small>{done}{parts.length > 0 && ' · ' + parts.join(' · ')}</small>
        </button></li>
      })}
    </ol>
  </SectionPanel>
}

function Recent({ data }: { data: ArrivalOverview }) {
  return <SectionPanel className="hd-block" title="Chegadas recentes" description="O que as notas fiscais registraram contra as OCs deste pedido, da mais recente para a mais antiga.">
    {data.recent.length
      ? <ol className="arv-timeline">{data.recent.map((e, i) => <li key={e.itemId + e.invoice + e.receivedOn + i}>
        <time dateTime={e.receivedOn}>{day(e.receivedOn)}</time>
        <div><strong>{e.name}</strong><small>{e.code} · NF {e.invoice} · {e.supplier}{e.order ? ' · ' + ocLabel(e.order) : ''}</small></div>
        <span className="arv-qty"><Quantity value={e.quantity} unit={e.unit} /></span>
      </li>)}</ol>
      : <Empty icon={Receipt} title="Nenhuma chegada registrada">Registre os produtos de cada nota em <Link to={trackingPath}>Acompanhamento de NFs</Link>, na aba Registro de Produtos do card, informando a OC.</Empty>}
  </SectionPanel>
}

function Items({ data, filter, setFilter, stage, setStage }: {
  data: ArrivalOverview; filter: Filter; setFilter: (f: Filter) => void; stage: number | null; setStage: (s: number | null) => void
}) {
  const [search, setSearch] = useState('')
  const rows = useMemo(() => data.lines.filter(l => fits(l, filter) && (stage == null || l.section === stage) && matches(l, search)),
    [data.lines, filter, stage, search])
  const paged = usePaged(rows)
  const chosen = data.stages.find(s => s.section === stage)
  const title = 'Itens do pedido'
  return <SectionPanel id="arv-itens" className="hd-block" title={title}
    description="Aprovado no pedido, pedido nas OCs registradas para ele e recebido pelo Registro de Produtos das NFs. Atrasado: OC com entrega prometida vencida e saldo a receber."
    action={<span className="hd-summary">{plural(data.lines.length, 'item', 'itens')}<small>aprovados</small></span>}>
    <div className="hd-tools">
      <SearchField label="Buscar código ou produto" value={search} onChange={v => { setSearch(v); paged.reset() }} />
      <StockSelect label="Filtrar por situação" value={filter} onChange={v => { setFilter(v as Filter); paged.reset() }} options={filters} />
      {chosen && <p className="hd-chip">Etapa {chosen.name}
        <button type="button" className="stk-disclosure" onClick={() => { setStage(null); paged.reset() }}>Ver todas as etapas</button></p>}
    </div>
    <Table title={title} numeric={[1, 2, 3, 4]} columns={['Produto', 'Aprovado', 'Nas OCs', 'Recebido', 'Falta', 'Situação', 'Fornecedor']}>
      {paged.rows.map(l => <tr key={l.itemId} data-status={l.status}>
        <th scope="row"><ItemName name={l.name} code={l.code} unit={l.unit} /></th>
        <td className="numeric" data-label="Aprovado"><Quantity value={l.approved} unit={l.unit} /></td>
        <td className="numeric" data-label="Nas OCs">{l.orders.length
          ? <span className="hd-cell"><Quantity value={l.ordered} unit={l.unit} /><small>{ocsLabel(l.orders)}</small></span>
          : <span className="hd-muted">Sem OC</span>}</td>
        <td className="numeric" data-label="Recebido">{l.received > 0
          ? <span className="hd-cell"><Quantity value={l.received} unit={l.unit} />{l.lastArrival && <small>última em {day(l.lastArrival)}</small>}</span>
          : <span className="hd-muted">Nada ainda</span>}</td>
        <td className="numeric" data-label="Falta">{l.orders.length ? <Quantity value={l.missing} unit={l.unit} /> : '—'}</td>
        <td data-label="Situação"><Status line={l} /></td>
        <td data-label="Fornecedor">{l.suppliers.length ? l.suppliers.join('; ') : <span className="hd-muted">—</span>}</td>
      </tr>)}
    </Table>
    {!rows.length && <p className="hd-filtered" role="status">Nenhum item com esses filtros. Tira algum e tenta de novo.</p>}
    <TableFooter total={rows.length} noun={['item', 'itens']} paged={paged}>
      <ExportButtons disabled={!rows.length} build={() => ({
        filename: 'chegadas-' + data.today, title: 'Chegada dos itens: ' + data.selected!.description, sheet: 'Chegadas',
        reference: `Pedido ${data.selected!.description}, referência ${day(data.selected!.reference)}. Chegadas pelo Registro de Produtos das NFs até ${day(data.today)}.`,
        columns: [
          { header: 'Código', width: 12 }, { header: 'Produto', width: 48 }, { header: 'Etapa', width: 16 }, { header: 'Unidade', width: 10 },
          { header: 'Aprovado', width: 12 }, { header: 'Nas OCs', width: 12 }, { header: 'Recebido', width: 12 }, { header: 'Falta', width: 12 },
          { header: 'Situação', width: 16 }, { header: 'Entrega prevista', width: 16 }, { header: 'Dias de atraso', width: 14 },
          { header: 'Última chegada', width: 16 }, { header: 'OCs', width: 20 }, { header: 'Fornecedor', width: 30 },
        ],
        rows: rows.map(l => [l.code, l.name, l.stage, unitLabel(l.unit), l.approved, l.ordered, l.received, l.missing, statuses[l.status].label,
          day(l.promisedOn, ''), l.daysLate || '', day(l.lastArrival, ''), l.orders.join(', '), l.suppliers.join('; ')]),
      })} />
    </TableFooter>
  </SectionPanel>
}

function Loose({ data }: { data: ArrivalOverview }) {
  if (!data.loose.length) return null
  return <SectionPanel className="hd-block" title="Chegadas sem OC ligada"
    description={`Produtos deste pedido registrados em NF desde ${day(data.selected!.reference)} sem uma OC registrada no Fiora. Não contam no recebido: confira a OC no Registro de Produtos da nota.`}
    action={<Button asChild variant="outline" size="sm"><Link to={trackingPath}>Abrir notas fiscais</Link></Button>}>
    <Table title="Chegadas sem OC ligada" numeric={[2]} columns={['Data', 'Produto', 'Quantidade', 'Nota e fornecedor', 'OC informada']}>
      {data.loose.map((e, i) => <tr key={e.itemId + e.invoice + e.receivedOn + i}>
        <th scope="row">{day(e.receivedOn)}</th>
        <td data-label="Produto"><ItemName name={e.name} code={e.code} /></td>
        <td className="numeric" data-label="Quantidade"><Quantity value={e.quantity} unit={e.unit} /></td>
        <td data-label="Nota e fornecedor"><span className="hd-cell"><span>NF {e.invoice}</span><small>{e.supplier}</small></span></td>
        <td data-label="OC informada">{e.order ? <span className="hd-cell"><span>{e.order}</span><small>Não registrada para o produto</small></span> : <span className="hd-muted">Nenhuma</span>}</td>
      </tr>)}
    </Table>
  </SectionPanel>
}

function Suppliers({ data }: { data: ArrivalOverview }) {
  return <SectionPanel className="hd-block" title="Por fornecedor" description="OCs deste pedido por fornecedor. Entregue: a quantidade da OC chegou inteira nas notas.">
    {data.suppliers.length
      ? <Table title="OCs por fornecedor" numeric={[1, 2, 3, 4]} columns={['Fornecedor', 'OCs', 'Entregues', 'Atrasadas', 'Em aberto', 'Última chegada']}>
        {data.suppliers.map(s => <tr key={s.supplier}>
          <th scope="row">{s.supplier}</th>
          <td className="numeric" data-label="OCs">{count(s.orders)}</td>
          <td className="numeric" data-label="Entregues">{count(s.delivered)}</td>
          <td className="numeric" data-label="Atrasadas">{s.late ? <span className="arv-late"><Clock3 size={13} aria-hidden="true" />{count(s.late)}</span> : '0'}</td>
          <td className="numeric" data-label="Em aberto">{count(s.open)}</td>
          <td data-label="Última chegada">{day(s.lastArrival, 'Nenhuma ainda')}</td>
        </tr>)}
      </Table>
      : <Empty icon={ShoppingCart} title="Nenhuma OC registrada para este pedido">Registre as OCs em Ordens de compra, na lista Aprovados sem OC.</Empty>}
  </SectionPanel>
}

function Kpis({ data, show }: { data: ArrivalOverview; show: (filter: Filter) => (event: MouseEvent<HTMLAnchorElement>) => void }) {
  const lines = data.lines
  const done = lines.filter(l => l.status === 'Recebido').length
  const late = lines.filter(l => l.status === 'Atrasado')
  const partial = lines.filter(l => l.status === 'Parcial').length
  const coming = partial + lines.filter(l => l.status === 'Aguardando').length
  const missing = lines.filter(l => l.status === 'SemOc').length
  const worst = Math.max(0, ...late.map(l => l.daysLate))
  const last = data.recent[0]
  const share = lines.length ? done / lines.length : 0
  return <div className="stats-grid pd-kpis" role="list" aria-label="Números da chegada">
    <div role="listitem"><StatCard icon={PackageCheck} title="Chegada completa" value={percent(share, { fraction: true })} tone={done === lines.length ? 'regular' : undefined}
      description={`${count(done)} de ${plural(lines.length, 'item', 'itens')} com tudo recebido`} href="#arv-itens" onNavigate={show('Recebido')} /></div>
    <div role="listitem"><StatCard icon={Clock3} title="Atrasados" value={count(late.length)} unit={late.length === 1 ? 'item' : 'itens'} tone={late.length ? 'critical' : undefined}
      description={late.length ? `Maior atraso: ${plural(worst, 'dia')} após a promessa` : 'Nenhuma OC com entrega vencida'} href="#arv-itens" onNavigate={show('Atrasado')} /></div>
    <div role="listitem"><StatCard icon={Truck} title="A caminho" value={count(coming)} unit={coming === 1 ? 'item' : 'itens'}
      description={partial ? `${plural(partial, 'item', 'itens')} com chegada parcial` : 'Com OC e entrega dentro do prazo'} href="#arv-itens" onNavigate={show('Caminho')} /></div>
    <div role="listitem"><StatCard icon={FileQuestion} title="Sem OC" value={count(missing)} unit={missing === 1 ? 'item' : 'itens'} tone={missing ? 'warning' : undefined}
      description={missing ? 'Sem OC registrada, a chegada não tem o que acompanhar' : 'Todos os itens têm OC registrada'} href="#arv-itens" onNavigate={show('SemOc')} /></div>
    <div role="listitem"><StatCard icon={Coins} title="Valor recebido" value={money(data.receivedValue)}
      description={`De ${money(data.approvedValue)} aprovados, pelo preço do pedido${data.partialValue ? '. Parcial: há item sem preço' : ''}`} /></div>
    <div role="listitem"><StatCard icon={CalendarDays} title="Última chegada" value={last ? day(last.receivedOn) : 'Nenhuma'}
      description={last ? `NF ${last.invoice} · ${last.supplier}` : 'Nenhuma NF registrou produtos deste pedido'} /></div>
  </div>
}

function Loading() {
  return <div className="pd-stack arv" role="status" aria-busy="true"><span className="sr-only">Conferindo o que já chegou…</span>
    <div className="arv-head"><Skeleton className="arv-sk-select" /><Skeleton className="arv-sk-button" /></div>
    <Skeleton className="arv-sk-line" />
    <div className="stats-grid pd-kpis">{[1, 2, 3, 4, 5, 6].map(i => <Skeleton key={i} className="arv-sk-stat" />)}</div>
    <div className="pd-pair">{[1, 2].map(i => <div key={i} className="arv-sk-panel"><Skeleton className="arv-sk-title" />
      {[1, 2, 3, 4].map(j => <Skeleton key={j} className="arv-sk-row" />)}</div>)}</div>
    <div className="arv-sk-panel"><Skeleton className="arv-sk-title" />{[1, 2, 3, 4, 5].map(j => <Skeleton key={j} className="arv-sk-row" />)}</div>
  </div>
}

/** Mantém o pedido anterior na tela enquanto o novo carrega (sem piscar o Skeleton). */
function useLatest<T>(value: T | undefined) {
  const [latest, setLatest] = useState<T | undefined>(value)
  if (value !== undefined && value !== latest) setLatest(value)
  return value !== undefined ? value : latest
}

/**
 * Acompanhamento da chegada dos produtos de um pedido aprovado, para os gestores. A chegada vem do Registro de Produtos
 * das NFs, ligado às OCs do pedido pelo número e pelo produto.
 */
export function Arrivals({ request, choose, open }: { request: string | null; choose: (request: string | null) => void; open: (id: string) => void }) {
  const read = useCallback((signal: AbortSignal) => readArrivals(request, signal), [request])
  const { data: current, loading, error, retry } = useServiceRead(read)
  const data = useLatest(current)
  const [filter, setFilter] = useState<Filter>('')
  const [stage, setStage] = useState<number | null>(null)
  if (!data && loading) return <Loading />
  if (!data) return <div className="arv-error"><p role="alert">Falha ao consultar as chegadas. {error}</p><Button onClick={retry}>Tentar novamente</Button></div>
  if (!data.selected) return <Empty icon={CircleDashed} title={request ? 'Pedido não encontrado entre os aprovados' : 'Nenhum pedido aprovado nos últimos 12 meses'}>
    {request ? <>Ele pode ainda estar em revisão. <button type="button" className="stk-disclosure" onClick={() => choose(null)}>Abrir o aprovado mais recente</button></>
      : 'Quando um pedido for aprovado, a chegada dos produtos aparece aqui.'}</Empty>
  const selected = data.selected
  function show(next: Filter) {
    return (event: MouseEvent<HTMLAnchorElement>) => {
      event.preventDefault()
      setFilter(next)
      setStage(null)
      const target = document.getElementById('arv-itens-title')
      target?.scrollIntoView({ behavior: window.matchMedia('(prefers-reduced-motion: reduce)').matches ? 'auto' : 'smooth', block: 'start' })
      target?.focus({ preventScroll: true })
    }
  }
  function change(id: string) {
    setFilter('')
    setStage(null)
    choose(id)
  }
  return <div className="pd-stack arv" aria-busy={loading}>
    <div className="arv-head">
      <div className="arv-picker"><span id="arv-picker-label">Pedido aprovado</span>
        <StockSelect label="Pedido aprovado" value={selected.id} onChange={change}
          options={data.requests.map(r => ({ value: r.id, label: `${r.description} · ${day(r.reference)}` }))} /></div>
      <Button variant="outline" size="sm" onClick={() => open(selected.id)}><FileText aria-hidden="true" />Abrir o pedido</Button>
    </div>
    <ul className="hd-freshness" aria-label="Sobre os números">
      <li><CalendarDays size={15} aria-hidden="true" />Referência <strong>{day(selected.reference)}</strong></li>
      <li><ShoppingCart size={15} aria-hidden="true" /><strong>{plural(selected.items, 'item aprovado', 'itens aprovados')}</strong></li>
      <li><Receipt size={15} aria-hidden="true" />Chegadas pelo Registro de Produtos das NFs até <strong>{day(data.today)}</strong></li>
    </ul>
    {loading && <p className="sr-only" role="status">Abrindo o pedido escolhido…</p>}
    <Kpis data={data} show={show} />
    <div className="pd-pair"><Stages data={data} stage={stage} choose={s => { setStage(s); setFilter('') }} /><Recent data={data} /></div>
    <Items data={data} filter={filter} setFilter={setFilter} stage={stage} setStage={setStage} />
    <Loose data={data} />
    <Suppliers data={data} />
  </div>
}
