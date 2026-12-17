import { Card } from '@/components/ui/card'
import { Skeleton } from '@/components/ui/skeleton'
import '@/features/home-dashboard/home.css'
import './product.css'

/** Mesma estrutura da ficha (busca, cabeçalho, seis números, regras, abas e um bloco) para nada pular quando os dados chegam. */
export function SheetSkeleton() {
  return <div className="pd-page hd-skeleton" aria-busy="true">
    <span className="sr-only" role="status">Juntando estoque, consumo e compras do produto…</span>
    <div className="pd-top" aria-hidden="true"><Skeleton className="hd-sk-search" /></div>
    <div className="page-heading" aria-hidden="true"><div className="hd-skeleton-heading">
      <Skeleton className="pd-sk-eyebrow" /><Skeleton className="pd-sk-title" /><Skeleton className="hd-sk-text" />
    </div></div>
    <div className="pd-identity" aria-hidden="true"><Skeleton className="pd-sk-chip" /><Skeleton className="pd-sk-chip" /><Skeleton className="pd-sk-chip" /></div>
    <div className="stats-grid pd-kpis" aria-hidden="true">{Array.from({ length: 6 }, (_, i) => <Card key={i} className="stat-card">
      <Skeleton className="hd-sk-text" /><Skeleton className="hd-sk-value" /><Skeleton className="hd-sk-text" /></Card>)}</div>
    <div className="pd-rules" aria-hidden="true">{Array.from({ length: 4 }, (_, i) => <Skeleton key={i} className="hd-sk-stamp" />)}</div>
    <div className="pd-sk-tabs" aria-hidden="true">{Array.from({ length: 5 }, (_, i) => <Skeleton key={i} />)}</div>
    <Card className="section-panel hd-block" aria-hidden="true">
      <div className="section-heading"><div className="hd-skeleton-heading"><Skeleton className="hd-sk-title" /><Skeleton className="hd-sk-text" /></div></div>
      <div className="hd-sk-rows">{Array.from({ length: 4 }, (_, i) => <div key={i}><Skeleton /><Skeleton /><Skeleton /><Skeleton /></div>)}</div>
    </Card>
  </div>
}
