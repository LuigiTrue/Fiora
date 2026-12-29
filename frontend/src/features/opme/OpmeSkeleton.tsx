import { Card } from '@/components/ui/card'
import { Skeleton } from '@/components/ui/skeleton'
import '@/features/home-dashboard/home.css'
import './opme.css'

/** Linhas de meses ou de pastas: mesma altura e mesmas colunas da lista. */
export function RowsSkeleton({ rows = 6 }: { rows?: number }) {
  return <div className="opme-list hd-skeleton" aria-hidden="true">{Array.from({ length: rows }, (_, i) =>
    <div className="opme-row" key={i}><Skeleton /><Skeleton /><Skeleton className="opme-sk-tag" /><Skeleton /></div>)}</div>
}

export function OpmeSkeleton() {
  return <div className="hd-page" aria-busy="true">
    <span className="sr-only" role="status">Abrindo as pastas do OPME…</span>
    <Card className="section-panel hd-block" aria-hidden="true">
      <div className="section-heading"><div className="hd-skeleton-heading hd-skeleton"><Skeleton className="hd-sk-title" /></div></div>
      <RowsSkeleton />
    </Card>
  </div>
}

/** Processo de um paciente: resumo dos documentos, abas e a etapa aberta. */
export function ProcessSkeleton() {
  return <div className="hd-page hd-skeleton" aria-busy="true">
    <span className="sr-only" role="status">Abrindo a pasta do paciente…</span>
    <Card className="section-panel" aria-hidden="true">
      <div className="section-heading"><div className="hd-skeleton-heading"><Skeleton className="hd-sk-title" /><Skeleton className="hd-sk-text" /></div></div>
      <div className="opme-docs">{Array.from({ length: 5 }, (_, i) => <span key={i}><Skeleton className="opme-sk-field" /></span>)}</div>
    </Card>
    <Skeleton className="opme-sk-field" />
    <Card className="section-panel" aria-hidden="true"><div className="opme-body"><Skeleton /><Skeleton className="opme-sk-page" /></div></Card>
  </div>
}
