import { Card } from '@/components/ui/card'
import { Skeleton } from '@/components/ui/skeleton'
import '@/features/home-dashboard/home.css'
import './stock-items.css'

/** Mesma estrutura da lista (atualização, quatro números, filtros e linhas), para nada pular quando os dados chegam. */
export function StockItemsSkeleton() {
  return <div className="hd-page hd-skeleton" aria-busy="true">
    <span className="sr-only" role="status">Contando cada caixinha…</span>
    <div className="hd-freshness" aria-hidden="true"><Skeleton className="hd-sk-stamp" /><Skeleton className="hd-sk-stamp" /></div>
    <div className="stats-grid hd-kpis" aria-hidden="true">{Array.from({ length: 4 }, (_, i) => <Card key={i} className="stat-card">
      <Skeleton className="hd-sk-text" /><Skeleton className="hd-sk-value" /><Skeleton className="hd-sk-text" /></Card>)}</div>
    <Card className="section-panel hd-block" aria-hidden="true">
      <div className="section-heading"><div className="hd-skeleton-heading"><Skeleton className="hd-sk-title" /></div></div>
      <div className="si-situations">{Array.from({ length: 5 }, (_, i) => <Skeleton key={i} className="si-sk-situation" />)}</div>
      <div className="hd-tools"><Skeleton className="hd-sk-search" /><Skeleton className="hd-sk-filter" /><Skeleton className="hd-sk-filter" /></div>
      <div className="hd-sk-rows">{Array.from({ length: 8 }, (_, i) => <div key={i}><Skeleton /><Skeleton /><Skeleton /><Skeleton /></div>)}</div>
    </Card>
  </div>
}
