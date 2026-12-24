import { Archive, CircleCheck, CircleSlash, ClipboardList, EyeOff, Hourglass, OctagonAlert, Ruler, TriangleAlert, type LucideIcon } from 'lucide-react'
import type { SheetStatus } from '@/api/products'
import './status.css'

export const statuses: Record<SheetStatus, { label: string; tone: 'critical' | 'warning' | 'regular' | 'neutral'; icon: LucideIcon }> = {
  Urgente: { label: 'Urgente', tone: 'critical', icon: OctagonAlert },
  Critico: { label: 'Crítico', tone: 'warning', icon: TriangleAlert },
  SobDemanda: { label: 'Sob demanda', tone: 'neutral', icon: ClipboardList },
  Regular: { label: 'Regular', tone: 'regular', icon: CircleCheck },
  Excesso: { label: 'Excesso', tone: 'neutral', icon: Archive },
  SemConsumo: { label: 'Sem consumo', tone: 'neutral', icon: Hourglass },
  SemMovimento: { label: 'Sem estoque e sem consumo', tone: 'neutral', icon: CircleSlash },
  SaldoParcial: { label: 'Saldo parcial', tone: 'neutral', icon: EyeOff },
  UnidadeDivergente: { label: 'Unidade divergente', tone: 'warning', icon: Ruler },
}

/** Situação do produto. `detail` completa a frase na Ficha; `size="sm"` é a etiqueta das tabelas. */
export function StockStatus({ status, detail, size }: { status: SheetStatus; detail?: string | null; size?: 'sm' }) {
  const { label, tone, icon: Icon } = statuses[status]
  return <span className="pd-status" data-tone={tone} data-size={size}><Icon size={size ? 13 : 15} aria-hidden="true" />
    <span><strong>{label}</strong>{detail && ' · ' + detail}</span></span>
}
