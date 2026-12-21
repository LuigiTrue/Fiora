import { useMemo, useState } from 'react'
import { Quantity } from '@/components/shared/Quantity'
import type { Indicators, DashboardRow } from '@/api/indicators'
import { Badge } from '@/components/ui/badge'
import { Input } from '@/components/ui/input'
import { Button } from '@/components/ui/button'
import { ItemName, period, Table } from '@/features/stock/presentation'
import { days } from '@/lib/format'
import { StockSelect } from '@/features/stock/StockSelect'
import { exportGrid } from './exportGrid'
import './indicators.css'

const filters = ['Todos os status', 'Crítico', 'Excesso', 'Regular', 'Sem base de consumo']
const sorts = ['Nome do item', 'Menor cobertura', 'Maior cobertura', 'Código', 'Maior saldo']
function compare(a: DashboardRow, b: DashboardRow, sort: string) {
  if (sort === 'Código') return a.code.localeCompare(b.code)
  if (sort === 'Maior saldo') return b.usable - a.usable
  if (sort.endsWith('cobertura')) {
    if (a.coverage == null) return b.coverage == null ? 0 : 1
    if (b.coverage == null) return -1
    return sort === 'Menor cobertura' ? a.coverage - b.coverage : b.coverage - a.coverage
  }
  return a.name.localeCompare(b.name, 'pt-BR')
}

export function IndicatorGrid({ data }: { data: Indicators }) {
  const [filter, setFilter] = useState(filters[0])
  const [site, setSite] = useState('')
  const [search, setSearch] = useState('')
  const [sort, setSort] = useState(sorts[0])
  const [page, setPage] = useState(1)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const rows = useMemo(() => {
    const term = search.trim().toLocaleLowerCase('pt-BR')
    return data.rows.filter(r => (!site || r.site === site) && (filter === filters[0] ||
      (filter === 'Sem base de consumo' ? r.coverage == null : r.status === filter)) &&
      (!term || r.code.includes(term) || r.name.toLocaleLowerCase('pt-BR').includes(term))).sort((a, b) => compare(a, b, sort))
  }, [data, filter, site, search, sort])
  const pages = Math.max(1, Math.ceil(rows.length / 25))
  const options = (values: string[]) => values.map(value => ({ value, label: value }))
  async function download(format: 'xlsx' | 'pdf') {
    setBusy(true); setError('')
    try { await exportGrid(format, rows, data.month, data.updated) }
    catch { setError('Aiiiim luiginho… a planilha não saiu. Tenta gerar de novo.') }
    finally { setBusy(false) }
  }
  return <section className="stk-panel"><div className="stk-panel-title"><h2>Estoque por item e local</h2>
    <span>ABC de {period(data.month)}</span></div>
    <div className="stk-tools"><Input className="ind-search" aria-label="Buscar código ou item" placeholder="Buscar código ou item" type="search"
      value={search} onChange={e => { setSearch(e.target.value); setPage(1) }} />
      <StockSelect label="Filtrar local" value={site} onChange={v => { setSite(v); setPage(1) }}
        options={[{ value: '', label: 'Todos os locais' }, ...options([...new Set(data.rows.map(r => r.site))].sort())]} />
      <StockSelect label="Filtrar status" value={filter} onChange={v => { setFilter(v); setPage(1) }} options={options(filters)} />
      <StockSelect label="Ordenar itens" value={sort} onChange={v => { setSort(v); setPage(1) }} options={options(sorts)} />
    </div>
    <Table title="Saldo e cobertura por item e local" columns={['Item / código', 'Local', 'ABC', 'Saldo utilizável', 'Cobertura', 'Status']}>
      {rows.slice((page - 1) * 25, page * 25).map(r => <tr key={JSON.stringify([r.code, r.site])}>
        <th scope="row"><ItemName name={r.name} code={r.code} /></th><td>{r.site}</td><td>{r.abc ?? 'Sem classe'}</td>
        <td><Quantity value={r.usable} unit={r.unit} /></td><td>{days(r.coverage, '—')}</td>
        <td><Badge variant={r.status==='Crítico'?'destructive':r.status==='Regular'?'default':r.status==='Excesso'?'outline':'secondary'} className="ind-status" data-status={r.status}>{r.status}</Badge></td></tr>)}</Table>
    {!rows.length && <p role="status">{data.rows.length ? 'Nenhum item com esses filtros. Tira algum e tenta de novo.' : 'Sem posição de estoque disponível.'}</p>}
    <div className="stk-tools"><span>{rows.length} registros · Página {page} de {pages}</span>
      <Button variant="outline" disabled={page <= 1} onClick={() => setPage(page - 1)}>Anterior</Button>
      <Button variant="outline" disabled={page >= pages} onClick={() => setPage(page + 1)}>Próxima</Button>
      <Button variant="outline" disabled={busy || !rows.length} onClick={() => download('xlsx')}>Exportar Excel</Button>
      <Button variant="outline" disabled={busy || !rows.length} onClick={() => download('pdf')}>Exportar PDF</Button>
    </div>{error && <p role="alert">{error}</p>}
  </section>
}
