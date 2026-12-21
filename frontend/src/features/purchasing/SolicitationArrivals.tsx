import { useCallback, useMemo, useState, type MouseEvent } from 'react'
import { CalendarDays, CircleDashed, Clock3, Coins, ExternalLink, PackageCheck, Receipt, ShoppingCart, Truck, Wallet } from 'lucide-react'
import { quotationsLabel, readSolicitationTracking, solicitationStatus, type Solicitation, type SolicitationLine, type SolicitationTracking } from '@/api/solicitations'
import { SectionPanel, StatCard } from '@/components/fiora/shared'
import { SegmentedChoice } from '@/components/shared/SegmentedChoice'
import { Button } from '@/components/ui/button'
import { Skeleton } from '@/components/ui/skeleton'
import { Empty, ExportButtons, SearchField, TableFooter, day, plural, usePaged } from '@/features/home-dashboard/parts'
import { ItemName, Table } from '@/features/stock/presentation'
import { StockSelect } from '@/features/stock/StockSelect'
import { count, money, percent, quantity } from '@/lib/format'
import { useServiceRead } from '@/lib/useServiceRead'
import { Delay, arrivalLabel, delayText, value } from './SolicitationParts'
import '@/features/home-dashboard/home.css'
import '@/features/product/product.css'
import './arrivals.css'

type Filter = '' | 'late' | 'open' | 'done'
const filters: { value: Filter; label: string }[] = [
  { value: '', label: 'Todos os itens' }, { value: 'late', label: 'Com atraso' }, { value: 'open', label: 'Com saldo a receber' },
  { value: 'done', label: 'Recebidos' },
]
const fits = (l: SolicitationLine, f: Filter) => !f || (f === 'late' ? l.daysLate > 0 : f === 'open' ? l.pending : !l.pending)
const search = (l: SolicitationLine, term: string) => {
  const t = term.trim().toLocaleUpperCase('pt-BR')
  return !t || l.code.includes(t) || l.description.toLocaleUpperCase('pt-BR').includes(t)
}

function Kpis({ s, show }: { s: Solicitation; show: (f: Filter) => (event: MouseEvent<HTMLAnchorElement>) => void }) {
  const done = s.lines.filter(l => !l.pending).length
  const share = s.requestedValue ? s.receivedValue / s.requestedValue : 0
  const lateDone = s.lines.filter(l => !l.lateOpen && l.daysLate > 0).length
  const last = s.lines.flatMap(l => l.arrivals).sort((a, b) => b.date.localeCompare(a.date))[0]
  return <div className="stats-grid pd-kpis" role="list" aria-label="Números da solicitação">
    <div role="listitem"><StatCard icon={Wallet} title="Valor solicitado" value={money(s.requestedValue)}
      description={`Quantidade × último preço do Soul MV${s.lines.some(l => l.requestedValue == null) ? '. Parcial: há item sem preço' : ''}`} /></div>
    <div role="listitem"><StatCard icon={Coins} title="Valor recebido" value={money(s.receivedValue)} tone={s.receivedValue >= s.requestedValue && s.requestedValue > 0 ? 'regular' : undefined}
      description={`${percent(share, { fraction: true })} do solicitado, pelo valor das notas${s.lines.some(l => l.delivered > 0 && l.receivedValue == null) ? '. Parcial: chegada sem valor' : ''}`} /></div>
    <div role="listitem"><StatCard icon={PackageCheck} title="Itens recebidos" value={`${count(done)} de ${count(s.lines.length)}`}
      description={done === s.lines.length ? 'Tudo chegou' : `${plural(s.lines.length - done, 'item', 'itens')} com saldo a receber`} href="#sol-itens" onNavigate={show(done === s.lines.length ? 'done' : 'open')} /></div>
    <div role="listitem"><StatCard icon={Clock3} title="Atrasos" value={count(s.lateItems)} unit={s.lateItems === 1 ? 'item' : 'itens'} tone={s.lateItems ? 'critical' : undefined}
      description={s.lateItems ? `Maior atraso: ${plural(s.daysLate, 'dia')} após a data máxima` : lateDone ? `${plural(lateDone, 'item chegou', 'itens chegaram')} depois da data máxima` : s.deadline ? 'Nenhum item vencido' : 'Sem data máxima no relatório'}
      href="#sol-itens" onNavigate={show('late')} /></div>
    <div role="listitem"><StatCard icon={CalendarDays} title="Data máxima" value={s.deadline ? day(s.deadline) : 'Sem data'}
      description={s.issuedOn ? 'Emitida em ' + day(s.issuedOn) : 'Emissão não informada'} /></div>
    <div role="listitem"><StatCard icon={Truck} title="Última chegada" value={last ? day(last.date) : 'Nenhuma'}
      description={last ? [last.invoice ? 'NF ' + last.invoice : 'Sem nota', last.origin].join(' · ') : 'Nada desta solicitação entrou ainda'} /></div>
  </div>
}

