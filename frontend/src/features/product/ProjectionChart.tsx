import { Quantity } from '@/components/shared/Quantity'
import type { ProductSheet, SheetEvent } from '@/api/products'
import { niceTicks, useChartCursor } from '@/components/shared/ColumnChart'
import { useChartWidth } from '@/features/design-system/useChartWidth'
import { between, day } from '@/features/home-dashboard/parts'
import { Table } from '@/features/stock/presentation'
import { decimal, quantity, rate } from '@/lib/format'

type Projection = ProductSheet['projection']

const month = new Intl.DateTimeFormat('pt-BR', { month: 'short', timeZone: 'UTC' })
const monthLabel = (iso: string) => month.format(new Date(iso + 'T00:00:00Z')).replace('.', '')

export const eventNames: Record<SheetEvent['kind'], string> = { Chegada: 'Chegada de pedido', Vencimento: 'Lote vencendo', Ruptura: 'Estoque acaba' }

function describe(event: SheetEvent, unit: string) {
  if (event.kind === 'Chegada') return `chegam ${quantity(event.quantity, unit)}${event.reference ? ` (${event.reference})` : ''}`
  if (event.kind === 'Vencimento') return `vencem ${quantity(event.quantity, unit)}`
  return `faltam ${quantity(event.quantity, unit)} no dia`
}

/**
 * Estoque projetado dia a dia (saldo no fim do dia): uma linha na cor primária, o nível de 15 dias como referência tracejada,
 * chegadas e vencimentos como marcas na linha e a ruptura como linha vertical rotulada. A tabela de eventos é a versão completa.
 */
