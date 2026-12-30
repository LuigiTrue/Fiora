import { CircleCheck, CircleDashed, Hourglass, Send, type LucideIcon } from 'lucide-react'
import { Skeleton } from '@/components/ui/skeleton'
import { Card } from '@/components/ui/card'
import { RowsSkeleton } from '@/features/opme/OpmeSkeleton'
import type { CardStatus } from '@/lib/invoiceCards'
import '@/features/product/status.css'

export const cardStatus: Record<CardStatus, { label: string; tone: 'neutral' | 'warning' | 'regular' | 'progress'; icon: LucideIcon }> = {
  aguardando: { label: 'Aguardando assinaturas', tone: 'progress', icon: Hourglass },
  enviar: { label: 'Falta enviar', tone: 'warning', icon: Send },
  verificar: { label: 'A verificar', tone: 'neutral', icon: CircleDashed },
  assinado: { label: 'Tudo assinado', tone: 'regular', icon: CircleCheck },
}

export function CardStatusTag({ status }: { status: string }) {
  const { label, tone, icon: Icon } = cardStatus[status as CardStatus] ?? cardStatus.verificar
  return <span className="pd-status" data-tone={tone} data-size="sm"><Icon size={13} aria-hidden="true" /><strong>{label}</strong></span>
}

export function TrackingSkeleton() {
  return <div className="hd-page" aria-busy="true">
    <span className="sr-only" role="status">Lendo os cartões do Trello…</span>
    <Card className="section-panel hd-block" aria-hidden="true">
      <div className="section-heading"><div className="hd-skeleton-heading hd-skeleton"><Skeleton className="hd-sk-title" /></div></div>
      <RowsSkeleton />
    </Card>
  </div>
}

/** Página do cartão: situação, três documentos, checklist e produtos. */
export function CardSkeleton() {
  return <div className="hd-page hd-skeleton" aria-busy="true">
    <span className="sr-only" role="status">Abrindo o cartão…</span>
    <Card className="section-panel" aria-hidden="true">
      <div className="section-heading"><div className="hd-skeleton-heading"><Skeleton className="hd-sk-title" /><Skeleton className="hd-sk-text" /></div></div>
      <div className="card-docs">{[1, 2, 3].map(i => <span key={i}><Skeleton className="opme-sk-block" /></span>)}</div>
    </Card>
    <div className="card-columns">{[1, 2].map(i => <Card key={i} className="section-panel" aria-hidden="true"><div className="opme-body"><Skeleton /><Skeleton className="opme-sk-page" /></div></Card>)}</div>
  </div>
}
