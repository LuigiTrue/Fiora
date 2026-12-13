import { Skeleton } from '@/components/ui/skeleton'
import './invoices.css'

export function InvoiceLoading({ view = 'tracking' }: { view?: 'tracking' | 'create' | 'detail' | 'pending' }) {
  const panel = (rows: number) => <div className="stk-panel nf-placeholder">
    <Skeleton className="stk-sk-title" />
    {Array.from({ length: rows }, (_, i) => <div key={i}><Skeleton /><Skeleton /></div>)}
  </div>
  return <div className="stk-loading" role="status"><span className="sr-only">Carregando {view === 'pending' ? 'lançamentos' : 'nota fiscal'}…</span>
    <div aria-hidden="true">
      {view === 'tracking' && <div className="stk-metrics">{[1, 2, 3].map(n =>
        <div key={n} className="stk-metric"><Skeleton /><Skeleton className="stk-sk-value" /></div>)}</div>}
      {view === 'tracking' ? <div className="nf-columns">{panel(4)}{panel(3)}</div> : panel(view === 'pending' ? 3 : 7)}
    </div></div>
}
