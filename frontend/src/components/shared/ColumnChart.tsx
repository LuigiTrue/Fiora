import { useState, type KeyboardEvent, type ReactNode } from 'react'
import { useChartWidth } from '@/features/design-system/useChartWidth'
import { decimal } from '@/lib/format'
import './chart.css'

export type Column = {
  key: string
  /** Rótulo curto do eixo (jan, 12/11). */
  label: string
  /** Rótulo completo, no tooltip e na tabela (janeiro de 2026, 12/11/2026). */
  title: string
  /** null é "sem registro": faixa clara, diferente de zero. */
  value: number | null
  /** Período ainda aberto (mês em andamento): coluna clara com contorno tracejado. */
  partial?: boolean
  /** Detalhe do valor no tooltip e na tabela ("164 de 200 produtos"). */
  note?: string
}
/** Linha horizontal de referência (média, nível), com rótulo direto na ponta. */
export type ColumnReference = { key: string; label: string; value: number }
/** Reta de tendência entre dois índices de coluna. */
export type ColumnTrend = { from: number; fromValue: number; to: number; toValue: number; label: string }

/** Marcas do eixo em passos redondos (1, 2, 2,5 ou 5 × 10ⁿ), do zero até cobrir o maior valor. */
export function niceTicks(max: number, count = 4) {
  if (!(max > 0)) return [0, 1]
  const raw = max / (count - 1)
  const magnitude = 10 ** Math.floor(Math.log10(raw))
  const step = [1, 2, 2.5, 5, 10].map(f => f * magnitude).find(s => s >= raw) ?? 10 * magnitude
  const top = Math.ceil(max / step - 1e-9) * step
  return Array.from({ length: Math.round(top / step) + 1 }, (_, i) => Number((i * step).toPrecision(12)))
}

/** Cursor do gráfico pelo teclado: setas andam uma posição, Page Up/Down andam `page`, Home e End vão às pontas. */
export function useChartCursor(length: number, page = 7) {
  const [active, setActive] = useState<number | null>(null)
  function onKeyDown(event: KeyboardEvent) {
    const current = active ?? length - 1
    const next = ({ ArrowLeft: current - 1, ArrowRight: current + 1, PageUp: current - page, PageDown: current + page, Home: 0, End: length - 1 } as Record<string, number>)[event.key]
    if (next === undefined) {
      if (event.key === 'Escape') setActive(null)
      return
    }
    event.preventDefault()
    setActive(Math.max(0, Math.min(length - 1, next)))
  }
  return { active, setActive, onKeyDown, onBlur: () => setActive(null) }
}

/** Topo arredondado em 2px (cantos da identidade), base reta no eixo. */
function column(x: number, y: number, width: number, base: number) {
  const r = Math.min(2, width / 2, base - y)
  if (r <= 0) return `M${x},${base}H${x + width}V${y}H${x}Z`
  return `M${x},${base}V${y + r}Q${x},${y} ${x + r},${y}H${x + width - r}Q${x + width},${y} ${x + width},${y + r}V${base}Z`
}

/**
 * Colunas de uma série (dataviz): cor primária, eixo único a partir do zero, médias e tendência como linhas rotuladas na ponta.
 * Tooltip ao passar o ponteiro ou pelas setas do teclado; os valores completos ficam na tabela recolhível abaixo do gráfico.
 */
