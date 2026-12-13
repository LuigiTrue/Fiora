import { useId } from 'react'
import { useChartWidth } from './useChartWidth'
import type { ChartPoint } from './dashboard-data'

const chartNames = {
  line: 'Linha', area: 'Área', column: 'Colunas', bar: 'Barras horizontais',
  pie: 'Pizza', donut: 'Rosca', radar: 'Radar', radial: 'Radial',
}
export type ChartKind = keyof typeof chartNames
export { chartNames }

export function Sparkline({ values, label }: { values: number[]; label: string }) {
  const min = Math.min(...values), range = Math.max(...values) - min || 1
  const points = values.map((v, i) => [3 + 92 * i / Math.max(1, values.length - 1), 25 - 20 * (v - min) / range])
  return <svg className="dash-spark" viewBox="0 0 98 30" role="img" aria-label={label + ' em ordem mensal: ' + values.join(', ')}>
    <polyline points={points.join(' ')} fill="none" stroke="currentColor" strokeWidth="2" strokeLinejoin="round" />
    <circle cx={points.at(-1)?.[0]} cy={points.at(-1)?.[1]} r="2.5" fill="currentColor" />
  </svg>
}

function Cartesian({ data, kind, width }: { data: ChartPoint[]; kind: ChartKind; width: number }) {
  const gradientId = useId()
  const peak = Math.max(...data.map(point => point.value))
  const ceiling = Math.ceil(Math.max(1, ...data.map(d => d.value)) / 20) * 20
  const left = 39, right = width - 18, top = 26, bottom = 167
  if (kind === 'bar') {
    return <>{data.map(({ label, value }, i) => {
      const y = 28 + i * 41, barWidth = (width - 106) * value / ceiling
      return <g key={label}><text x={0} y={y + 5}>{label}</text>
        <rect x={58} y={y - 10} rx={3} width={barWidth} height={20} fill={value === peak ? "var(--plot-ink)" : "var(--plot-secondary)"} />
        <text x={64 + barWidth} y={y + 5}>{value}</text></g>
    })}</>
  }
  const slot = (right - left) / data.length
  const points = data.map(({ value }, i) => [left + slot * (i + 0.5), bottom - (bottom - top) * value / ceiling])
  return <>
    <defs><linearGradient id={gradientId} x2="0" y2="1" gradientUnits="objectBoundingBox"><stop stopColor="var(--plot-ink)" stopOpacity=".48" /><stop offset="1" stopColor="var(--plot-ink)" stopOpacity=".04" /></linearGradient></defs>
    {[0, 0.5, 1].map(fraction => {
      const y = bottom - (bottom - top) * fraction
      return <g key={fraction}><line x1={left} x2={right} y1={y} y2={y} className="dash-guide" /><text x={left - 7} y={y + 4} textAnchor="end">{ceiling * fraction}</text></g>
    })}
    {kind === 'area' && <polygon points={[[points[0][0],bottom], ...points, [points.at(-1)![0],bottom]].join(' ')} fill={'url(#'+gradientId+')'} />}
    {kind !== 'column' && <polyline points={points.join(' ')} fill="none" stroke="var(--plot-ink)" strokeWidth="3.5" strokeLinejoin="round" />}
    {points.map(([x, y], i) => <g key={data[i].label}>
      <title>{data[i].label} · {data[i].value} unidades</title>
      {kind === 'column' ? <rect x={x - slot * .25} y={y} width={slot * .5} height={bottom - y} rx={3} fill={i === data.length - 1 ? "var(--plot-ink)" : "var(--plot-secondary)"} />
        : <circle cx={x} cy={y} r={i === data.length - 1 ? 5.5 : 3.5} fill={i === data.length - 1 ? "var(--plot-ink)" : "var(--plot-surface)"} stroke="var(--plot-ink)" strokeWidth={2} />}
      <text className={i === data.length - 1 ? "dash-point-latest" : undefined} x={x} y={y - 11} textAnchor="middle">{data[i].value}</text>
      <text x={x} y={bottom + 20} textAnchor="middle">{data[i].label}</text>
    </g>)}
  </>
}

