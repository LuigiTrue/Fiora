import { Card } from '@/components/ui/card'
import { Skeleton } from '@/components/ui/skeleton'

/** Uma fila de indicadores no formato dos cartões. */
export function CardsSkeleton() {
  return <div className="stats-grid hd-kpis" aria-hidden="true">{Array.from({ length: 4 }, (_, i) => <Card key={i} className="stat-card hd-skeleton">
    <Skeleton className="hd-sk-text" /><Skeleton className="hd-sk-value" /><Skeleton className="hd-sk-text" /></Card>)}</div>
}

/** Conteúdo de uma aba: a lista curta e o gráfico ao lado. */
export function TabSkeleton() {
  const heading = <div className="section-heading"><div className="hd-skeleton-heading"><Skeleton className="hd-sk-title" /></div></div>
  return <div className="hd-split" aria-hidden="true">
    <Card className="section-panel hd-block hd-skeleton">{heading}
      <div className="hd-sk-rows">{Array.from({ length: 6 }, (_, i) => <div key={i}><Skeleton /><Skeleton /><Skeleton /><Skeleton /></div>)}</div></Card>
    <Card className="section-panel hd-block hd-skeleton">{heading}
      <div className="hd-chart">{Array.from({ length: 6 }, (_, i) => <div key={i} className="hd-sk-bar"><Skeleton /><Skeleton /></div>)}</div></Card>
  </div>
}
