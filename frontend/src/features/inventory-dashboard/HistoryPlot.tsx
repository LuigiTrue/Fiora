import { useId, useState } from 'react'
import { useChartWidth } from '../design-system/useChartWidth'
import { brl } from '../stock/presentation'
import './dashboard.css'

const decimal = new Intl.NumberFormat('pt-BR', { maximumFractionDigits: 2 })
type Point = { label: string; value: number | null; description?: string }

export function HistoryPlot({ points, label, percent = false }: { points: Point[]; label: string; percent?: boolean }) {
  const display = (value: number | null) => percent ? (value == null ? "Sem registro" : decimal.format(value) + "%") : brl(value)
  const { ref, width } = useChartWidth()
  const id = useId()
  const [month, setMonth] = useState<number | null>(null)
  const values = points.flatMap(p => p.value === null ? [] : [p.value])
  if (!values.length) return <p>Sem valores conhecidos no período.</p>
  const max = Math.max(...values), min = Math.min(...values)
  const step = 10 ** Math.floor(Math.log10(Math.max(1, (max - min) / 3)))
  const interval = Math.ceil((max - min) / 3 / step) * step || 1
  const low = Math.floor(min / interval) * interval
  const ticks = Array.from({ length: Math.max(2, Math.ceil((max - low) / interval) + 1) }, (_, i) => low + i * interval)
  const high = ticks.at(-1) ?? max
  const left = 47, right = width - 14, top = 16, bottom = 174
  const positions = points.map((p, i) => ({
    x: left + (right - left) * i / Math.max(1, points.length - 1), y: p.value === null ? null : bottom - (bottom - top) * (p.value - low) / (high - low || 1),
  }))
  const selected = Math.min(month ?? points.length - 1, points.length - 1)
  const segments: { x: number; y: number }[][] = []
  positions.forEach((p, index) => {
    if (p.y === null) return
    if (index === 0 || positions[index - 1].y === null) segments.push([])
    segments[segments.length - 1].push({ x: p.x, y: p.y })
  })
  const magnitude = Math.max(Math.abs(high), Math.abs(low))
  const unit = magnitude >= 1000000 ? 1000000 : magnitude >= 1000 ? 1000 : 1
  return <div className="inv-plot" ref={ref}>
    <div className="inv-plot-key"><span>{percent ? "%" : "R$"} {unit === 1000000 ? 'milhões' : unit === 1000 ? 'mil' : ''}</span>
      <span>{points[selected].description ?? points[selected].label} · <strong>{display(points[selected].value)}</strong></span></div>
    <svg viewBox={`0 0 ${width} 205`} role="img" aria-label={label + '. ' + points.map(p => (p.description ?? p.label) + ' ' + (p.value === null ? 'sem valor' : display(p.value))).join(', ')}
      onPointerMove={e => {
        const x = e.clientX - e.currentTarget.getBoundingClientRect().left
        setMonth(Math.max(0, Math.min(points.length - 1, Math.round((x - left) / (right - left) * (points.length - 1)))))
      }} onPointerLeave={() => setMonth(null)}>
      <defs><linearGradient id={id} x1="0" y1="0" x2="0" y2="1"><stop stopColor="var(--chart-1)" stopOpacity=".27" /><stop offset="1" stopColor="var(--chart-1)" stopOpacity=".02" /></linearGradient></defs>
      {ticks.map(t => {
        const y = bottom - (bottom - top) * (t - low) / (high - low || 1)
        return <g key={t}><line x1={left} x2={right} y1={y} y2={y} /><text x={left - 8} y={y + 4} textAnchor="end">{decimal.format(t / unit)}</text></g>
      })}
      {segments.map(segment => {
        const line = segment.map(p => p.x + ',' + p.y).join(' ')
        const area = segment[0].x + ',' + bottom + ' ' + line + ' ' + segment[segment.length - 1].x + ',' + bottom
        return <g key={segment[0].x}><polygon fill={'url(#' + id + ')'} points={area} />
          <polyline points={line} fill="none" stroke="var(--chart-1)" strokeWidth="3" strokeLinejoin="round" />
        </g>
      })}
      {positions.map((p, i) => <g key={points[i].label}>
        {p.y !== null && <circle cx={p.x} cy={p.y} r={selected === i ? 5 : 2.5} fill={selected === i ? 'var(--chart-1)' : 'var(--card)'} stroke="var(--chart-1)" strokeWidth="2" />}
        {(width >= 470 || i % 3 === 0 && i < points.length - 2 || i === points.length - 1) &&
          <text x={p.x} y={bottom + 20} textAnchor="middle">{points[i].label}</text>}
      </g>)}
    </svg>
    <details><summary>Valores mensais</summary><dl>{points.map(p => <div key={p.label}><dt>{p.description ?? p.label}</dt><dd>{p.value === null ? 'Sem valor' : display(p.value)}</dd></div>)}</dl></details>
  </div>
}

