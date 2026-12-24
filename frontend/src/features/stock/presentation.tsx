import type { ReactNode } from 'react'
import { Link } from 'react-router-dom'
import type { LucideIcon } from 'lucide-react'
import { useAccess } from '@/auth/SessionProvider'
import { Card } from '@/components/ui/card'
import { date } from '@/lib/format'
import { useProductHref } from '@/lib/useProductHref'
import { Unit } from '@/components/shared/Quantity'
import './stock.css'

// Números saem do módulo único de formatação (Fase 2): estas telas continuam importando brl e qty daqui.
export { brl, qty } from '@/lib/format'
export { categoryNames } from '@/lib/categories'
export { date }
// Produtos sem controle de lote ficam no lote SEM LOTE, com validade 31/12/9999 (Batch.NoExpiry no backend).
export const noExpiry = (iso: string | null | undefined) => !!iso && iso.startsWith('9999-12-31')
export const expiry = (iso: string) => noExpiry(iso) ? 'Sem validade' : date(iso)
export const level = (value: 0 | 1 | 2 | null) => value == null ? 'Sem classe' : ['X', 'Y', 'Z'][value]

export const period = (iso: string) => new Intl.DateTimeFormat('pt-BR', { month: 'long', year: 'numeric', timeZone: 'UTC' }).format(new Date(iso.slice(0,10) + 'T00:00:00Z'))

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
/** `numeric` lista as colunas (pelo índice) alinhadas à direita; as células delas usam className="numeric". */
export function Table({ title, columns, numeric = [], children }: { title: string; columns: ReactNode[]; numeric?: number[]; children: ReactNode }) {
  return <div className="stk-scroll" role="region" aria-label={title} tabIndex={0}><table className="stk-table data-table">
    <caption className="sr-only">{title}</caption><thead><tr>{columns.map((col, i) => <th scope="col" key={i} className={numeric.includes(i) ? 'numeric' : undefined}>{col}</th>)}</tr></thead><tbody>{children}</tbody>
  </table></div>
}
/**
 * Nome e código do produto. O nome abre a ficha do produto (/Estoque/Produto/:codigo), que mostra o mestre da família.
 * A unidade vai depois do código; `link={false}` para código que não é do cadastro (produto de nota ainda não lançado).
 */
/** Código do estoque com o nome definido em Configurações → Estoques, quando ele diz mais que o código. */
export function StockName({ code, name }: { code: string; name?: string | null }) {
  return <>{code}{name && name.trim() !== code && <small className="stk-code">{name}</small>}</>
}

export function ItemName({ name, code, unit, link = true }: { name: string; code: string; unit?: string | null; link?: boolean }) {
  const productHref = useProductHref()
  const { can } = useAccess()
  const label = <strong>{name}</strong>
  return <>{link && code && can('StockView') ? <Link className="item-link" to={productHref(code)}>{label}</Link> : label}
    <small className="stk-code">{code}{unit?.trim() && <> · <Unit unit={unit} /></>}</small></>
}
