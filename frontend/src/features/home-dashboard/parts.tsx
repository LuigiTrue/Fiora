import { useState, type ReactNode } from 'react'
import { Clock3, Download, FileText, OctagonAlert, Search, TriangleAlert, type LucideIcon } from 'lucide-react'
import { Quantity } from '@/components/shared/Quantity'
import type { DashboardRules, Xyz } from '@/api/dashboard'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { exportTable, type ExportTable } from '@/features/inventory-dashboard/exportGrid'
import { date } from '@/features/stock/presentation'
import { days, plural } from '@/lib/format'
import './home.css'

export const PAGE_SIZE = 15

/** Data ISO (aaaa-mm-dd) em dd/mm/aaaa, sem fuso; vazio vira o texto pedido. */
export const day = (iso: string | null | undefined, empty = '—') => iso ? date(iso) : empty
/** dd/mm, para períodos curtos. */
export const shortDay = (iso: string) => date(iso).slice(0, 5)
/** Dias corridos entre duas datas ISO, só para leitura ("em 12 dias"). */
export const between = (from: string, to: string) => Math.round((Date.parse(to.slice(0, 10)) - Date.parse(from.slice(0, 10))) / 864e5)
export { plural }

const normalize = (s: string) => s.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLocaleLowerCase('pt-BR')
/** Busca por código (com zeros à esquerda) ou por nome, sem acento. */
export function matches(row: { code: string; name: string }, term: string) {
  const t = normalize(term.trim())
  return !t || row.code.includes(t) || normalize(row.name).includes(t)
}

export function usePaged<T>(rows: T[], size = PAGE_SIZE) {
  const [page, setPage] = useState(1)
  const pages = Math.max(1, Math.ceil(rows.length / size))
  const current = Math.min(page, pages)
  return { rows: rows.slice((current - 1) * size, current * size), page: current, pages, setPage, reset: () => setPage(1) }
}

export function SearchField({ label, value, onChange }: { label: string; value: string; onChange: (value: string) => void }) {
  return <label className="stk-search hd-search"><Search size={16} aria-hidden="true" />
    <Input type="search" aria-label={label} placeholder={label} value={value} onChange={e => onChange(e.target.value)} /></label>
}

/** Rodapé da tabela: contagem (anunciada ao filtrar), paginação e exportação. */
export function TableFooter({ total, noun, paged, children }: {
  total: number
  noun: [string, string]
  paged: { page: number; pages: number; setPage: (page: number) => void }
  children?: ReactNode
}) {
  return <div className="hd-footer">
    <span role="status">{plural(total, noun[0], noun[1])}{paged.pages > 1 && ` · página ${paged.page} de ${paged.pages}`}</span>
    <div>{paged.pages > 1 && <>
      <Button variant="outline" size="sm" disabled={paged.page <= 1} onClick={() => paged.setPage(paged.page - 1)}>Anterior</Button>
      <Button variant="outline" size="sm" disabled={paged.page >= paged.pages} onClick={() => paged.setPage(paged.page + 1)}>Próxima</Button>
    </>}{children}</div>
  </div>
}

export function ExportButtons({ disabled, build }: { disabled: boolean; build: () => ExportTable | Promise<ExportTable> }) {
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  async function run(format: 'xlsx' | 'pdf') {
    setBusy(true)
    setError('')
    try { await exportTable(format, await build()) }
    catch { setError('Aiiiim luiginho… o arquivo não saiu. Tenta gerar de novo.') }
    finally { setBusy(false) }
  }
  return <>
    <Button variant="outline" size="sm" disabled={disabled || busy} onClick={() => run('xlsx')}><Download aria-hidden="true" />Exportar Excel</Button>
    <Button variant="outline" size="sm" disabled={disabled || busy} onClick={() => run('pdf')}><FileText aria-hidden="true" />Exportar PDF</Button>
    {error && <p role="alert" className="hd-export-error">{error}</p>}
  </>
}

/** Faixa de cobertura: abaixo do limite urgente é perigo; o restante dos críticos é atenção. Ícone e texto, nunca só cor. */
export function Coverage({ value, rules }: { value: number; rules: DashboardRules }) {
  const urgent = value < rules.urgentDays
  const Icon = urgent ? OctagonAlert : TriangleAlert
  return <span className="hd-band" data-band={urgent ? 'urgent' : 'attention'}>
    <Icon size={14} aria-hidden="true" />{days(value)}<span className="sr-only">{urgent ? ', urgente' : ', atenção'}</span></span>
}

export function BandLegend({ rules }: { rules: DashboardRules }) {
  return <p className="hd-legend">
    <span><span className="hd-band" data-band="urgent"><OctagonAlert size={13} aria-hidden="true" />Urgente</span> menos de {rules.urgentDays} dias</span>
    <span><span className="hd-band" data-band="attention"><TriangleAlert size={13} aria-hidden="true" />Atenção</span> {rules.urgentDays} a {rules.criticalDays - 1} dias</span>
  </p>
}

/** Curva ABC e criticidade XYZ do produto mestre. */
export function Classes({ abc, xyz }: { abc: string | null; xyz: Xyz | null }) {
  const level = xyz == null ? null : 'XYZ'[xyz]
  return <span className="hd-classes">
    <span className="stk-tag" data-class={abc ?? undefined} aria-hidden="true">{abc ?? '—'}</span>
    <span className="stk-tag" aria-hidden="true">{level ?? '—'}</span>
    <span className="sr-only">{abc ? 'Curva ' + abc : 'Sem curva ABC'}, {level ? 'criticidade ' + level : 'sem criticidade XYZ'}</span>
  </span>
}

/** Pedido em aberto: o que chega no prazo entra na conta; o que já passou da entrega aparece à parte e não conta. */
export function OpenOrders({ incoming, next, late, unit }: { incoming: number; next?: string | null; late: number; unit: string }) {
  if (incoming <= 0 && late <= 0) return <span className="hd-muted">Nenhum</span>
  return <>
    {incoming > 0 && <span className="hd-cell"><Quantity value={incoming} unit={unit} />{next && <small>chega {day(next)}</small>}</span>}
    {late > 0 && <small className="hd-late"><Clock3 size={13} aria-hidden="true" /><Quantity value={late} unit={unit} /> com entrega vencida</small>}
  </>
}

export function Empty({ icon: Icon, title, children }: { icon: LucideIcon; title: string; children?: ReactNode }) {
  return <div className="empty-state hd-empty-state" role="status">
    <span className="empty-icon"><Icon size={20} aria-hidden="true" /></span>
    <h3>{title}</h3>{children && <p>{children}</p>}
  </div>
}
