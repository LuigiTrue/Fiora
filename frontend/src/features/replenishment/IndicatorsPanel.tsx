import { PackageCheck, PackageMinus, Siren, Warehouse } from 'lucide-react'
import {
  destinations as allDestinations, siteLabel, type CoverageBands, type Destination, type ReplenishmentIndicators, type StockCoverage, type SupplyDay,
} from '@/api/replenishmentPlan'
import { Quantity } from '@/components/shared/Quantity'
import { StatCard } from '@/components/fiora/shared'
import { ColumnChart, type Column } from '@/components/shared/ColumnChart'
import { Card } from '@/components/ui/card'
import { Skeleton } from '@/components/ui/skeleton'
import { date, ItemName } from '@/features/stock/presentation'
import { count as formatCount } from '@/lib/format'
import { useScoped, useProductScope } from '@/lib/useProductScope'
import { Context, PanelSkeleton, RefreshButton } from './DailyPanel'
import { coverageText, kindTitle, plural, StatusTag } from './parts'

/** Faixas da barra, da pior para a melhor. Sem consumo fica fora da barra e aparece só no texto. */
const bands = [
  { key: 'empty', label: 'Sem saldo', one: 'sem saldo', many: 'sem saldo' },
  { key: 'critical', label: 'Crítico', one: 'crítico', many: 'críticos' },
  { key: 'attention', label: 'Abaixo da meta', one: 'abaixo da meta', many: 'abaixo da meta' },
  { key: 'regular', label: 'Na meta', one: 'na meta', many: 'na meta' },
] as const

/** Quantos produtos aparecem em Repor primeiro. O servidor manda todos, para o filtro geral valer antes do corte. */
const priorityCount = 8
const withGoal = (row: CoverageBands) => row.empty + row.critical + row.attention + row.regular
const shortDay = (iso: string) => `${iso.slice(8, 10)}/${iso.slice(5, 7)}`

function figures(row: CoverageBands) {
  const parts = bands.filter(b => row[b.key] > 0).map(b => `${formatCount(row[b.key])} ${row[b.key] === 1 ? b.one : b.many}`)
  if (row.noConsumption) parts.push(`${formatCount(row.noConsumption)} sem consumo`)
  return parts
}

/** Um tipo num estoque: barra fina com a parte de cada faixa e, embaixo, os números que ela resume. */
function LevelRow({ row }: { row: CoverageBands }) {
  const total = withGoal(row)
  const text = figures(row)
  const label = kindTitle(row.kind)
  return <li className="rp-level">
    <div className="rp-level-head"><span>{label}</span><small>{plural(total, 'produto', 'produtos')} com meta</small></div>
    <div className="rp-bar" role="img" aria-label={`${label}: ${text.join(', ') || 'nenhum produto'}`} data-empty={total === 0 || undefined}>
      {bands.map(b => row[b.key] > 0 && <span key={b.key} data-band={b.key} style={{ flexGrow: row[b.key] }} title={`${b.label}: ${row[b.key]}`} />)}
    </div>
    <p className="rp-level-figures">{text.length ? text.join(' · ') : 'Nenhum produto vinculado'}</p>
  </li>
}

function LevelCard({ stock }: { stock: StockCoverage }) {
  const hub = stock.site === '1059'
  const critical = plural(stock.criticalBelow, 'dia', 'dias')
  return <Card className="rp-level-card" role="region" aria-labelledby={`rp-levels-title rp-level-${stock.site}`}>
    <h3 id={`rp-level-${stock.site}`}>{siteLabel(stock.site)}</h3>
    <p className="rp-level-rule">{hub
      ? `Meta: entregar ${stock.regularFrom} dias ao 997 e ao 998. Crítico: cobre menos de ${critical}.`
      : `Meta: ${stock.regularFrom} dias de consumo. Crítico: menos de ${critical}.`}</p>
    <ul className="rp-level-list">{stock.kinds.map(k => <LevelRow key={k.kind ?? 'none'} row={k} />)}</ul>
  </Card>
}