function Items({ s, today, filter, setFilter }: { s: Solicitation; today: string; filter: Filter; setFilter: (f: Filter) => void }) {
  const [term, setTerm] = useState('')
  const rows = useMemo(() => s.lines.filter(l => fits(l, filter) && search(l, term)), [s.lines, filter, term])
  const paged = usePaged(rows)
  const title = 'Itens da solicitação'
  return <SectionPanel id="sol-itens" className="hd-block" title={title}
    description="Quantidade e valor solicitados no Soul MV contra o que chegou. Atraso: dias depois da data máxima, até hoje para o que falta ou até a chegada que completou o item."
    action={<span className="hd-summary">{plural(s.lines.length, 'item', 'itens')}<small>solicitados</small></span>}>
    <div className="hd-tools">
      <SearchField label="Buscar código ou produto" value={term} onChange={v => { setTerm(v); paged.reset() }} />
      <StockSelect label="Filtrar os itens" value={filter} onChange={v => { setFilter(v as Filter); paged.reset() }} options={filters} />
    </div>
    <Table title={title} numeric={[1, 2, 3, 4]}
      columns={['Produto', 'Quantidade solicitada', 'Quantidade recebida', 'Valor solicitado', 'Valor recebido', 'Atrasos']}>
      {paged.rows.map(l => <tr key={l.id} data-pending={l.pending || undefined}>
        <th scope="row"><ItemName name={l.description} code={l.code} detail={l.unit} /></th>
        <td className="numeric" data-label="Quantidade solicitada">{quantity(l.quantity)}</td>
        <td className="numeric" data-label="Quantidade recebida">{l.delivered > 0
          ? <span className="hd-cell">{quantity(l.delivered)}<small>{l.pending ? `faltam ${quantity(l.missing)}` : 'completo'}</small></span>
          : <span className="hd-muted">Nada ainda</span>}</td>
        <td className="numeric" data-label="Valor solicitado">{value(l.requestedValue, 'Sem preço')}</td>
        <td className="numeric" data-label="Valor recebido">{l.delivered > 0 ? value(l.receivedValue, 'Sem valor') : '—'}</td>
        <td data-label="Atrasos"><Delay line={l} deadline={s.deadline} closed={s.closed} /></td>
      </tr>)}
    </Table>
    {!rows.length && <p className="hd-filtered" role="status">Nenhum item com esses filtros. Tira algum e tenta de novo.</p>}
    <TableFooter total={rows.length} noun={['item', 'itens']} paged={paged}>
      <ExportButtons disabled={!rows.length} build={() => ({
        filename: `solicitacao-${s.number}-${today}`, title: `Chegada da solicitação ${s.number}`, sheet: 'Solicitação',
        reference: `Solicitação ${s.number}${s.quotations.length ? ', ' + quotationsLabel(s.quotations) : ''}. Recebido pelas entradas do Soul MV, NFs conferidas e Registro de Produtos até ${day(today)}.`,
        columns: [
          { header: 'Código', width: 12 }, { header: 'Produto', width: 48 }, { header: 'Unidade', width: 18 }, { header: 'Quantidade solicitada', width: 14 },
          { header: 'Quantidade recebida', width: 14 }, { header: 'Falta', width: 12 }, { header: 'Valor solicitado', width: 16 },
          { header: 'Valor recebido', width: 16 }, { header: 'Atraso (dias)', width: 12 }, { header: 'Prazo', width: 26 }, { header: 'Chegadas', width: 60 },
        ],
        rows: rows.map(l => [l.code, l.description, l.unit, l.quantity, l.delivered, l.missing, l.requestedValue ?? '', l.receivedValue ?? '',
          l.daysLate || '', delayText(l, s.deadline, s.closed).text, l.arrivals.map(a => `${arrivalLabel(a)} (${quantity(a.quantity)})`).join('; ')]),
      })} />
    </TableFooter>
  </SectionPanel>
}

