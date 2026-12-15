import { useCallback, useState, type ReactNode } from 'react'
import { Link } from 'react-router-dom'
import { ArrowUpRight, Banknote, CalendarDays, CircleAlert, CircleHelp, Database, TrendingDown, TrendingUp } from 'lucide-react'
import { getConsumption } from '@/api/consumption'
import { readIndicators, type Indicators } from '@/api/indicators'
import { useSession } from '@/auth/SessionProvider'
import { PageHeader } from '@/components/fiora/shared'
import { moduleIcons } from '@/components/layout/module-icons'
import { Button } from '@/components/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle, DialogTrigger } from '@/components/ui/dialog'
import { Input } from '@/components/ui/input'
import { Skeleton } from '@/components/ui/skeleton'
import { Sparkline } from '@/features/design-system/DashboardChart'
import { HistoryPlot } from '@/features/inventory-dashboard/HistoryPlot'
import { IndicatorGrid } from '@/features/inventory-dashboard/IndicatorGrid'
import { brl, ItemName, period, qty } from '@/features/stock/presentation'
import { useServiceRead } from '@/lib/useServiceRead'
import { modules } from '@/modules'
import '@/features/inventory-dashboard/dashboard.css'

type Consumption = Awaited<ReturnType<typeof getConsumption>>
type Read<T> = { data?: T; loading: boolean; error?: string; retry: () => void }
const decimal = new Intl.NumberFormat('pt-BR', { maximumFractionDigits: 1 })
const shortMonth = new Intl.DateTimeFormat('pt-BR', { month: 'short', timeZone: 'UTC' })

function Tile<T>({ name, read, children }: { name: string; read: Read<T>; children: (data: T) => ReactNode }) {
  return <section className={'inv-card inv-' + name} aria-busy={read.loading}>
    {read.loading ? <div className="inv-placeholder" aria-hidden="true"><Skeleton className="inv-placeholder-title" /><Skeleton /><Skeleton className="inv-placeholder-body" /></div> :
      read.error || !read.data ? <div className="inv-placeholder"><p role="alert">Aiiiim luiginho… esse quadro não carregou. {read.error}</p>
        <Button variant="outline" size="sm" onClick={read.retry}>Tentar novamente</Button></div> : children(read.data)}
  </section>
}

function months(data: Consumption) {
  const end = new Date(data.month + 'T00:00:00Z')
  return Array.from({ length: 12 }, (_, i) => {
    const day = new Date(Date.UTC(end.getUTCFullYear(), end.getUTCMonth() - 11 + i, 1))
    const entry = data.history.find(record => record.month === day.toISOString().slice(0, 10))
    return { label: shortMonth.format(day), description: period(day.toISOString()), value: entry?.knownValue ?? null }
  })
}

function Spending({ data }: { data: Consumption }) {
  const points = months(data)
  const current = points.at(-1)?.value ?? null, previous = points.at(-2)?.value ?? null
  const change = current != null && previous ? 100 * (current / previous - 1) : null
  const values = points.flatMap(p => p.value == null ? [] : [p.value])
  const Trend = (change ?? 0) < 0 ? TrendingDown : TrendingUp
  return <>
    <div className="inv-metric-label"><Banknote className="fv-metric-icon" size={18} aria-hidden="true" /><h2>Consumo valorizado · {period(data.month)}</h2></div>
    <strong className="inv-value">{current == null ? 'Sem registro' : brl(current)}</strong>
    <div className="inv-trend">{change == null ? <small>Sem comparação com o mês anterior</small> :
      <span><Trend size={16} aria-hidden="true" /> {change > 0 ? '+' : ''}{decimal.format(change)}% <small>vs. {points.at(-2)?.label}</small></span>}
      {values.length > 1 && <Sparkline values={values} label="Consumo valorizado em reais" />}</div>
  </>
}

function Accuracy({ data }: { data: Indicators }) {
  const points = data.accuracy.filter(p => p.percent != null).slice(-6).reverse()
  const lowest = Math.min(...points.map(p => p.percent!))
  return <><h2>Acuracidade mensal</h2><p className="inv-caption">Conferências em que a contagem física coincidiu com o saldo registrado.</p>
    {points.length ? <ol>{points.map(p => <li key={p.month}><span>{period(p.month)}</span><strong>
      {p.percent === lowest && points.length > 1 && <CircleAlert size={14} aria-label="Menor acuracidade" />}{decimal.format(p.percent!)}%</strong></li>)}</ol> :
      <p className="inv-empty" role="status">Nenhuma contagem registrada. Ou ninguém contou, ou contou e não lançou.</p>}
    <p className="inv-caption">A acuracidade por estoque ainda está indisponível.</p></>
}

