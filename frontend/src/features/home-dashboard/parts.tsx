import { useState, type ReactNode } from 'react'
import { Clock3, Download, FileText, OctagonAlert, PackageSearch, Search, TriangleAlert, type LucideIcon } from 'lucide-react'
import { Quantity, Rate } from '@/components/shared/Quantity'
import type { CriticalProduct, DashboardRules, Xyz } from '@/api/dashboard'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { exportTable, type ExportTable } from '@/lib/exportTable'
import { date } from '@/features/stock/presentation'
import { days, plural, quantity } from '@/lib/format'
import { useProductScope } from '@/lib/useProductScope'
import { frequency } from './criticalReport'
import './home.css'

export const PAGE_SIZE = 15

/** Data ISO (aaaa-mm-dd) em dd/mm/aaaa, sem fuso; vazio vira o texto pedido. */
export const day = (iso: string | null | undefined, empty = '—') => iso ? date(iso) : empty
/** dd/mm, para períodos curtos. */
export const shortDay = (iso: string) => date(iso).slice(0, 5)
/** Dias corridos entre duas datas ISO, só para leitura ("em 12 dias"). */
export const between = (from: string, to: string) => Math.round((Date.parse(to.slice(0, 10)) - Date.parse(from.slice(0, 10))) / 864e5)
export { frequency, plural }

const normalize = (s: string) => s.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLocaleLowerCase('pt-BR')
/** Busca por código (com zeros à esquerda) ou por nome, sem acento. */
export function matches(row: { code: string; name: string }, term: string) {
  const t = normalize(term.trim())
  return !t || row.code.includes(t) || normalize(row.name).includes(t)
}

/** Volta à página 1 quando o filtro geral por tipo e espécie muda. */
export function usePaged<T>(rows: T[], size = PAGE_SIZE) {
  const { key } = useProductScope()
  const [state, setState] = useState({ page: 1, key })
  const setPage = (page: number) => setState({ page, key })
  const page = state.key === key ? state.page : 1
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

export function ExportButtons({ disabled, build }: { disabled: boolean; build: (format: 'xlsx' | 'pdf') => ExportTable | Promise<ExportTable> }) {
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  async function run(format: 'xlsx' | 'pdf') {
    setBusy(true)
    setError('')
    try { await exportTable(format, await build(format)) }
    catch { setError('Aiiiim luiginho… o arquivo não saiu. Tenta gerar de novo.') }
    finally { setBusy(false) }
  }
  return <>
    <Button variant="outline" size="sm" disabled={disabled || busy} onClick={() => run('xlsx')}><Download aria-hidden="true" />Exportar Excel</Button>
    <Button variant="outline" size="sm" disabled={disabled || busy} onClick={() => run('pdf')}><FileText aria-hidden="true" />Exportar PDF</Button>
    {error && <p role="alert" className="hd-export-error">{error}</p>}
  </>
}

/** Média por dia, a frequência das saídas e a última delas: mostra se o uso é constante ou esporádico. `brief` omite a última, na prévia da Visão geral. */
export function Usage({ row: r, brief = false }: { row: CriticalProduct; brief?: boolean }) {
  return <span className="hd-cell">{r.dailyAverage > 0 ? <span className="hd-rate"><Rate value={r.dailyAverage} unit={r.unit} /> por dia</span> : 'Sem consumo'}
    <small>{frequency(r.activePeriods, r.periods, r.monthlyBasis)}</small>
    {!brief && r.lastConsumption && <small>última saída em {day(r.lastConsumption)}</small>}</span>
}

/**
 * Quando o estoque de hoje acaba, sem contar SC. A faixa vem do servidor: urgente é perigo, o restante dos críticos é atenção.
 * Ícone e texto, nunca só cor. No uso esporádico não há data a prever.
 */
export function Ends({ row: r }: { row: CriticalProduct }) {
  const text = r.stock <= 0 ? 'Zerado' : r.reason === 'Minimo' ? 'Abaixo do mínimo' : r.reason ? days(r.coverage) : 'Sem previsão'
  if (!r.reason) return <span className="hd-muted">{text}</span>
  const Icon = r.urgent ? OctagonAlert : TriangleAlert
  const detail = r.stock <= 0 ? null : r.reason === 'Minimo' ? `mínimo de ${quantity(r.minimum, r.unit)}${r.minimumStock ? ` no ${r.minimumStock}` : ''}` : day(r.ruptureOn)
  return <span className="hd-cell"><span className="hd-band" data-band={r.urgent ? 'urgent' : 'attention'}>
    <Icon size={14} aria-hidden="true" />{text}<span className="sr-only">{r.urgent ? ', urgente' : ', crítico'}</span></span>
    {detail && <small>{detail}</small>}</span>
}

/** Por que um produto de uso esporádico está nos críticos mesmo assim. */
export function EssentialNote({ row: r }: { row: CriticalProduct }) {
  if (!r.reason || r.reason === 'Cobertura') return null
  const why = [r.xyz === 2 && 'criticidade Z', r.kit && 'item de carrinho ou maleta', r.minimum != null && 'mínimo no cadastro'].filter(Boolean).join(', ')
  return <small className="hd-note">Uso esporádico, mas não pode faltar: {why}</small>
}

export function BandLegend({ rules }: { rules: DashboardRules }) {
  return <p className="hd-legend">
    <span><span className="hd-band" data-band="urgent"><OctagonAlert size={13} aria-hidden="true" />Urgente</span> menos de {rules.urgentDays} dias ou zerado</span>
    <span><span className="hd-band" data-band="attention"><TriangleAlert size={13} aria-hidden="true" />Crítico</span> {rules.urgentDays} a {rules.criticalDays - 1} dias ou abaixo do mínimo</span>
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
export function OpenOrders({ incoming, late, unit }: { incoming: number; late: number; unit: string }) {
  if (incoming <= 0 && late <= 0) return <span className="hd-muted">Nenhum</span>
  return <>
    {incoming > 0 && <span className="hd-cell"><Quantity value={incoming} unit={unit} /></span>}
    {late > 0 && <small className="hd-late"><Clock3 size={13} aria-hidden="true" /><Quantity value={late} unit={unit} /> com entrega vencida</small>}
  </>
}

/** Vazio por causa do filtro geral: não diz que está tudo bem, porque os outros produtos estão escondidos. */
export function ScopedEmpty({ children = 'Troca o tipo ou a espécie no alto da tela, ou limpa o filtro.' }: { children?: ReactNode }) {
  return <Empty icon={PackageSearch} title="Nenhum produto com esse tipo e espécie">{children}</Empty>
}

export function Empty({ icon: Icon, title, children }: { icon: LucideIcon; title: string; children?: ReactNode }) {
  return <div className="empty-state hd-empty-state" role="status">
    <span className="empty-icon"><Icon size={20} aria-hidden="true" /></span>
    <h3>{title}</h3>{children && <p>{children}</p>}
  </div>
}