function Arrived({ s }: { s: Solicitation }) {
  const all = s.lines.flatMap(l => l.arrivals.map(a => ({ ...a, line: l }))).sort((a, b) => b.date.localeCompare(a.date))
  const recent = all.slice(0, 12)
  return <SectionPanel className="hd-block" title="Chegadas"
    description={`O que entrou dos produtos desta solicitação, da mais recente para a mais antiga${all.length > recent.length ? ` (12 de ${count(all.length)})` : ''}.`}>
    {recent.length
      ? <ol className="arv-timeline">{recent.map((a, i) => <li key={a.line.id + a.date + (a.invoice ?? '') + i}>
        <time dateTime={a.date}>{day(a.date)}</time>
        <div><strong>{a.line.description}</strong><small>{[a.line.code, a.invoice ? 'NF ' + a.invoice : 'sem nota', a.supplier, a.origin].filter(Boolean).join(' · ')}</small></div>
        <span className="arv-qty">{quantity(a.quantity)}{a.value != null && <small>{money(a.value)}</small>}</span>
      </li>)}</ol>
      : <Empty icon={Receipt} title="Nada chegou ainda">As chegadas aparecem quando o Soul MV lança a entrada (importada em Atualização de dados), quando a NF é conferida na criação do cartão ou quando o produto é registrado no card da nota.</Empty>}
  </SectionPanel>
}

function Overview({ data, choose }: { data: SolicitationTracking; choose: (id: number) => void }) {
  const paged = usePaged(data.solicitations, 10)
  return <SectionPanel className="hd-block" title="Todas as solicitações acompanhadas"
    description="Valores e atrasos de cada solicitação. Escolha uma para ver os itens.">
    <Table title="Solicitações acompanhadas" numeric={[1, 2, 3, 4]} columns={['Solicitação', 'Itens recebidos', 'Valor solicitado', 'Valor recebido', 'Atrasos', 'Situação']}>
      {paged.rows.map(s => <tr key={s.id} aria-current={data.selected?.id === s.id || undefined}>
        <th scope="row"><button type="button" className="stk-disclosure" onClick={() => choose(s.id)}>Solicitação {s.number}</button>
          <small className="stk-code">{[quotationsLabel(s.quotations), s.requester, s.deadline && 'até ' + day(s.deadline)].filter(Boolean).join(' · ')}</small></th>
        <td className="numeric" data-label="Itens recebidos">{count(s.complete)} de {count(s.items)}</td>
        <td className="numeric" data-label="Valor solicitado">{money(s.requestedValue)}</td>
        <td className="numeric" data-label="Valor recebido">{money(s.receivedValue)}</td>
        <td className="numeric" data-label="Atrasos">{s.lateItems
          ? <span className="hd-cell"><span className="sol-delay" data-open><Clock3 size={13} aria-hidden="true" />{plural(s.lateItems, 'item', 'itens')}</span><small>até {plural(s.daysLate, 'dia')}</small></span>
          : <span className="hd-muted">Nenhum</span>}</td>
        <td data-label="Situação"><span className="poc-status" data-status={s.status}>{solicitationStatus[s.status] ?? s.status}</span></td>
      </tr>)}
    </Table>
    <TableFooter total={data.solicitations.length} noun={['solicitação', 'solicitações']} paged={paged} />
  </SectionPanel>
}

function Loading() {
  return <div className="pd-stack arv" role="status" aria-busy="true"><span className="sr-only">Conferindo o que chegou das solicitações…</span>
    <div className="arv-head"><Skeleton className="arv-sk-select" /><Skeleton className="arv-sk-button" /></div>
    <Skeleton className="arv-sk-line" />
    <div className="stats-grid pd-kpis">{[1, 2, 3, 4, 5, 6].map(i => <Skeleton key={i} className="arv-sk-stat" />)}</div>
    <div className="arv-sk-panel"><Skeleton className="arv-sk-title" />{[1, 2, 3, 4, 5].map(j => <Skeleton key={j} className="arv-sk-row" />)}</div>
    <div className="arv-sk-panel"><Skeleton className="arv-sk-title" />{[1, 2, 3].map(j => <Skeleton key={j} className="arv-sk-row" />)}</div>
  </div>
}