function Critical({ data }: { data: Indicators }) {
  const rows = data.rows.filter(r => r.status === 'Crítico').sort((a, b) => (a.coverage ?? 0) - (b.coverage ?? 0))
  return <><h2>Itens com estoque crítico</h2>
    <p className="inv-caption">{rows.length} {rows.length === 1 ? 'item-local' : 'itens-locais'} com cobertura abaixo de {data.criticalDays} dias</p>
    {rows.length ? <div className="inv-table-wrap" role="region" aria-label="Itens críticos por estoque" tabIndex={0}>
      <table><caption className="sr-only">Saldo utilizável e cobertura dos itens críticos</caption>
        <thead><tr><th scope="col">Item</th><th scope="col">Estoque</th><th scope="col">Saldo utilizável</th><th scope="col">Cobertura</th><th scope="col">Curva ABC</th></tr></thead>
        <tbody>{rows.slice(0, 10).map(r => <tr key={r.code + r.site}>
          <th scope="row"><ItemName name={r.name} code={r.code} /></th><td>{r.site}</td>
          <td data-label="Saldo utilizável">{qty(r.usable, r.unit)}</td>
          <td data-label="Cobertura"><span className="inv-shortage">{r.coverage == null ? '—' : qty(r.coverage, 'dias')}</span></td>
          <td data-label="Curva ABC">{r.abc ?? 'Sem classe'}</td></tr>)}</tbody></table>
    </div> : <p className="inv-empty" role="status">Nenhum item abaixo da cobertura crítica.</p>}
    {rows.length > 10 && <p className="inv-caption">Os demais itens estão na tabela de estoque por item e local.</p>}</>
}

function Directory({ open }: { open?: boolean }) {
  const { user } = useSession()
  return <details className="fv-directory" open={open || undefined}><summary>Acesso aos módulos</summary><div>
    {modules.filter(m => !m.restricted || user?.canReadModules).map(m => {
      const Icon = moduleIcons[m.path]
      return <Link key={m.path} to={m.path}><Icon aria-hidden="true" />{m.name}<ArrowUpRight aria-hidden="true" /></Link>
    })}</div></details>
}

function Header({ children }: { children?: ReactNode }) {
  return <PageHeader eyebrow="ALMOXARIFADO" title="Visão geral" description="O que gastou, o que bateu na contagem e o que está acabando antes da enfermagem ligar.">
    {children}
    <Dialog><DialogTrigger asChild><Button variant="outline" size="sm"><CircleHelp />Sobre os dados</Button></DialogTrigger>
      <DialogContent><DialogHeader><DialogTitle>De onde vêm esses números</DialogTitle><DialogDescription>Pra ninguém discutir com o painel</DialogDescription></DialogHeader>
        <div className="connection-details"><Database size={30} />
          <p>A competência selecionada se aplica à acuracidade e à tabela de estoque. A cobertura usa o espelho atual do estoque e o consumo valorizado considera os preços conhecidos.</p>
          <p>Confira a data de atualização abaixo dos indicadores. Valores indisponíveis não representam zero.</p>
        </div></DialogContent></Dialog>
  </PageHeader>
}

function Dashboard() {
  const [month, setMonth] = useState('')
  const readStock = useCallback((signal: AbortSignal) => readIndicators(month, signal), [month])
  const readSpending = useCallback((signal: AbortSignal) => getConsumption('', 0, 1, signal), [])
  const stock = useServiceRead(readStock)
  const spending = useServiceRead(readSpending)
  const stamp = stock.data?.updated ? new Date(stock.data.updated).toLocaleString('pt-BR', { timeZone: 'America/Sao_Paulo', dateStyle: 'short', timeStyle: 'short' }) : null
  return <>
    <Header><label className="ind-month">Competência<Input type="month" min="1900-01" max={stock.data?.today.slice(0, 7)}
      value={month || stock.data?.month.slice(0, 7) || ''} onChange={e => { if (e.target.validity.valid) setMonth(e.target.value) }} /></label></Header>
    <div className="inv-home">
      <span className="sr-only" role="status">{stock.loading || spending.loading ? 'Juntando as planilhas soltas…' : 'Visão geral carregada.'}</span>
      <div className="inv-grid">
        <Tile name="balance" read={spending}>{data => <Spending data={data} />}</Tile>
        <Tile name="history" read={spending}>{data => <><h2>Histórico de consumo valorizado</h2>
          <p className="inv-caption">Valores conhecidos nas competências registradas nos últimos 12 meses.</p>
          {data.history.length ? <HistoryPlot label="Consumo valorizado mensal" points={months(data)} /> :
            <p className="inv-empty" role="status">Nenhuma competência registrada neste período.</p>}</>}</Tile>
        <Tile name="accuracy" read={stock}>{data => <Accuracy data={data} />}</Tile>
        <Tile name="critical" read={stock}>{data => <Critical data={data} />}</Tile>
      </div>
      <footer className="inv-date"><span>Espelho de estoque</span><time dateTime={stock.data?.updated ?? undefined}>
        <CalendarDays size={15} aria-hidden="true" />{stamp ? stamp + ' (Brasília)' : stock.loading ? 'Conferindo o espelho…' : 'Indisponível'}</time></footer>
      {stock.data && <div className="stk-page"><IndicatorGrid data={stock.data} /></div>}
      <Directory />
    </div>
  </>
}

export function HomePage() {
  const { user } = useSession()
  if (!user?.canReadModules) return <><Header /><div className="inv-home"><Directory open /></div></>
  return <Dashboard />
}
