import { Skeleton } from '@/components/ui/skeleton'
import '@/features/opme/opme.css'

/** Mesmo desenho do painel Abrir uma nota. */
export function CaptureSkeleton() {
  return <div className="hd-page" role="status" aria-label="Carregando a captura"><section className="section-panel stk-panel"><div className="opme-body nf-sk">
    <Skeleton className="h-6 w-48" /><Skeleton className="opme-sk-field" /><Skeleton className="opme-sk-field" /><Skeleton className="opme-sk-field" /><Skeleton className="ml-auto h-9 w-40" />
  </div></section></div>
}
