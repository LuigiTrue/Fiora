import { useCallback, useDeferredValue, useId, useMemo, useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import { CalendarOff, CircleHelp, Clock3, PackageSearch, TriangleAlert, Truck } from 'lucide-react'
import { readDeliveries, type DeliveryOverview, type DeliveryRow } from '@/api/deliveries'
import { SectionPanel, StatCard } from '@/components/fiora/shared'
import { ProductScope } from '@/components/shared/ProductScope'
import { PeriodFilter } from '@/components/shared/PeriodFilter'
import { Button } from '@/components/ui/button'
import { Card } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import { day, Empty, ExportButtons, ScopedEmpty, SearchField, TableFooter, usePaged } from '@/features/home-dashboard/parts'
import { brasiliaDay } from '@/features/imports/model'
import { Table } from '@/features/stock/presentation'
import { StockSelect } from '@/features/stock/StockSelect'
import { deliveryStatus, filterKeys, mainDestinations, matchesDelivery, readDeliveryFilters, terms, withoutTerm } from '@/lib/deliveryFilters'
import { count, plural } from '@/lib/format'
import { periodOf, writePeriod } from '@/lib/period'
import { unitLabel } from '@/lib/units'
import { useLatest } from '@/lib/useLatest'
import { useProductScope, useScoped } from '@/lib/useProductScope'
import { useServiceRead } from '@/lib/useServiceRead'
import { DeliveriesSkeleton } from './DeliveriesSkeleton'
import { DeliveryLine } from './DeliveryLine'
import '@/features/product/status.css'
import '@/features/stock-items/stock-items.css'
import './deliveries.css'

const options = (map: Record<string, string>, all: string) => [{ value: '', label: all }, ...Object.entries(map).map(([value, label]) => ({ value, label }))]
/** Troca as linhas pelas mais novas sem mudar a ordem: quem está preenchendo não perde o lugar. */
const merge = (rows: DeliveryRow[], fresh: DeliveryRow[]) => {
  const byLine = new Map(fresh.map(r => [r.lineId, r]))
  return rows.map(r => { const next = byLine.get(r.lineId); return next && next.version >= r.version ? next : r })
}

/** Entregas das SCs, um item por linha, preenchidas como planilha: prazo, situação, fornecedor e observação. */
export default function DeliveriesPage() {
  return <ProductScope><Deliveries /></ProductScope>
}

function Deliveries() {
  const scope = useProductScope()
  const [params, setParams] = useSearchParams()
  const today = brasiliaDay()
  const { from, to } = periodOf(params, today)
  const read = useCallback((signal: AbortSignal) => readDeliveries({ from, to }, signal), [from, to])
  const { data: current, loading, error, retry } = useServiceRead(read)
  const data = useLatest(current)
  const [edited, setEdited] = useState<{ base: DeliveryOverview; rows: DeliveryRow[] }>()
  const all = useMemo(() => edited && edited.base === data ? edited.rows : data?.rows ?? [], [edited, data])
  const rows = useScoped(all)
  const key = filterKeys.map(k => params.get(k) ?? '').join('|')
  const applied = useDeferredValue(key)
  const filters = useMemo(() => readDeliveryFilters(new URLSearchParams(filterKeys.map((k, i) => [k, applied.split('|')[i]]))), [applied])
  // Linha alterada fica na lista mesmo que deixe de bater com o filtro, até o filtro mudar: dá para terminar de preencher.
  const [kept, setKept] = useState<{ key: string; lines: number[] }>({ key, lines: [] })
  const shown = useMemo(() => rows.filter(r => matchesDelivery(r, filters) || (kept.key === key && kept.lines.includes(r.lineId))), [rows, filters, kept, key])
  const paged = usePaged(shown)
  const suppliers = useId()
  const names = useMemo(() => [...new Set(rows.map(r => r.supplier).filter(Boolean))].sort() as string[], [rows])
  const destinations = useMemo(() => [...new Set([...mainDestinations, ...rows.map(r => r.destination)])], [rows])

  /** Só mexe nos filtros desta tela; o caminho de volta (`?voltar=`) continua no endereço. */
  function apply(edit: (next: URLSearchParams) => void) {
    paged.reset()
    setParams(previous => { const next = new URLSearchParams(previous); edit(next); return next }, { replace: true })
  }
  const change = (name: typeof filterKeys[number], value: string) => apply(next => { if (value) next.set(name, value); else next.delete(name) })
  const shortcut = (name: 'prazo' | 'situacao', value: string) => {
    const next = new URLSearchParams(params)
    for (const other of ['prazo', 'situacao']) next.delete(other)
    next.set(name, value)
    return { href: '?' + next, onNavigate: (event: { preventDefault(): void }) => { event.preventDefault(); paged.reset(); setParams(next, { replace: true }) } }
  }
  const refresh = async (base: DeliveryOverview) => {
    const fresh = await readDeliveries({ from, to }).catch(() => null)
    if (fresh) setEdited(e => ({ base, rows: merge(e?.base === base ? e.rows : base.rows, fresh.rows) }))
  }
  function saved(row: DeliveryRow) {
    if (!data) return
    setKept(k => ({ key, lines: k.key === key ? [...k.lines, row.lineId] : [row.lineId] }))
    setEdited(e => ({ base: data, rows: merge(e?.base === data ? e.rows : data.rows, [row]) }))
    // A entrada que sobrava pode ter ido para outra SC do mesmo produto: relê as demais linhas sem piscar a tela.
    void refresh(data)
  }

  if (!data) return error
    ? <Card className="section-panel hd-error"><div className="section-heading"><div><h2>As entregas não carregaram</h2>
      <p role="alert">{error}</p></div><Button variant="outline" onClick={retry}>Tentar de novo</Button></div></Card>
    : <DeliveriesSkeleton />
  const open = rows.filter(r => r.missing > 0), missing = open.filter(withoutTerm).length, late = open.filter(r => r.daysLate > 0).length
  const confirm = rows.filter(r => r.status === 'AConfirmar').length
  const filtered = filterKeys.some(k => params.has(k))
  return <div className="hd-page" aria-busy={loading || undefined}>
    <div className="stats-grid hd-kpis si-kpis" role="list" aria-label="Resumo das entregas">
      <div role="listitem"><StatCard icon={Truck} title="A receber" value={count(open.length)} unit={open.length === 1 ? 'item' : 'itens'}
        description={`Em ${plural(new Set(open.map(r => r.solicitationId)).size, 'SC', 'SCs')} do período`} /></div>
      <div role="listitem"><StatCard icon={CalendarOff} title="Sem prazo" value={count(missing)} unit={missing === 1 ? 'item' : 'itens'} tone={missing ? 'warning' : 'regular'}
        description="Informe a data prevista" {...shortcut('prazo', 'sem')} /></div>
      <div role="listitem"><StatCard icon={Clock3} title="Atrasados" value={count(late)} unit={late === 1 ? 'item' : 'itens'} tone={late ? 'critical' : 'regular'}
        description="Data vencida e saldo a receber" {...shortcut('prazo', 'atrasada')} /></div>
      <div role="listitem"><StatCard icon={CircleHelp} title="A confirmar" value={count(confirm)} unit={confirm === 1 ? 'item' : 'itens'} tone={confirm ? 'warning' : 'regular'}
        description="Chegou, falta cotação ou fornecedor" {...shortcut('situacao', 'AConfirmar')} /></div>
    </div>
    <SectionPanel className="hd-block" title="Itens das SCs"
      action={<PeriodFilter legend="Emissão" value={{ from, to }} max={today} onChange={period => apply(next => writePeriod(next, period, today))} />}>
      <div className="hd-tools">
        <SearchField label="Buscar código ou produto" value={params.get('produto') ?? ''} onChange={v => change('produto', v)} />
        <Input type="search" className="dl-number" inputMode="numeric" aria-label="Número da SC" placeholder="Número da SC" value={params.get('sc') ?? ''}
          onChange={e => change('sc', e.target.value.replace(/\D/g, '').slice(0, 10))} />
        <StockSelect label="Estoque destino" value={filters.destination} onChange={v => change('destino', v)}
          options={[{ value: '', label: 'Todos os destinos' }, ...destinations.map(name => ({ value: name, label: name }))]} />
        <StockSelect label="Situação" value={filters.status} onChange={v => change('situacao', v)} options={options(deliveryStatus, 'Todas as situações')} />
        <StockSelect label="Prazo" value={filters.term} onChange={v => change('prazo', v)} options={options(terms, 'Qualquer prazo')} />
        {filtered && <Button variant="outline" size="sm" onClick={() => apply(next => filterKeys.forEach(k => next.delete(k)))}>Limpar filtros</Button>}
      </div>
      {error && <p className="hd-notice" role="alert"><TriangleAlert size={16} aria-hidden="true" /><span>O período não carregou. {error} Os itens abaixo são da última leitura.</span>
        <Button variant="outline" size="sm" onClick={retry}>Tentar de novo</Button></p>}
      <datalist id={suppliers}>{names.map(name => <option key={name} value={name} />)}</datalist>
      {shown.length > 0 ? <div className="dl-table si-results" data-stale={loading || undefined}>
        <Table title="Entregas por item da SC" columns={['Produto', 'SC', 'Recebido', 'Data prevista', 'Situação', 'Fornecedor e observação', <span className="sr-only">Notas e alterações</span>]}>
          {paged.rows.map(row => <DeliveryLine key={row.lineId} row={row} editable={data.editable} suppliers={suppliers} saved={saved} conflict={() => refresh(data)} />)}
        </Table>
      </div> : scope.active && all.length > 0 && !rows.length ? <ScopedEmpty /> : <Empty icon={PackageSearch} title={rows.length ? 'Nenhum item com esses filtros' : 'Nenhuma SC emitida no período'}>
        {rows.length ? 'Tira um dos filtros ou limpa todos.' : 'Muda as datas de emissão ou confere a leitura das SCs em Pedidos de compras.'}</Empty>}
      <TableFooter total={shown.length} noun={['item', 'itens']} paged={paged}>
        <ExportButtons disabled={!shown.length} build={() => ({
          filename: 'entregas-' + data.today, title: 'Acompanhamento de Entregas', sheet: 'Entregas',
          reference: [`SCs emitidas de ${day(data.from)} a ${day(data.to)}`, scope.label, filters.destination, filters.status && deliveryStatus[filters.status],
            filters.term && terms[filters.term], filters.number && 'SC ' + filters.number, filters.product && `“${filters.product}”`].filter(Boolean).join(' | '),
          columns: [
            { header: 'SC', width: 12 }, { header: 'Emissão', width: 12 }, { header: 'Destino', width: 18 }, { header: 'Código', width: 12 }, { header: 'Produto', width: 48 },
            { header: 'Unidade', width: 10 }, { header: 'Solicitado', width: 12 }, { header: 'Recebido', width: 12 }, { header: 'Falta', width: 12 },
            { header: 'Data prevista', width: 14 }, { header: 'Origem do prazo', width: 16 }, { header: 'Dias de atraso', width: 14 }, { header: 'Situação', width: 16 },
            { header: 'Fornecedor', width: 34 }, { header: 'Observação', width: 40 }, { header: 'Alterado por', width: 20 },
          ],
          rows: shown.map(r => [r.number, day(r.issuedOn), r.destination, r.code, r.description, unitLabel(r.unit), r.requested, r.received, r.missing,
            day(r.expected, ''), r.expectedFrom ?? '', r.daysLate || null, deliveryStatus[r.status], r.supplier ?? '', r.note ?? '', r.changedBy ?? '']),
        })} />
      </TableFooter>
    </SectionPanel>
    {loading && <span className="sr-only" role="status">Atualizando as entregas…</span>}
  </div>
}
