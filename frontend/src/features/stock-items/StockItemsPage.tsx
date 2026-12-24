import { useCallback, useEffect, useId, useMemo, useRef, useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import { Boxes, CalendarDays, Activity, Clock3, Coins, PackageSearch, ShoppingCart, SlidersHorizontal, TriangleAlert, X } from 'lucide-react'
import { readStockItems, type StockItemRow, type StockItemsPage as Data } from '@/api/stockItems'
import { SectionPanel, StatCard } from '@/components/fiora/shared'
import { ProductScope } from '@/components/shared/ProductScope'
import { Quantity, Rate } from '@/components/shared/Quantity'
import { Button } from '@/components/ui/button'
import { Card } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import { between, Classes, day, Empty, ExportButtons, ScopedEmpty, SearchField, TableFooter } from '@/features/home-dashboard/parts'
import { StockStatus, statuses } from '@/features/product/status'
import { expiry, ItemName, Table } from '@/features/stock/presentation'
import { StockSelect } from '@/features/stock/StockSelect'
import { categoryNames } from '@/lib/categories'
import { count, countCompact, days, money, moneyCompact, plural, rate, stamp } from '@/lib/format'
import { abcClasses, activeFilters, apiQuery, balances, expiries, orders, readFilters, requests, situations, xyzClasses, type Situation } from '@/lib/stockFilters'
import { useLatest } from '@/lib/useLatest'
import { isScoped, keepScope, readScope } from '@/lib/productScope'
import { useProductScope } from '@/lib/useProductScope'
import { useServiceRead } from '@/lib/useServiceRead'
import { unitLabel } from '@/lib/units'
import { StockItemsSkeleton } from './StockItemsSkeleton'
import './stock-items.css'

type Change = (key: string, value: string) => void
const choices = (map: Record<string, string>, all: string) => [{ value: '', label: all }, ...Object.entries(map).map(([value, label]) => ({ value, label }))]
/** Filtros atrás de "Mais filtros": abrem sozinhos quando o endereço já traz algum ligado. */
const extra = ['local', 'saldo', 'abc', 'xyz', 'coberturaMin', 'coberturaMax', 'validade', 'fornecedor']

/** Campo de texto que espera a digitação parar antes de mudar o endereço, e acompanha a limpeza feita por fora. */
function useTyped(value: string, commit: (value: string) => void) {
  const [text, setText] = useState(value)
  const sent = useRef(value)
  const latest = useRef(commit)
  useEffect(() => { latest.current = commit })
  useEffect(() => {
    if (value === sent.current) return
    sent.current = value
    setText(value)
  }, [value])
  useEffect(() => {
    const next = text.trim()
    if (next === sent.current) return
    const timer = window.setTimeout(() => {
      sent.current = next
      latest.current(next)
    }, 300)
    return () => window.clearTimeout(timer)
  }, [text])
  return [text, setText] as const
}

function SituationFilter({ data, filters, toggle }: { data: Data; filters: URLSearchParams; toggle: (value: Situation) => void }) {
  const selected = filters.getAll('situacao')
  // Situação sem produto some da barra, menos quando está ligada: assim dá para desligar.
  const shown = data.summary.situations.filter(s => s.products > 0 || selected.includes(s.situation))
  return <div className="si-situations" role="group" aria-label="Situação do estoque">
    {shown.map(({ situation, products }) => {
      const active = selected.includes(situation)
      return <Button key={situation} size="sm" variant={active ? 'secondary' : 'outline'} aria-pressed={active} onClick={() => toggle(situation)}>
        {situations[situation]}<span className="si-count">{count(products)}</span></Button>
    })}
  </div>
}

function MoreFilters({ data: { options }, filters, change }: { data: Data; filters: URLSearchParams; change: Change }) {
  const suppliers = useId()
  const [supplier, setSupplier] = useTyped(filters.get('fornecedor') ?? '', v => change('fornecedor', v))
  const [from, setFrom] = useTyped(filters.get('coberturaMin') ?? '', v => change('coberturaMin', v))
  const [to, setTo] = useTyped(filters.get('coberturaMax') ?? '', v => change('coberturaMax', v))
  const digits = (text: string) => text.replace(/\D/g, '').slice(0, 5)
  return <div className="hd-tools si-more" id="mais-filtros">
    <StockSelect label="Local com saldo" value={filters.get('local') ?? ''} onChange={v => change('local', v)}
      options={[{ value: '', label: 'Saldo em qualquer local' }, ...options.places.map(place)]} />
    <StockSelect label="Saldo" value={filters.get('saldo') ?? ''} onChange={v => change('saldo', v)} options={choices(balances, 'Com e sem saldo')} />
    <StockSelect label="Curva ABC" value={filters.get('abc') ?? ''} onChange={v => change('abc', v)} options={choices(abcClasses, 'Todas as curvas')} />
    <StockSelect label="Criticidade XYZ" value={filters.get('xyz') ?? ''} onChange={v => change('xyz', v)} options={choices(xyzClasses, 'Todas as criticidades')} />
    <StockSelect label="Validade" value={filters.get('validade') ?? ''} onChange={v => change('validade', v)} options={choices(expiries, 'Qualquer validade')} />
    <span className="si-range" role="group" aria-label="Cobertura em dias">Cobertura de
      <Input inputMode="numeric" aria-label="Cobertura mínima em dias" placeholder="0" value={from} onChange={e => setFrom(digits(e.target.value))} />a
      <Input inputMode="numeric" aria-label="Cobertura máxima em dias" placeholder="sem limite" value={to} onChange={e => setTo(digits(e.target.value))} />dias</span>
    <span className="si-supplier"><Input type="search" aria-label="Último fornecedor" placeholder="Último fornecedor" list={suppliers} value={supplier}
      autoComplete="off" spellCheck={false} onChange={e => setSupplier(e.target.value)} />
      <datalist id={suppliers}>{options.suppliers.map(name => <option key={name} value={name} />)}</datalist></span>
  </div>
}

const place = ({ code, name }: { code: string; name: string }) => ({ value: code, label: name === code ? code : `${code} · ${name}` })

function Row({ row: r, data }: { row: StockItemRow; data: Data }) {
  const [main, ...others] = r.stocks
  return <tr>
    <th scope="row"><ItemName name={r.name} code={r.code} unit={r.unit} />
      {r.match && <small className="hd-note">Pela família: {r.match}</small>}
      {!r.active && <span className="stk-tag">Inativo</span>}</th>
    <td data-label="Situação"><span className="hd-cell"><StockStatus status={r.status} size="sm" />{r.idle && r.status !== 'SemConsumo' && <small>Parado</small>}</span></td>
    <td className="numeric" data-label="Saldo"><span className="hd-cell"><Quantity value={r.placeStock ?? r.stock} unit={r.unit} />
      {r.placeStock != null ? <small>de <Quantity value={r.stock} unit={r.unit} /> no total</small>
        : main && <small title={r.stocks.map(s => `${s.code} · ${s.name}`).join('; ')}>Estoque {main.code}{others.length > 0 && ` +${others.length}`}</small>}</span></td>
    <td className="numeric" data-label="Cobertura"><span className="hd-cell">{days(r.coverage, r.status === 'SaldoParcial' ? '—' : undefined)}{r.dailyAverage > 0 && <small><Rate value={r.dailyAverage} unit={r.unit} /> por dia</small>}</span></td>
    <td data-label="Ruptura prevista">{r.ruptureOn
      ? <span className="hd-cell">{day(r.ruptureOn)}<small>em {plural(Math.max(0, between(data.today, r.ruptureOn)), 'dia')}</small></span> : <span className="hd-muted">—</span>}</td>
    <td data-label="Validade">{r.nextExpiry || r.expired > 0
      ? <span className="hd-cell">{r.nextExpiry ? expiry(r.nextExpiry) : '—'}{r.expired > 0 && <small className="hd-late"><TriangleAlert size={13} aria-hidden="true" /><Quantity value={r.expired} unit={r.unit} /> vencido</small>}</span>
      : <span className="hd-muted">—</span>}</td>
    <td className="numeric" data-label="Valor">{r.stock > 0 ? money(r.value, 'Sem preço') : <span className="hd-muted">—</span>}</td>
    <td data-label="A receber em SC">{r.request
      ? <span className="hd-cell"><Quantity value={r.request.missing} unit={r.unit} />
        <small>{r.request.count > 1 ? plural(r.request.count, 'SC', 'SCs') : 'SC ' + r.request.number}</small>
        {r.request.late ? <small className="hd-late"><Clock3 size={13} aria-hidden="true" />Atrasada desde {day(r.request.expected)}</small>
          : r.request.expected && <small>Prevista para {day(r.request.expected)}</small>}</span>
      : <span className="hd-muted">Nenhuma</span>}</td>
    <td data-label="ABC · XYZ"><Classes abc={r.abc} xyz={r.xyz} /></td>
  </tr>
}

const reference = (data: Data, filters: string[]) =>
  `Espelho de estoque: ${stamp(data.freshness.mirrorAt, 'indisponível')} | ${filters.length ? 'Filtros: ' + filters.join(', ') : 'Sem filtros'}`

/** Itens em estoque: um produto por família. Todos os filtros se combinam e ficam no endereço da página. */
export default function StockItemsPage() {
  return <ProductScope server><StockItems /></ProductScope>
}

function StockItems() {
  const scope = useProductScope()
  const [params, setParams] = useSearchParams()
  const filters = useMemo(() => readFilters(params), [params])
  const query = apiQuery(filters)
  const read = useCallback((signal: AbortSignal) => readStockItems(query, signal), [query])
  const { data: current, loading, error, retry } = useServiceRead(read)
  const data = useLatest(current)
  const active = useMemo(() => activeFilters(filters), [filters])
  const [more, setMore] = useState(() => extra.some(key => filters.has(key)))
  /** Troca o histórico em vez de empilhar: o voltar do navegador sai da lista, não desfaz filtro por filtro. */
  const apply = (edit: (next: URLSearchParams) => void) => setParams(previous => {
    const next = readFilters(previous)
    next.delete('pagina')
    edit(next)
    return next
  }, { replace: true })
  const change: Change = (key, value) => apply(next => { if (value) next.set(key, value); else next.delete(key) })
  const toggle = (value: Situation) => apply(next => { if (next.has('situacao', value)) next.delete('situacao', value); else next.append('situacao', value) })
  const [search, setSearch] = useTyped(filters.get('busca') ?? '', v => change('busca', v))
  const shortcut = (values: Record<string, string>) => {
    const next = readFilters(filters)
    next.delete('pagina')
    for (const [key, value] of Object.entries(values)) next.set(key, value)
    return { href: '?' + next, onNavigate: (event: { preventDefault(): void }) => { event.preventDefault(); setParams(next, { replace: true }) } }
  }

  if (!data) return error
    ? <Card className="section-panel hd-error"><div className="section-heading"><div><h2>A lista não carregou</h2>
      <p role="alert">Confere a conexão e tenta de novo em alguns segundos.</p></div>
      <Button variant="outline" onClick={retry}>Tentar de novo</Button></div></Card>
    : <StockItemsSkeleton />
  const { summary: s, options, freshness: f } = data
  const hidden = active.filter(a => extra.includes(a.key)).length
  return <div className="hd-page" aria-busy={loading || undefined}>
    <ul className="hd-freshness" aria-label="Atualização dos dados">
      <li><CalendarDays size={15} aria-hidden="true" />Espelho de estoque <strong>{stamp(f.mirrorAt, 'indisponível')}</strong></li>
      <li><Activity size={15} aria-hidden="true" />Consumo diário {f.consumptionThrough ? <strong>até {day(f.consumptionThrough)}</strong> : <strong>sem registro</strong>}</li>
    </ul>
    <div className="stats-grid hd-kpis si-kpis" role="list" aria-label="Resumo da lista">
      <div role="listitem"><StatCard icon={Boxes} title="Produtos" value={countCompact(s.products)} exact={count(s.products)}
        description={s.products === s.catalog ? 'Todos os produtos, somados por família' : `de ${count(s.catalog)} no total`} /></div>
      <div role="listitem"><StatCard icon={Coins} title="Valor em estoque" value={moneyCompact(s.value, 'Sem preço')} exact={money(s.value)}
        description={s.unpriced ? `${plural(s.unpriced, 'produto')} com lote sem preço` : 'Lotes válidos pelo último preço'} /></div>
      <div role="listitem"><StatCard icon={ShoppingCart} title="Críticos sem SC" value={count(s.criticalUncovered)} tone={s.criticalUncovered ? 'critical' : 'regular'}
        description="Estoque crítico e nenhuma SC aberta" {...shortcut({ situacao: 'Critico', sc: 'sem' })} /></div>
      <div role="listitem"><StatCard icon={Clock3} title="SC atrasada" value={count(s.late)} tone={s.late ? 'warning' : 'regular'}
        description="Data de entrega vencida e saldo a receber" {...shortcut({ sc: 'atrasada' })} /></div>
    </div>
    <SectionPanel className="hd-block" title="Produtos" action={<StockSelect label="Ordenar lista" value={filters.get('ordem') ?? ''}
      onChange={v => change('ordem', v)} options={orders} />}>
      <SituationFilter data={data} filters={filters} toggle={toggle} />
      <div className="hd-tools">
        <SearchField label="Buscar código ou produto" value={search} onChange={setSearch} />
        <StockSelect label="Estoque vinculado" value={filters.get('estoque') ?? ''} onChange={v => change('estoque', v)}
          options={[{ value: '', label: 'Todos os estoques' }, ...options.stocks.map(place)]} />
        <StockSelect label="Grupo do produto" value={filters.get('grupo') ?? ''} onChange={v => change('grupo', v)}
          options={[{ value: '', label: 'Todos os grupos' }, ...options.groups.map(g => ({ value: String(g), label: categoryNames[g] ?? 'Grupo ' + g }))]} />
        <StockSelect label="Solicitação de Compras" value={filters.get('sc') ?? ''} onChange={v => change('sc', v)} options={choices(requests, 'Com e sem SC')} />
        <Button variant="outline" size="sm" aria-expanded={more} aria-controls={more ? 'mais-filtros' : undefined} onClick={() => setMore(!more)}>
          <SlidersHorizontal aria-hidden="true" />{more ? 'Menos filtros' : hidden ? `Mais filtros (${hidden})` : 'Mais filtros'}</Button>
      </div>
      {more && <MoreFilters data={data} filters={filters} change={change} />}
      {active.length > 0 && <div className="hd-tools si-active" role="group" aria-label="Filtros aplicados">
        {active.map(({ key, value, label }) => <button key={key + value} type="button" className="si-tag" aria-label={`Tirar o filtro ${label}`}
          onClick={() => apply(next => { if (key === 'situacao') next.delete(key, value); else next.delete(key) })}>
          {label}<X size={13} aria-hidden="true" /></button>)}
        <Button variant="outline" size="sm" onClick={() => setParams(keepScope(filters, {}), { replace: true })}>Limpar filtros</Button>
      </div>}
      {error && <p className="hd-notice" role="alert"><TriangleAlert size={16} aria-hidden="true" />
        <span>A lista não atualizou com esses filtros. Os produtos abaixo são da última leitura.</span>
        <Button variant="outline" size="sm" onClick={retry}>Tentar de novo</Button></p>}
      {data.rows.length > 0 ? <div className="si-results" data-stale={loading || undefined}>
        <Table title="Itens em estoque" numeric={[2, 3, 6]}
          columns={['Produto', 'Situação', 'Saldo', 'Cobertura', 'Ruptura prevista', 'Validade', 'Valor', 'A receber em SC', 'ABC · XYZ']}>
          {data.rows.map(row => <Row key={row.itemId} row={row} data={data} />)}
        </Table>
      </div> : scope.active && !active.length ? <ScopedEmpty />
        : <Empty icon={PackageSearch} title="Nenhum produto com esses filtros">Tira um dos filtros aplicados ou limpa todos.</Empty>}
      <TableFooter total={s.products} noun={['produto', 'produtos']}
        paged={{ page: data.page, pages: data.pages, setPage: page => apply(next => { if (page > 1) next.set('pagina', String(page)) }) }}>
        <ExportButtons disabled={!s.products} build={async () => {
          const all = await readStockItems(apiQuery(filters, { pagina: '1', tamanho: '10000' }))
          return {
            filename: 'itens-em-estoque-' + all.today, title: 'Itens em estoque', sheet: 'Itens', reference: reference(all, [isScoped(readScope(filters)) ? scope.label || 'Tipo e espécie filtrados' : '', ...active.map(a => a.label)].filter(Boolean)),
            columns: [
              { header: 'Código', width: 12 }, { header: 'Produto', width: 48 }, { header: 'Grupo', width: 30 }, { header: 'Unidade', width: 10 },
              { header: 'Situação', width: 18 }, { header: 'Saldo', width: 14 }, { header: 'Média/dia', width: 12, format: v => rate(v) },
              { header: 'Cobertura (dias)', width: 16, format: v => days(v) }, { header: 'Ruptura prevista', width: 16 }, { header: 'Validade', width: 14 },
              { header: 'Valor', width: 16, format: v => money(v) }, { header: 'Estoques', width: 16 }, { header: 'SC', width: 12 },
              { header: 'A receber', width: 14 }, { header: 'Entrega prevista', width: 16 }, { header: 'Último fornecedor', width: 34 },
              { header: 'ABC', width: 6 }, { header: 'XYZ', width: 6 },
            ],
            rows: all.rows.map(r => [r.code, r.name, categoryNames[r.group] ?? '', unitLabel(r.unit), statuses[r.status].label, r.placeStock ?? r.stock, r.dailyAverage,
              r.coverage, day(r.ruptureOn, ''), r.nextExpiry ? expiry(r.nextExpiry) : '', r.value, r.stocks.map(p => p.code).join(', '), r.request?.number ?? '',
              r.request?.missing ?? null, day(r.request?.expected, ''), r.supplier ?? '', r.abc ?? '', r.xyz == null ? '' : 'XYZ'[r.xyz]]),
          }
        }} />
      </TableFooter>
    </SectionPanel>
    {loading && <span className="sr-only" role="status">Atualizando a lista…</span>}
  </div>
}
