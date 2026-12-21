import { useCallback, useRef, useState, type FormEvent } from 'react'
import { useLocation, useNavigate } from 'react-router-dom'
import { Quantity } from '@/components/shared/Quantity'
import type { Session, SupplySite } from '@/api/client'
import { readCounts, saveCount, type CountRow } from '@/api/stockChecks'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { Unavailable } from '@/components/shared/Unavailable'
import { StockSelect } from '@/features/stock/StockSelect'
import { date, ItemName, Table } from '@/features/stock/presentation'
import { percent } from '@/lib/format'
import { useServiceRead } from '@/lib/useServiceRead'
import { Skeleton } from '@/components/ui/skeleton'

const sites: SupplySite[] = ['997', '998', '1059']

/** `?estoque=` abre no estoque do aviso que trouxe a pessoa até aqui; sem ele, ou com outro código, vale o 997. */
function initialSite(search: string): SupplySite {
  const asked = new URLSearchParams(search).get('estoque')
  return sites.find(site => site === asked) ?? '997'
}

/** Quem registra contagem: a mesma regra da API (Admin, Farmácia e Almoxarifado). */
export const canCount = (user: Session) => user.roles.some(r => ['Admin', 'Farmacia', 'Almoxarifado'].includes(r))

/** Contagem física de um produto: o saldo no sistema vai junto e a API recusa se ele mudou desde a consulta. */
export function CountForm({ site, row, saved }: { site: SupplySite; row: CountRow; saved: () => void }) {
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
  return <form onSubmit={submit} className="op-form"><div className="op-fields">
    <label>Contagem física de {row.name} no {site} ({row.unit})<Input type="number" min="0" step="0.001" required
      disabled={busy} value={value} onChange={e => { ticket.current = ''; setValue(e.target.value) }} /></label></div>
    <p className="stk-caption">Saldo no sistema: <Quantity value={row.balance} unit={row.unit} />.</p>
    <Button disabled={busy} variant="outline">{busy ? 'Registrando…' : 'Registrar contagem'}</Button>
    {error && <p role="alert">{error}</p>}</form>
}

export function StockErrors({ user }: { user: Session }) {
  const { search } = useLocation()
  const navigate = useNavigate()
  const [site, setSite] = useState<SupplySite>(() => initialSite(search))
  const [editing, setEditing] = useState(false)
  const [itemId, setItemId] = useState('')
  const [notice, setNotice] = useState('')
  const read = useCallback((signal: AbortSignal) => readCounts(site, signal), [site])
  const { data, loading, error, retry } = useServiceRead(read)
  const counted = data?.items.filter(row => row.checks > 0) ?? []
  const selected = data?.items.find(row => String(row.itemId) === itemId)
  const editable = canCount(user)
  function choose(value: SupplySite) {
    setSite(value)
    const params = new URLSearchParams(window.location.search)
    params.set('estoque', value)
    navigate({ search: params.toString() }, { replace: true })
  }
  return <>
    <section className="stk-panel"><div className="stk-panel-title"><h2>Acurácia por produto</h2>
      {editable && <Button aria-expanded={editing} aria-controls="op-count-form" disabled={!data}
        onClick={() => { setEditing(!editing); setItemId(''); setNotice('') }}>{editing ? 'Fechar cadastro' : 'Registrar contagem'}</Button>}</div>
      <p className="stk-caption">Acurácia é a porcentagem de contagens em que o saldo físico coincide com o registrado.
        {data && ` Contagens de ${date(data.from)} a ${date(data.today)}.`}</p>
      <div className="stk-tools"><StockSelect label="Estoque" value={site} onChange={value => { choose(value as SupplySite); setItemId(''); setNotice('') }}
        options={sites.map(value => ({ value, label: 'Estoque ' + value }))} /></div>
      {notice && <p role="status">{notice}</p>}
      {editing && data && <div id="op-count-form" className="op-form"><h3>Nova contagem</h3><div className="op-fields">
        <label>Produto<select aria-label="Produto" value={itemId} onChange={event => setItemId(event.target.value)}>
          <option value="">Selecione o produto</option>
          {data.items.map(row => <option key={row.itemId} value={row.itemId}>{row.name} · {row.code}</option>)}</select></label></div>
        {data.items.length === 0 && <p className="stk-caption">Nenhum produto com estoque padrão vinculado ao {site}. Vincule em Configurações → Estoques.</p>}
        {selected && <CountForm key={selected.itemId} site={site} row={selected}
          saved={() => { setEditing(false); setItemId(''); setNotice('Contagem registrada. Acurácia recalculada.'); retry() }} />}
      </div>}
      {loading ? <div role="status"><span className="sr-only">Recontando as contagens…</span><div className="stk-sk-table" aria-hidden="true">
        {[0, 1, 2, 3].map(i => <div key={i}><Skeleton /><Skeleton /><Skeleton /></div>)}</div></div> : error ? <><p role="alert">Falha ao consultar as contagens. {error}</p>
        <Button onClick={retry}>Tentar novamente</Button></> : counted.length ?
        <Table title="Acurácia por produto" columns={['Produto', 'Contagens', 'Com erro', 'Acurácia']} numeric={[1, 2, 3]}>{counted.map(row =>
          <tr key={row.itemId}><th scope="row"><ItemName name={row.name} code={row.code} /></th><td data-label="Contagens" className="numeric">{row.checks}</td>
            <td data-label="Com erro" className="numeric">{row.checks - row.matches}</td>
            <td data-label="Acurácia" className="numeric">{percent(100 * row.matches / row.checks)}</td></tr>)}</Table> :
        <p className="stk-empty">Nenhuma contagem registrada no estoque {site}{data ? ` desde ${date(data.from)}` : ''}.</p>}
    </section>
    <Unavailable title="Histórico de conferências">A consulta das contagens registradas, com data, saldo no sistema, quantidade física e observação, ainda está indisponível.</Unavailable>
  </>
}
