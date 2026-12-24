import { useCallback, useEffect, useRef, useState, type FormEvent, type RefObject } from 'react'
import { ClipboardCheck } from 'lucide-react'
import type { Session, SupplySite } from '@/api/client'
import { siteLabel } from '@/api/replenishmentPlan'
import { readCounts, saveCount, type CountRow } from '@/api/stockChecks'
import { Quantity } from '@/components/shared/Quantity'
import { SegmentedChoice } from '@/components/shared/SegmentedChoice'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { Skeleton } from '@/components/ui/skeleton'
import { date, ItemName, Table } from '@/features/stock/presentation'
import { count, percent } from '@/lib/format'
import { unitLabel } from '@/lib/units'
import { useProductScope, useScoped } from '@/lib/useProductScope'
import { useServiceRead } from '@/lib/useServiceRead'
import { can } from '@/modules'
import { PanelError } from './DailyPanel'

const sites: SupplySite[] = ['997', '998', '1059']

/** `?estoque=` abre no estoque do aviso que trouxe a pessoa até aqui; sem ele, ou com outro código, vale o primeiro liberado. */
export function countSite(user: Session, search: string): SupplySite {
  const asked = new URLSearchParams(search).get('estoque'), allowed = countSites(user)
  return allowed.find(site => site === asked) ?? allowed[0] ?? '997'
}

/** Estoques com contagem que o usuário vê. */
export const countSites = (user: Session) => sites.filter(site => !user.stocks || user.stocks.includes(site))

/** Contagem física de um produto: o saldo no sistema vai junto e a API recusa se ele mudou desde a consulta. */
function CountForm({ site, row, saved }: { site: SupplySite; row: CountRow; saved: () => void }) {
  const [value, setValue] = useState('')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const ticket = useRef('')
  async function submit(event: FormEvent) {
    event.preventDefault()
    if (busy) return
    setBusy(true)
    setError('')
    ticket.current ||= crypto.randomUUID()
    try {
      await saveCount(site, { id: ticket.current, itemId: row.itemId, expected: row.balance, counted: Number(value), unit: row.unit })
      saved()
    } catch (e) { setError(e instanceof Error ? e.message : 'A contagem não foi registrada. Confere a conexão e registra de novo.') }
    finally { setBusy(false) }
  }
  return <form onSubmit={submit} className="rp-count-form">
    <label>Contagem física de {row.name} no {site} ({unitLabel(row.unit)})<Input type="number" min="0" step="0.001" required autoComplete="off"
      disabled={busy} value={value} onChange={e => { ticket.current = ''; setValue(e.target.value) }} /></label>
    <p className="stk-caption">Saldo no sistema: <Quantity value={row.balance} unit={row.unit} />.</p>
    <Button type="submit" disabled={busy}>{busy ? 'Registrando…' : 'Registrar contagem'}</Button>
    {error && <p role="alert" className="rp-field-error">{error}</p>}
  </form>
}

function CountsSkeleton() {
  return <div role="status"><span className="sr-only">Recontando as contagens…</span>
    <div aria-hidden="true">{[0, 1, 2, 3].map(i => <div className="rp-sk-row" key={i}><Skeleton /><Skeleton /><Skeleton /></div>)}</div></div>
}

const nothing: CountRow[] = []

/** Contagens físicas do 997, do 998 e do 1059: registro e acurácia por produto nos últimos 28 dias. */
export function CountsPanel({ user, site, choose, focusTitle }: {
  user: Session; site: SupplySite; choose: (site: SupplySite) => void; focusTitle: RefObject<boolean>
}) {
  const title = useRef<HTMLHeadingElement>(null)
  // O atalho do aviso some com a aba dele: o foco vai para o título das contagens.
  useEffect(() => {
    if (!focusTitle.current) return
    focusTitle.current = false
    title.current?.focus()
  }, [focusTitle])
  const [editing, setEditing] = useState(false)
  const [itemId, setItemId] = useState('')
  const [notice, setNotice] = useState('')
  const read = useCallback((signal: AbortSignal) => readCounts(site, signal), [site])
  const { data, loading, error, retry } = useServiceRead(read)
  const { active } = useProductScope()
  const items = useScoped(data?.items ?? nothing)
  const counted = items.filter(row => row.checks > 0)
  const selected = items.find(row => String(row.itemId) === itemId)
  function reset() { setEditing(false); setItemId(''); setNotice('') }
  return <div className="rp-tab" aria-busy={loading}>
    <div className="rp-header">
      <SegmentedChoice legend="Estoque" hideLegend size="sm" value={site} onChange={value => { reset(); choose(value) }}
        options={countSites(user).map(value => ({ value, label: value }))} />
      {can(user, 'CountsEdit') && <Button size="sm" variant={editing ? 'outline' : 'default'} aria-expanded={editing} aria-controls="rp-count" disabled={!data}
        onClick={() => { const next = !editing; reset(); setEditing(next) }}><ClipboardCheck aria-hidden="true" />{editing ? 'Fechar' : 'Registrar contagem'}</Button>}
    </div>
    {notice && <p role="status" className="rp-context">{notice}</p>}
    {error ? <PanelError message={`As contagens não carregaram. ${error}`} retry={retry} /> : <section className="stk-panel" aria-labelledby="rp-counts-title">
      <div className="stk-panel-title"><h2 ref={title} id="rp-counts-title" tabIndex={-1}>{siteLabel(site)}</h2>
        {data && <span className="stk-caption">De {date(data.from)} a {date(data.today)}</span>}</div>
      {editing && data && <div id="rp-count" className="rp-count">
        <label>Produto<select value={itemId} onChange={event => setItemId(event.target.value)}>
          <option value="">Selecione o produto</option>
          {items.map(row => <option key={row.itemId} value={row.itemId}>{row.name} · {row.code}</option>)}</select></label>
        {data.items.length === 0 && <p className="stk-caption">Nenhum produto vinculado ao {site}. Vincule em Configurações → Estoques.</p>}
        {data.items.length > 0 && items.length === 0 && <p className="stk-caption">Nenhum produto desse tipo e espécie no {site}.</p>}
        {selected && <CountForm key={selected.itemId} site={site} row={selected}
          saved={() => { reset(); setNotice('Contagem registrada. Acurácia recalculada.'); retry() }} />}
      </div>}
      {loading || !data ? <CountsSkeleton /> : counted.length
        ? <Table title="Acurácia por produto" columns={['Produto', 'Contagens', 'Com erro', 'Acurácia']} numeric={[1, 2, 3]}>{counted.map(row =>
          <tr key={row.itemId}><th scope="row"><ItemName name={row.name} code={row.code} /></th>
            <td data-label="Contagens" className="numeric">{count(row.checks)}</td>
            <td data-label="Com erro" className="numeric">{count(row.checks - row.matches)}</td>
            <td data-label="Acurácia" className="numeric">{percent(100 * row.matches / row.checks)}</td></tr>)}</Table>
        : <p className="stk-empty">Nenhuma contagem {active && 'desse tipo e espécie '}registrada no {site} desde {date(data.from)}.</p>}
    </section>}
  </div>
}
