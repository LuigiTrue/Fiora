import { CircleCheck, Hourglass, OctagonAlert } from 'lucide-react'
import type { OrderSummary } from '@/api/purchasing'
import '@/features/product/status.css'

const situations = {
  Aprovado: { label: 'Aprovado', tone: 'regular', icon: CircleCheck },
  ProdutosPendentes: { label: 'Produtos pendentes de aprovação', tone: 'critical', icon: OctagonAlert },
  AguardandoSc: { label: 'Aguardando vínculo de SC', tone: 'neutral', icon: Hourglass },
} as const

/** Situação da sugestão, ou de um produto dela, pela SC vinculada. Estar na SC é estar aprovado. */
export function SuggestionTag({ status }: { status: OrderSummary['status'] }) {
  const { label, tone, icon: Icon } = situations[status]
  return <span className="pd-status" data-tone={tone} data-size="sm"><Icon size={13} aria-hidden="true" /><strong>{label}</strong></span>
}