export function ProjectionChart({ projection, unit, criticalDays }: { projection: Projection; unit: string; criticalDays: number }) {
  const { ref, width } = useChartWidth()
  const { points, events, level, ruptureOn } = projection
  const cursor = useChartCursor(points.length, 30)
  const height = 240
  const ticks = niceTicks(Math.max(0, level, ...points.map(p => p.stock)))
  const high = ticks[ticks.length - 1]
  const left = 46, right = width - 8, top = 24, base = height - 26
  const start = points[0]?.date ?? ''
  const index = (iso: string) => between(start, iso)
  const x = (i: number) => left + (right - left) * i / Math.max(1, points.length - 1)
  const y = (v: number) => base - (base - top) * Math.max(0, v) / (high || 1)
  const line = points.map((p, i) => `${x(i).toFixed(1)},${y(p.stock).toFixed(1)}`).join(' ')
  const area = `${x(0)},${base} ${line} ${x(points.length - 1)},${base}`
  const months = points.flatMap((p, i) => p.date.endsWith('-01') && i > 6 && i < points.length - 6 ? [{ i, label: monthLabel(p.date) }] : [])
  const marks = events.filter(e => e.kind !== 'Ruptura' && index(e.date) >= 0 && index(e.date) < points.length)
  const arrivals = marks.filter(e => e.kind === 'Chegada')
  const rupture = ruptureOn ? index(ruptureOn) : null
  const active = cursor.active
  const focus = active == null ? null : points[active]
  const today = focus ? events.filter(e => e.date === focus.date) : []
  const summary = ruptureOn
    ? `Com o consumo de ${rate(projection.rate, unit)} por dia, o estoque acaba em ${day(ruptureOn)}.`
    : `Com o consumo de ${rate(projection.rate, unit)} por dia, o estoque não acaba nos próximos ${points.length} dias.`
  const checkpoints = points.filter((_, i) => i > 0 && (i + 1) % 30 === 0)
  return <div className="chart-frame projection-chart" ref={ref}>
    <div className="chart-surface" tabIndex={0} role="group" aria-label={'Estoque projetado. ' + summary + ' Use as setas para percorrer os dias.'}
      onKeyDown={cursor.onKeyDown} onBlur={cursor.onBlur}>
      <svg viewBox={`0 0 ${width} ${height}`} width={width} height={height} role="img" aria-label={summary}
        onPointerMove={e => {
          const at = e.clientX - e.currentTarget.getBoundingClientRect().left
          cursor.setActive(Math.max(0, Math.min(points.length - 1, Math.round((at - left) / (right - left) * (points.length - 1)))))
        }} onPointerLeave={() => cursor.setActive(null)}>
        <g className="chart-grid">{ticks.map(t => <g key={t}><line x1={left} x2={right} y1={y(t)} y2={y(t)} />
          <text x={left - 8} y={y(t) + 4} textAnchor="end">{decimal(t)}</text></g>)}</g>
        <polygon className="projection-area" points={area} />
        <polyline className="projection-line" points={line} />
        <line className="chart-axis" x1={left} x2={right} y1={base} y2={base} />
        <text x={x(0)} y={base + 18} textAnchor="start">hoje</text>
        {months.map(m => <g key={m.i}><line className="projection-tick" x1={x(m.i)} x2={x(m.i)} y1={base} y2={base + 4} />
          <text x={x(m.i)} y={base + 18} textAnchor="middle">{m.label}</text></g>)}
        {level > 0 && <g className="chart-reference">
          <line x1={left} x2={right} y1={y(level)} y2={y(level)} />
          <text className="chart-label" x={right - 4} y={y(level) - 6} textAnchor="end">{criticalDays} dias de consumo · <Quantity value={level} unit={unit} /></text>
        </g>}
        {rupture != null && rupture >= 0 && <g className="projection-rupture">
          <line x1={x(rupture)} x2={x(rupture)} y1={top - 10} y2={base} />
          <text className="chart-label" x={x(rupture) + (x(rupture) > right - 120 ? -6 : 6)} y={top - 2} textAnchor={x(rupture) > right - 120 ? 'end' : 'start'}>Acaba em {day(ruptureOn)}</text>
        </g>}
        {marks.map(e => {
          const i = index(e.date)
          const cx = x(i), cy = y(points[i].stock)
          return e.kind === 'Chegada'
            ? <g key={'c' + e.date + e.reference}><path className="projection-arrival" d={`M${cx},${cy - 7}L${cx + 6},${cy + 4}H${cx - 6}Z`} />
              {arrivals.length <= 4 && width >= 560 && <text className="chart-label" x={cx} y={cy - 12} textAnchor="middle">+{quantity(e.quantity)}</text>}</g>
            : <path key={'v' + e.date} className="projection-expiry" d={`M${cx},${cy + 6}L${cx + 5},${cy - 3}H${cx - 5}Z`} />
        })}
        {focus && active != null && <g className="projection-cursor">
          <line x1={x(active)} x2={x(active)} y1={top - 10} y2={base} />
          <circle cx={x(active)} cy={y(focus.stock)} r={4.5} />
        </g>}
      </svg>
      {focus && active != null && <div className="chart-tooltip" style={{ left: Math.min(Math.max(x(active), 90), width - 90) }} aria-hidden="true">
        <span>{day(focus.date)}</span>
        <strong><Quantity value={focus.stock} unit={unit} /> no fim do dia</strong>
        {today.map(e => <small key={e.kind + e.reference}>{eventNames[e.kind]}: {describe(e, unit)}</small>)}
      </div>}
      <span className="sr-only" aria-live="polite">{focus ? `${day(focus.date)}: ${quantity(focus.stock, unit)} no fim do dia${today.map(e => '; ' + describe(e, unit)).join('')}` : ''}</span>
    </div>
    <ul className="chart-legend">
      <li><i className="chart-key" aria-hidden="true" />Saldo no fim do dia</li>
      {level > 0 && <li><i className="chart-key" data-line="true" aria-hidden="true" />Nível de {criticalDays} dias de consumo</li>}
      {arrivals.length > 0 && <li><svg className="projection-key" viewBox="0 0 12 12" aria-hidden="true"><path className="projection-arrival" d="M6,0L12,11H0Z" /></svg>Chegada de pedido no prazo</li>}
      {marks.some(e => e.kind === 'Vencimento') && <li><svg className="projection-key" viewBox="0 0 12 12" aria-hidden="true"><path className="projection-expiry" d="M6,11L11,2H1Z" /></svg>Lote vencendo</li>}
      {rupture != null && <li><i className="chart-key projection-rupture-key" aria-hidden="true" />Dia em que o estoque acaba</li>}
    </ul>
    <details className="chart-values"><summary>Ver eventos e saldo a cada 30 dias</summary>
      {events.length > 0 && <Table title="Eventos da projeção" columns={['Data', 'Evento', 'Quantidade', 'Saldo no fim do dia']} numeric={[2, 3]}>
        {events.map(e => <tr key={e.kind + e.date + e.reference}><td>{day(e.date)}</td><td>{eventNames[e.kind]}{e.reference && <small className="stk-code">{e.reference}</small>}</td>
          <td className="numeric">{e.kind === 'Chegada' ? '+' : '−'}<Quantity value={e.quantity} unit={unit} /></td>
          <td className="numeric"><Quantity value={points[index(e.date)]?.stock} unit={unit} /></td></tr>)}
      </Table>}
      <dl>{checkpoints.map(p => <div key={p.date}><dt>{day(p.date)}</dt><dd><Quantity value={p.stock} unit={unit} /></dd></div>)}</dl>
    </details>
  </div>
}