/** Os últimos dias de um destino em dois gráficos de uma série: saldo para a meta no espelho e marcações do dia. */
function HistoryCard({ site, days, today }: { site: string; days: SupplyDay[]; today: string }) {
  const stocked: Column[] = days.map(d => ({
    key: d.day, label: shortDay(d.day), title: date(d.day),
    value: d.products == null ? null : d.products ? Math.round(100 * (d.stocked ?? 0) / d.products) : 0,
    note: d.products == null ? undefined : `${formatCount(d.stocked ?? 0)} de ${plural(d.products, 'produto', 'produtos')}`,
  }))
  const marked: Column[] = days.map(d => ({
    key: d.day, label: shortDay(d.day), title: date(d.day), value: d.fromHub + d.fromSuppliers,
    // Hoje ainda recebe marcações: coluna clara, como período em andamento.
    partial: d.day === today && d.fromHub + d.fromSuppliers > 0,
    note: `${formatCount(d.fromHub)} do 1059 · ${formatCount(d.fromSuppliers)} da CAF ou do Almoxarifado`,
  }))
  const anyMark = marked.some(c => (c.value ?? 0) > 0)
  return <Card className="rp-history-card" role="region" aria-labelledby={`rp-history-title rp-history-${site}`}>
    <h3 id={`rp-history-${site}`}>{siteLabel(site)}</h3>
    <h4>Produtos na meta (%), pelo espelho do dia</h4>
    <ColumnChart label={`Produtos do ${site} com saldo para a meta de hoje, por dia`} columns={stocked} format={v => `${v}%`} gap="Sem espelho"
      references={[{ key: 'all', label: 'Todos na meta', value: 100 }]} height={150} values="Ver cada dia" />
    <h4>Produtos marcados como separados ou solicitados</h4>
    {anyMark
      ? <ColumnChart label={`Produtos marcados para o ${site}, por dia`} columns={marked} format={v => plural(v, 'produto', 'produtos')}
          height={130} values="Ver cada dia" />
      : <p className="rp-history-empty">Nenhuma marcação para o {site} nos últimos {days.length} dias.</p>}
  </Card>
}