/** Mantém a solicitação anterior na tela enquanto a nova carrega (sem piscar o Skeleton). */
function useLatest<T>(value: T | undefined) {
  const [latest, setLatest] = useState<T | undefined>(value)
  if (value !== undefined && value !== latest) setLatest(value)
  return value !== undefined ? value : latest
}

/**
 * Acompanhamento da chegada por solicitação de compra do Soul MV: quantidade e valor solicitados contra o que entrou
 * (entradas importadas do Soul MV, NFs conferidas e Registro de Produtos, pelo código do produto) e o atraso contra a data máxima.
 */
export function SolicitationArrivals() {
  const [id, setId] = useState<number | null>(null)
  const [all, setAll] = useState(false)
  const read = useCallback((signal: AbortSignal) => readSolicitationTracking(id, all, signal), [id, all])
  const { data: current, loading, error, retry } = useServiceRead(read)
  const data = useLatest(current)
  const [filter, setFilter] = useState<Filter>('')
  if (!data && loading) return <Loading />
  if (!data) return <div className="arv-error"><p role="alert">Falha ao consultar as solicitações. {error}</p><Button onClick={retry}>Tentar novamente</Button></div>
  const s = data.selected
  function choose(next: number) {
    setFilter('')
    setId(next)
  }
  function show(next: Filter) {
    return (event: MouseEvent<HTMLAnchorElement>) => {
      event.preventDefault()
      setFilter(next)
      const target = document.getElementById('sol-itens-title')
      target?.scrollIntoView({ behavior: window.matchMedia('(prefers-reduced-motion: reduce)').matches ? 'auto' : 'smooth', block: 'start' })
      target?.focus({ preventScroll: true })
    }
  }
  const scope = <SegmentedChoice legend="Solicitações" hideLegend size="sm" value={all ? 'all' : 'open'} onChange={v => { setAll(v === 'all'); setId(null); setFilter('') }}
    options={[{ value: 'open', label: 'Em aberto' }, { value: 'all', label: 'Todas' }]} />
  if (!s) return <div className="pd-stack arv">{scope}
    <Empty icon={CircleDashed} title={all ? 'Nenhuma solicitação guardada' : 'Nenhuma solicitação em aberto'}>
      {all ? 'As solicitações chegam com a leitura das pastas de cotação, em Ordens de compra.' : 'Tudo que foi solicitado já chegou ou foi encerrado. Escolha Todas para ver as anteriores.'}</Empty></div>
  return <div className="pd-stack arv" aria-busy={loading}>
    <div className="arv-head">
      <div className="arv-picker"><span>Solicitação de compra</span>
        <StockSelect label="Solicitação de compra" value={String(s.id)} onChange={v => choose(Number(v))}
          options={data.solicitations.map(o => ({ value: String(o.id), label: `${o.number}${o.quotations.length ? ' · ' + quotationsLabel(o.quotations) : ''}${o.requester ? ' · ' + o.requester : ''}` }))} /></div>
      {scope}
      {s.fileUrl && <Button asChild variant="outline" size="sm"><a href={s.fileUrl} target="_blank" rel="noopener noreferrer"><ExternalLink aria-hidden="true" />Abrir no Drive</a></Button>}
    </div>
    <ul className="hd-freshness" aria-label="Sobre os números">
      <li><ShoppingCart size={15} aria-hidden="true" /><strong>{solicitationStatus[s.status] ?? s.status}</strong>{s.reason && ' · ' + s.reason}</li>
      <li><CalendarDays size={15} aria-hidden="true" />Emitida em <strong>{day(s.issuedOn)}</strong></li>
      <li><Receipt size={15} aria-hidden="true" />Recebido pelas entradas do Soul MV, NFs conferidas e Registro de Produtos até <strong>{day(data.today)}</strong></li>
    </ul>
    {loading && <p className="sr-only" role="status">Abrindo a solicitação escolhida…</p>}
    <Kpis s={s} show={show} />
    <Items key={s.id} s={s} today={data.today} filter={filter} setFilter={setFilter} />
    <Arrived s={s} />
    <Overview data={data} choose={choose} />
  </div>
}
