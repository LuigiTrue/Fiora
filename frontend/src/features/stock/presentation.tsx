import type { ReactNode } from 'react'
import { CalendarDays, type LucideIcon } from 'lucide-react'
import { Card } from '@/components/ui/card'
import type { Criticality } from './contracts'
import './stock.css'

export const categoryNames: Record<number, string> = {
  0: 'Medicamento comum',
  1: 'Antibiótico',
  2: 'MAV',
  3: 'Controlados',
  5: 'Material',
  6: 'Medicamentos e soluções farmacêuticas',
  7: 'Insumos médico-hospitalares',
  8: 'Implantes e componentes de fixação ortopédica',
  9: 'Proteção e vestuário de segurança',
  10: 'Equipamentos, instrumentais e acessórios assistenciais',
  11: 'Limpeza, desinfecção, lavanderia e resíduos',
  12: 'Material de escritório, papelaria e impressos',
  13: 'Identificação e rotulagem',
  14: 'Informática, manutenção e infraestrutura',
  15: 'Embalagens, utensílios e utilidades',
  16: 'Enxoval e vestuário hospitalar',
  17: 'Nutrição clínica e fórmulas alimentares',
  18: 'Antissepsia e higiene pessoal',
  19: 'Diagnóstico, coleta e laboratório',
  20: 'Esterilização e controle do processamento',
  21: 'Dispositivos e insumos de hemodiálise',
  22: 'Concentrado básico para hemodiálise',
  23: 'Solução ácida para hemodiálise',
  24: 'Natureza de uso a confirmar',
}

const money = new Intl.NumberFormat('pt-BR', { style: 'currency', currency: 'BRL', minimumFractionDigits: 2, maximumFractionDigits: 6 })
const number = new Intl.NumberFormat('pt-BR', { maximumFractionDigits: 3 })
export const brl = (n: number | null | undefined) => n == null ? 'Sem preço' : money.format(n)
export const qty = (n: number | null | undefined, unit = '') => n == null ? 'Sem registro' : (number.format(n) + ' ' + unit).trim()
export const date = (iso: string) => new Date(iso.slice(0, 10) + 'T00:00:00Z').toLocaleDateString('pt-BR', { timeZone: 'UTC' })
// Produtos sem controle de lote ficam no lote SEM LOTE, com validade 31/12/9999 (Batch.NoExpiry no backend).
export const noExpiry = (iso: string | null | undefined) => !!iso && iso.startsWith('9999-12-31')
export const expiry = (iso: string) => noExpiry(iso) ? 'Sem validade' : date(iso)
export const level = (value: Criticality) => value == null ? 'Sem classe' : ['X', 'Y', 'Z'][value]

export const period = (iso: string) => new Intl.DateTimeFormat('pt-BR', { month: 'long', year: 'numeric', timeZone: 'UTC' }).format(new Date(iso.slice(0,10) + 'T00:00:00Z'))

export function StockReference({ reference }: { reference: string }) {
  return <footer className="stk-reference"><CalendarDays size={15} aria-hidden="true" /> Dados fictícios · <time dateTime={reference}>{date(reference)}</time></footer>
}
export function Metric({ label, value, detail, icon: Icon }: {
  label: string
  value: ReactNode
  detail?: string
  icon?: LucideIcon
}) {
  return <Card className="stk-metric">
    <div className="stk-metric-heading"><span>{label}</span>{Icon && <Icon className="fv-metric-icon" aria-hidden="true" />}</div>
    <strong>{value}</strong>
    {detail && <small>{detail}</small>}
  </Card>
}
export function Table({ title, columns, children }: { title: string; columns: ReactNode[]; children: ReactNode }) {
  return <div className="stk-scroll" role="region" aria-label={title} tabIndex={0}><table className="stk-table data-table">
    <caption className="sr-only">{title}</caption><thead><tr>{columns.map((col, i) => <th scope="col" key={i}>{col}</th>)}</tr></thead><tbody>{children}</tbody>
  </table></div>
}
export function ItemName({ name, code }: { name: string; code: string }) {
  return <><strong>{name}</strong><small className="stk-code">{code}</small></>
}
