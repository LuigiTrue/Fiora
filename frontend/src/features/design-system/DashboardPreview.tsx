import { useState } from 'react'
import { Progress } from 'radix-ui'
import { DashboardChart, Sparkline, chartNames, type ChartKind } from './DashboardChart'
import { months, sectors, sum } from './dashboard-data'
import { D3ChartGallery } from './D3ChartGallery'
import { stockStatus } from './theme'

export function DashboardPreview({ inventory }: { inventory: ReadonlyArray<{ status: keyof typeof stockStatus }> }) {
  const [period, setPeriod] = useState(6)
  const [kind, setKind] = useState<ChartKind>('line')
  const selected = months.slice(-period)
  const requests = selected.map(m => sum(m.requested))
  const deliveries = selected.map(m => sum(m.filled))
  const requested = sum(requests), filled = sum(deliveries)
  const totals = sectors.map((label,i) => ({
    label, filled: sum(selected.map(m => m.filled[i])), requested: sum(selected.map(m => m.requested[i])),
  }))
  const rateChart = kind === 'radar' || kind === 'radial'
  const monthly = kind === 'line' || kind === 'area' || kind === 'column'
  const data = monthly ? selected.map((m,i) => ({ label: m.label, value: deliveries[i] }))
    : totals.map(row => ({ label: row.label, value: rateChart ? Math.round(row.filled / row.requested * 100) : row.filled }))
  const title = monthly ? 'Distribuição mensal' : rateChart ? 'Atendimento por setor' : 'Volume por setor'
  const rate = Math.round(filled / requested * 100)

  return <section className="dashboard-preview" aria-labelledby="dashboard-title">
    <div className="dash-toolbar"><h3 id="dashboard-title">Painel de abastecimento</h3>
      <label>Período<select aria-label="Período" value={period} onChange={e => setPeriod(Number(e.target.value))}><option value={6}>Jan – Jun</option><option value={3}>Abr – Jun</option></select></label>
    </div>
    <div className="dash-kpis">{[
      { label: 'Unidades solicitadas', values: requests },
      { label: 'Unidades distribuídas', values: deliveries },
      { label: 'Saldo a atender', values: requests.map((n,i) => n - deliveries[i]) },
    ].map(metric => <div key={metric.label}><span>{metric.label}</span><div className="dash-kpi-value"><strong className="lab-number-change" key={sum(metric.values)}>{sum(metric.values)}</strong>
      <Sparkline values={metric.values} label={metric.label} /></div></div>)}</div>
    <div className="dash-progress">
      <div className="progress-label"><strong>Demanda atendida</strong><span>{filled} de {requested} unidades · <b>{rate}%</b></span></div>
      <Progress.Root value={rate} aria-label="Demanda atendida" className="lab-progress"><Progress.Indicator style={{ transform: 'scaleX(' + rate / 100 + ')' }} /></Progress.Root>
    </div>
    <label className="dash-kind">Tipo de gráfico<select aria-label="Tipo de gráfico" value={kind} onChange={e => setKind(e.target.value as ChartKind)}>{Object.entries(chartNames).map(([value,label]) =>
      <option key={value} value={value}>{label}</option>)}</select></label>
    <DashboardChart period={period} kind={kind} data={data} title={title} unit={rateChart ? '%' : 'unidades'} />
    <D3ChartGallery rows={selected} />
    <section className="dash-inventory" aria-label="Situação atual dos lotes"><h4>Situação atual dos lotes</h4>
      <ul>{Object.entries(stockStatus).map(([key,status]) => <li key={key} style={{ backgroundColor: status.background }}>
        <i style={{ backgroundColor: status.color }} /><span>{status.label}</span><strong>{inventory.filter(row => row.status === key).length}</strong>
      </li>)}</ul>
    </section>
  </section>
}