/** Indicadores da reposição: o que está fora da meta em cada estoque, como os últimos dias andaram e o que repor primeiro. */
export function IndicatorsPanel({ data, refreshing, refresh, open }: {
  data: ReplenishmentIndicators; refreshing: boolean; refresh: () => void; open: (site: Destination) => void
}) {
  const { active } = useProductScope()
  const priorities = useScoped(data.priorities).slice(0, priorityCount)
  const sum = (sites: string[], pick: (row: CoverageBands) => number) =>
    data.stocks.filter(s => sites.includes(s.site)).flatMap(s => s.kinds).reduce((n, row) => n + pick(row), 0)
  const critical = (row: CoverageBands) => row.empty + row.critical
  // Só vêm os estoques liberados.
  const has = (site: string) => data.stocks.some(s => s.site === site)
  const destinations = allDestinations.filter(has)
  const below = sum(destinations, critical)
  const attention = sum(destinations, row => row.attention)
  const hubCritical = sum(['1059'], critical)
  const hubBelow = hubCritical + sum(['1059'], row => row.attention)
  const today = data.history.filter(d => d.day === data.today)
  const fromHub = today.reduce((n, d) => n + d.fromHub, 0)
  const fromSuppliers = today.reduce((n, d) => n + d.fromSuppliers, 0)
  return <div className="rp-tab" aria-busy={refreshing}>
    <div className="rp-header">
      <Context mirrorAt={data.mirrorAt} extra="O que já foi separado conta como estoque" />
      <RefreshButton refreshing={refreshing} onClick={refresh} />
    </div>
    <div className="stats-grid rp-stats">
      <StatCard title="Críticos ou sem saldo" value={formatCount(below)} unit={below === 1 ? 'produto' : 'produtos'} icon={Siren}
        tone={below ? 'critical' : 'regular'} description={destinations.map(site => `${site}: ${sum([site], critical)}`).join(' · ')} />
      <StatCard title="Abaixo da meta" value={formatCount(attention)} unit={attention === 1 ? 'produto' : 'produtos'} icon={PackageMinus}
        tone={attention ? 'warning' : 'regular'} description={destinations.map(site => `${site}: ${sum([site], row => row.attention)}`).join(' · ')} />
      {has('1059') && <StatCard title="1059 abaixo da semana" value={formatCount(hubBelow)} unit={hubBelow === 1 ? 'produto' : 'produtos'} icon={Warehouse}
        tone={hubCritical ? 'critical' : hubBelow ? 'warning' : 'regular'}
        description={`De ${plural(sum(['1059'], withGoal), 'produto', 'produtos')} com consumo nos destinos`} />}
      <StatCard title="Marcados hoje" value={formatCount(fromHub + fromSuppliers)} unit={fromHub + fromSuppliers === 1 ? 'produto' : 'produtos'}
        icon={PackageCheck} tone="regular" description={`${fromHub} do 1059 · ${fromSuppliers} da CAF ou do Almoxarifado`} />
    </div>

    <section className="rp-section" aria-labelledby="rp-levels-title">
      <div className="rp-panel-head"><div>
        <h2 id="rp-levels-title">Nível por tipo</h2>
        <p>Produto sem consumo e sem mínimo fica fora da barra.</p>
      </div></div>
      <ul className="chart-legend rp-band-legend" aria-label="Faixas da barra">
        {bands.map(b => <li key={b.key}><i className="rp-band-key" data-band={b.key} aria-hidden="true" />{b.label}</li>)}
      </ul>
      <div className="rp-levels">{data.stocks.map(stock => <LevelCard key={stock.site} stock={stock} />)}</div>
    </section>

    <section className="rp-section" aria-labelledby="rp-history-title">
      <div className="rp-panel-head"><div>
        <h2 id="rp-history-title">Últimos {data.historyDays} dias</h2>
      </div></div>
      <div className="rp-history">{destinations.map(site => <HistoryCard key={site} site={site} days={data.history.filter(d => d.site === site)} today={data.today} />)}</div>
    </section>

    <section className="rp-section" aria-labelledby="rp-priorities-title">
      <div className="rp-panel-head"><div>
        <h2 id="rp-priorities-title">Repor primeiro</h2>
        <p>Menor cobertura primeiro. Os lotes ficam em Solicitar.</p>
      </div></div>
      {priorities.length === 0
        ? <p className="rp-empty">{active ? 'Nada desse tipo e espécie' : 'Sem novidade: nada'} abaixo da meta {destinations.map(site => 'no ' + site).join(' nem ')}.</p>
        : <Card className="rp-group">
            <table className="stk-table data-table rp-table rp-priorities">
              <caption className="sr-only">Produtos a repor primeiro</caption>
              <thead><tr>
                <th scope="col">Produto</th><th scope="col" className="rp-col-site">Estoque</th><th scope="col" className="numeric rp-col-qty">Cobertura</th>
                <th scope="col" className="numeric rp-col-qty">Repor</th><th scope="col" className="rp-col-state">Situação</th>
              </tr></thead>
              <tbody>{priorities.map(p => <tr key={`${p.site}-${p.itemId}`}>
                <th scope="row"><ItemName name={p.name} code={p.code} unit={p.unit} /></th>
                <td data-label="Estoque"><button type="button" className="rp-text-button" onClick={() => open(p.site as Destination)}
                  aria-label={`${siteLabel(p.site)}: ver ${p.name} em Solicitar`}>{siteLabel(p.site)}</button></td>
                <td data-label="Cobertura" className="numeric">{coverageText(p.coverage)}</td>
                <td data-label="Repor" className="numeric rp-qty"><Quantity value={p.need} unit={p.unit} /></td>
                <td data-label="Situação"><StatusTag status={p.status} />
                  {p.shortfall > 0 && <small className="rp-critical">Faltam <Quantity value={p.shortfall} unit={p.unit} /> nas origens</small>}</td>
              </tr>)}</tbody>
            </table>
          </Card>}
    </section>
  </div>
}

export function IndicatorsSkeleton() {
  return <PanelSkeleton label="Juntando o espelho de cada dia…" controls="rp-sk-line">
    <div className="rp-levels">{[0, 1, 2].map(i => <div className="rp-sk-card" key={i}><Skeleton /><Skeleton className="rp-sk-bar" />
      <Skeleton className="rp-sk-bar" /><Skeleton className="rp-sk-bar" /></div>)}</div>
    <div className="rp-history">{[0, 1].map(i => <div className="rp-sk-card" key={i}><Skeleton /><Skeleton className="rp-sk-chart" /></div>)}</div>
  </PanelSkeleton>
}
