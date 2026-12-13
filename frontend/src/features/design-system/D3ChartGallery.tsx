import { useState } from 'react'
import { ChartColumnStacked, ChevronDown, ExternalLink, Grid2X2, PanelsTopLeft, Table2 } from 'lucide-react'
import { hierarchy, max, scaleBand, scaleLinear, scaleSequential, stack, sum, treemap, treemapBinary } from 'd3'
import { months, sectors } from './dashboard-data'
import { useChartWidth } from './useChartWidth'

type Month = (typeof months)[number]
type ChartProps = { rows: Month[]; width: number }
const seriesColor = (index: number) => 'var(--series-' + (index + 1) + ')'
const chartTypes = {
  treemap: { icon: PanelsTopLeft, name: 'Treemap', title: 'Participação no volume distribuído', source: 'https://d3js.org/d3-hierarchy/treemap' },
  stack: { icon: ChartColumnStacked, name: 'Barras empilhadas', title: 'Distribuição mensal por setor', source: 'https://d3js.org/d3-shape/stack' },
  heatmap: { icon: Grid2X2, name: 'Mapa de calor', title: 'Unidades pendentes por mês e setor', source: 'https://d3js.org/d3-scale/sequential' },
}
type ChartType = keyof typeof chartTypes
type VolumeNode = { name: string; units: number; index: number; children?: VolumeNode[] }

function VolumeTreemap({ rows, width }: ChartProps) {
  const children = sectors.map((name, index) => ({ name, index, units: sum(rows, month => month.filled[index]) }))
  const root = hierarchy<VolumeNode>({ name: 'Total', units: 0, index: -1, children })
    .sum(node => node.units).sort((a, b) => (b.value ?? 0) - (a.value ?? 0))
  // Calculate the mosaic in a stable aspect ratio so wide cards retain two-dimensional tiles.
  const layoutWidth = Math.min(width, 340)
  const layout = treemap<VolumeNode>().tile(treemapBinary).size([layoutWidth, 232])(root)
  const total = root.value ?? 0

  return layout.leaves().map((node, rank) => {
    const { name, units, index } = node.data
    const tileWidth = (node.x1 - node.x0) * width / layoutWidth - 4
    const tileHeight = node.y1 - node.y0 - 4
    const share = (total ? units / total : 0).toLocaleString('pt-BR', { style: 'percent', maximumFractionDigits: 1 })
    const leading = rank === 0
    const inset = tileWidth < 125 ? 8 : 14
    return <g key={name} className="d3-tile" data-leading={leading}
      transform={`translate(${node.x0 * width / layoutWidth + 2} ${node.y0 + 2})`}>
      <title>{name} · {units} unidades · {share} do volume</title>
      <rect width={tileWidth} height={tileHeight} rx={6}
        fill={leading ? 'var(--d3-deep)' : `color-mix(in srgb, ${seriesColor(index)} ${60 - rank * 9}%, var(--card))`} />
      <text x={inset} y={22} className="d3-sector">{name}</text>
      <text x={inset} y={tileHeight - 28} className="d3-count">{share}</text>
      <text x={inset} y={tileHeight - 10} className="d3-share">{units} un.</text>
    </g>
  })
}

function StackedDeliveries({ rows, width }: ChartProps) {
  const peak = max(rows, row => sum(row.filled)) ?? 0
  const bottom = 204
  const x = scaleBand<string>().domain(rows.map(m => m.label)).range([30, width - 5]).padding(.28)
  const y = scaleLinear().domain([0, max(rows, m => sum(m.filled)) ?? 1]).nice(4).range([bottom, 21])
  const barWidth = Math.min(76, x.bandwidth())
  const layers = stack<Month>().keys(sectors).value((m, sector) => m.filled[sectors.indexOf(sector)])(rows)
  return <>
    {y.ticks(4).map(tick => <g key={tick}><line className="dash-guide" x1={30} x2={width} y1={y(tick)} y2={y(tick)} />
      <text x="25" y={y(tick)+4} textAnchor="end">{tick}</text></g>)}
    {layers.map((layer, index) => <g key={layer.key} fill={seriesColor(index)}>{layer.map(([start, end], i) =>
      <rect key={rows[i].label} x={x(rows[i].label)! + (x.bandwidth() - barWidth) / 2} y={y(end)}
        width={barWidth} height={y(start)-y(end)} stroke="var(--card)" strokeWidth=".8">
        <title>{rows[i].label} · {layer.key} · {end-start} unidades</title>
      </rect>)}</g>)}
    {rows.map(row => {
      const center = x(row.label)! + x.bandwidth()/2
      const total = sum(row.filled)
      return <g key={row.label} textAnchor="middle">{total === peak && <rect x={center - 18} y={y(total) - 21} width="36" height="18" rx="4" fill="var(--d3-deep)" />}
        <text className="d3-bar-total" data-peak={total === peak} x={center} y={y(total) - 8}>{total}</text>
        <text x={center} y={bottom + 20}>{row.label}</text></g>
    })}
  </>
}