const sectorColor = (index: number) => 'var(--series-' + (index + 1) + ')'
function SectorChart({ data, kind, width }: { data: ChartPoint[]; kind: ChartKind; width: number }) {
  const cx = width / 2, cy = 101, radius = Math.min(76, width / 2 - (kind === 'radar' ? 62 : 48))
  const total = data.reduce((acc, row) => acc + row.value, 0)
  function point(i: number, length: number) {
    const angle = i * Math.PI * 2 / data.length - Math.PI / 2
    return [cx + Math.cos(angle) * length, cy + Math.sin(angle) * length]
  }
  if (kind === 'radar') return <>
    {[.25, .5, .75, 1].map(f => <polygon key={f} points={data.map((_,i) => point(i,radius*f)).join(' ')} fill="none" className="dash-guide" />)}
    {data.map(({label},i) => {
      const [x,y] = point(i,radius), [tx,ty] = point(i,radius + 13)
      return <g key={label}><line x1={cx} y1={cy} x2={x} y2={y} className="dash-guide" /><text x={tx} y={ty + 4} textAnchor={i===1?'start':i===3?'end':'middle'}>{label}</text></g>
    })}
    <polygon points={data.map(({value},i) => point(i,radius*value/100)).join(' ')} stroke="var(--lab-mark)" strokeWidth={2} fill="var(--lab-mark)" fillOpacity=".2" />
  </>
  if (kind === 'radial') return <>{data.map(({label,value},i) => {
    const r = radius - i * 14
    return <g key={label} transform={'rotate(-90 '+cx+' '+cy+')'}><title>{label} · {value}%</title>
      <circle cx={cx} cy={cy} r={r} fill="none" stroke="var(--muted)" strokeWidth={9} />
      <circle cx={cx} cy={cy} r={r} pathLength={100} fill="none" stroke={sectorColor(i)} strokeWidth={9} strokeDasharray={value+' '+(100-value)} /></g>
  })}</>
  let offset = 0
  const ring = kind === 'donut'
  return <>
    {data.map(({label,value},i) => {
      const start = offset
      offset += total ? value/total*100 : 0
      const thickness = ring ? radius*.4 : radius
      return <circle key={label} transform={'rotate(-90 '+cx+' '+cy+')'} cx={cx} cy={cy} r={radius - thickness/2}
        pathLength={100} fill="none" stroke={sectorColor(i)} strokeWidth={thickness} strokeDasharray={(offset-start)+' '+(100-offset+start)} strokeDashoffset={-start}>
        <title>{label} · {value} unidades</title></circle>
    })}
    {ring && <><text className="dash-total" textAnchor="middle" x={cx} y={cy}>{total}</text><text textAnchor="middle" x={cx} y={cy+17}>unidades</text></>}
  </>
}

export function DashboardChart({ kind, data, title, unit, period }: { period: number; kind: ChartKind; data: ChartPoint[]; title: string; unit: string }) {
  const { ref, width } = useChartWidth()
  const polar = kind === 'radar' || kind === 'radial' || kind === 'donut' || kind === 'pie'
  const monthly = kind === 'line' || kind === 'area' || kind === 'column'
  const latest = data.at(-1)!
  const first = data[0]
  const delta = latest.value - first.value
  const leader = data.reduce((best, point) => point.value > best.value ? point : best)
  const featured = monthly ? latest : leader
  return <figure className="dash-chart dash-feature" data-monthly={monthly}>
    <figcaption>
      <div><h4>{title}</h4><p className="dash-feature-value"><strong>{featured.value}</strong> {unit === '%' ? '%' : 'unidades'}</p></div>
      <div className="dash-feature-context"><strong>{monthly ? latest.label : leader.label}</strong>
        <p>{monthly ? `${delta > 0 ? '+' : ''}${delta} un. desde ${first.label.toLocaleLowerCase('pt-BR')}` : unit === '%' ? 'Maior atendimento' : 'Maior volume'}</p></div>
    </figcaption>
    {kind === 'radar' && <small>0 a 100% · intervalos de 25%</small>}
    <div ref={ref}><svg className="lab-chart-change" key={kind + period} viewBox={'0 0 '+width+' 202'} role="img" aria-label={chartNames[kind]+'. '+title+'. '+data.map(d=>d.label+': '+d.value+' '+unit).join('. ')}>
      {polar ? <SectorChart kind={kind} data={data} width={width} /> : <Cartesian kind={kind} data={data} width={width} />}
    </svg></div>
    {kind === 'radial' && <small>Anéis de fora para dentro</small>}
    {polar && <ul className="dash-legend">{data.map((point,i) => <li key={point.label}><i style={{ backgroundColor: kind === 'radar' ? 'var(--lab-mark)' : sectorColor(i) }} />{point.label} <strong>{point.value}{unit === '%' ? '%' : ' un.'}</strong></li>)}</ul>}
  </figure>
}