export function ColumnChart({ label, columns, format, references = [], trend, every = 1, height = 200, legend, values = 'Ver valores', gap = 'Sem registro' }: {
  label: string
  columns: Column[]
  /** Valor no tooltip e na tabela (quantidade com unidade, dinheiro). */
  format: (value: number) => string
  references?: ColumnReference[]
  trend?: ColumnTrend | null
  /** Rótulo do eixo a cada `every` colunas (a última sempre aparece). */
  every?: number
  height?: number
  /** Itens extras da legenda, depois das marcas que o gráfico já explica. */
  legend?: ReactNode
  /** Texto do resumo que abre a tabela de valores. */
  values?: string
  /** Nome da coluna sem valor, na legenda, no tooltip e na tabela ("Sem espelho"). */
  gap?: string
}) {
  const { ref, width } = useChartWidth()
  const cursor = useChartCursor(columns.length)
  const known = columns.flatMap(c => c.value == null ? [] : [c.value])
  const ticks = niceTicks(Math.max(0, ...known, ...references.map(r => r.value), ...(trend ? [trend.fromValue, trend.toValue] : [])))
  const high = ticks[ticks.length - 1]
  const left = 46, right = width - 6, top = 22, base = height - 24
  const slot = (right - left) / Math.max(1, columns.length)
  const bar = Math.max(2, Math.min(36, slot * 0.62))
  const x = (i: number) => left + slot * i + slot / 2
  const y = (v: number) => base - (base - top) * Math.max(0, v) / (high || 1)
  // Rótulo cabe a cada `step` colunas: em tela estreita o eixo rareia, mas a última coluna sempre tem nome.
  const step = Math.max(every, Math.ceil(46 / slot))
  const active = cursor.active
  const point = active == null ? null : columns[active]
  const hasGap = columns.some(c => c.value == null)
  const hasPartial = columns.some(c => c.partial && c.value != null)
  return <div className="chart-frame column-chart" ref={ref}>
    <div className="chart-surface" tabIndex={0} role="group" aria-label={label + '. Use as setas para percorrer os valores.'}
      onKeyDown={cursor.onKeyDown} onBlur={cursor.onBlur}>
      <svg viewBox={`0 0 ${width} ${height}`} role="img" aria-label={label} width={width} height={height}
        onPointerMove={e => {
          const at = e.clientX - e.currentTarget.getBoundingClientRect().left
          cursor.setActive(Math.max(0, Math.min(columns.length - 1, Math.floor((at - left) / slot))))
        }} onPointerLeave={() => cursor.setActive(null)}>
        <g className="chart-grid">{ticks.map(t => <g key={t}><line x1={left} x2={right} y1={y(t)} y2={y(t)} />
          <text x={left - 8} y={y(t) + 4} textAnchor="end">{decimal(t)}</text></g>)}</g>
        {columns.map((c, i) => {
          const slotX = left + slot * i
          return <g key={c.key}>
            {active === i && <rect className="chart-active" x={slotX} y={top - 8} width={slot} height={base - top + 8} />}
            {c.value == null
              ? <rect className="chart-gap" x={x(i) - bar / 2} y={top} width={bar} height={base - top} />
              : c.value > 0 && <path className="chart-column" data-partial={c.partial || undefined} d={column(x(i) - bar / 2, y(c.value), bar, base)} />}
            {(i % step === 0 && columns.length - 1 - i >= step || i === columns.length - 1) &&
              <text x={x(i)} y={base + 17} textAnchor="middle">{c.label}</text>}
          </g>
        })}
        <line className="chart-axis" x1={left} x2={right} y1={base} y2={base} />
        {trend && <g className="chart-trend">
          <line x1={x(trend.from)} x2={x(trend.to)} y1={y(trend.fromValue)} y2={y(trend.toValue)} />
          <text className="chart-label" x={x(trend.to)} y={y(trend.toValue) - 8} textAnchor="end">{trend.label}</text>
        </g>}
        {references.map(r => <g key={r.key} className="chart-reference">
          <line x1={left} x2={right} y1={y(r.value)} y2={y(r.value)} />
          <text className="chart-label" x={left + 6} y={y(r.value) - 6}>{r.label}</text>
        </g>)}
      </svg>
      {point && active != null && <div className="chart-tooltip" style={{ left: Math.min(Math.max(x(active), 80), width - 80) }} aria-hidden="true">
        <span>{point.title}</span>
        <strong>{point.value == null ? gap : format(point.value)}</strong>
        {point.note && point.value != null && <small>{point.note}</small>}
        {point.partial && point.value != null && <small>Período em andamento</small>}
      </div>}
      <span className="sr-only" aria-live="polite">{point ? `${point.title}: ${point.value == null ? gap.toLocaleLowerCase('pt-BR') : format(point.value)}${point.note && point.value != null ? `, ${point.note}` : ''}${point.partial ? ', período em andamento' : ''}` : ''}</span>
    </div>
    {(hasGap || hasPartial || legend) && <ul className="chart-legend">
      {hasPartial && <li><i className="chart-key" data-partial="true" aria-hidden="true" />Período em andamento</li>}
      {hasGap && <li><i className="chart-key" data-gap="true" aria-hidden="true" />{gap}</li>}
      {legend}
    </ul>}
    <details className="chart-values"><summary>{values}</summary>
      <dl>{columns.map(c => <div key={c.key}><dt>{c.title}</dt><dd>{c.value == null ? gap : format(c.value)}{c.note && c.value != null ? ` (${c.note})` : ''}{c.partial && c.value != null ? ' (parcial)' : ''}</dd></div>)}</dl>
    </details>
  </div>
}