// Uma escala fixa permite comparar os dois períodos com a mesma intensidade.
const pendingMax = max(months, month => max(month.requested, (n, i) => n - month.filled[i])) ?? 1
const heat = scaleSequential(t => `oklch(from var(--lab-mark) ${0.97 - 0.57*t} calc(c * ${0.25 + 0.75*t}) h)`)
  .domain([0, pendingMax]).clamp(true)

function DemandHeatmap({ rows, width }: ChartProps) {
  const x = scaleBand<string>().domain(rows.map(m => m.label)).range([61, width]).paddingInner(.06)
  const y = scaleBand<string>().domain(sectors).range([28, 230]).paddingInner(.09)
  const peak = max(rows, m => max(m.requested, (n, i) => n - m.filled[i])) ?? 0
  return <>
    {rows.map(m => <text key={m.label} x={x(m.label)! + x.bandwidth()/2} y={17} textAnchor="middle">{m.label}</text>)}
    {sectors.map((sector, i) => <g key={sector}>
      <text x={0} y={y(sector)!+y.bandwidth()/2+4}>{sector}</text>
      {rows.map(m => {
        const pending = m.requested[i] - m.filled[i]
        return <g key={m.label}><rect x={x(m.label)} y={y(sector)} width={x.bandwidth()} height={y.bandwidth()} rx={4} fill={heat(pending)} />
          {pending === peak && peak > 0 && <rect className="d3-peak-cell" x={x(m.label)! + 3} y={y(sector)! + 3} width={x.bandwidth()-6} height={y.bandwidth()-6} rx={2} fill="none" />}
          <text x={x(m.label)!+x.bandwidth()/2} y={y(sector)!+y.bandwidth()/2+4} textAnchor="middle" className="d3-cell-value" style={{ fill: pending / pendingMax >= 0.7 ? 'white' : '#111827' }}>{pending}</text></g>
      })}
    </g>)}
  </>
}

export function D3ChartGallery({ rows }: { rows: Month[] }) {
  const [kind, setKind] = useState<ChartType>('treemap')
  const { ref, width } = useChartWidth()
  const current = chartTypes[kind]
  const Chart = { treemap: VolumeTreemap, stack: StackedDeliveries, heatmap: DemandHeatmap }[kind]
  return <section className="d3-gallery" aria-labelledby="d3-heading">
    <div className="d3-heading"><h4 id="d3-heading">Gráficos com D3.js</h4>
      <a href={current.source} target="_blank" rel="noreferrer">Documentação D3.js <ExternalLink size={13} aria-hidden="true" /></a></div>
    <div className="d3-switch" role="group" aria-label="Visualização D3.js">
      {Object.entries(chartTypes).map(([key, chart]) => <button type="button" key={key} aria-pressed={key===kind} onClick={() => setKind(key as ChartType)}><chart.icon size={16} aria-hidden="true" /><span>{chart.name}</span></button>)}
    </div>
    <figure className="dash-chart">
      <figcaption><h5>{current.title}</h5><span>{rows[0].label} – {rows.at(-1)?.label} · unidades</span></figcaption>
      <div ref={ref}><svg className="lab-chart-change" key={kind + rows.length} role="img" aria-label={`D3.js · ${current.name}. ${current.title}, em unidades.`} viewBox={`0 0 ${width} 232`}>
        <Chart rows={rows} width={width} /></svg></div>
      {kind === 'stack' && <ul className="dash-legend">{sectors.map((s,i) => <li key={s}><i style={{ background: seriesColor(i) }} />{s}</li>)}</ul>}
      {kind === 'heatmap' && <div className="d3-heat-key"><span>Unidades pendentes</span><span className="d3-heat-range"><span>0</span>
        <span className="d3-heat-scale" aria-hidden="true">{Array.from({ length: pendingMax + 1 }, (_, n) =>
          <i key={n} style={{ background: heat(n) }} />)}</span><span>{pendingMax}</span></span><span className="d3-peak-key">Maior saldo do período</span></div>}
      <details><summary><Table2 size={16} aria-hidden="true" />Consultar dados em tabela<ChevronDown size={15} aria-hidden="true" /></summary>
        <div className="d3-table"><table><caption className="sr-only">{current.title} em unidades</caption>
          <thead><tr><th scope="col">Mês</th>{sectors.map(s => <th scope="col" key={s}>{s}</th>)}</tr></thead>
          <tbody>{rows.map(m => <tr key={m.label}><th scope="row">{m.label}</th>{m.filled.map((v,i) => <td key={sectors[i]}>{kind==='heatmap' ? m.requested[i]-v : v}</td>)}</tr>)}</tbody>
          <tfoot><tr><th scope="row">Total</th>{sectors.map((s,i) => <td key={s}>{sum(rows, m => kind==='heatmap' ? m.requested[i]-m.filled[i] : m.filled[i])}</td>)}</tr></tfoot>
        </table></div>
      </details>
    </figure>
  </section>
}
