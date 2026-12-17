import { useCallback, useRef, useState, type FormEvent } from 'react'
import { Link } from 'react-router-dom'
import { Boxes, TriangleAlert } from 'lucide-react'
import { type Session, type SupplySite } from '@/api/client'
import { readSupply, saveCount, type SupplyRow } from '@/api/replenishment'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { date, expiry, ItemName, qty, Table } from '@/features/stock/presentation'
import { useServiceRead } from '@/lib/useServiceRead'
import { Skeleton } from '@/components/ui/skeleton'
import './operations.css'

export function CountForm({ site, row, saved }: { site: SupplySite; row: SupplyRow; saved: () => void }) {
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
      await saveCount(site, { id: ticket.current, itemId: row.id, expected: row.balance, counted: Number(value), unit: row.unit })
      saved()
    } catch (e) { setError(e instanceof Error ? e.message : 'A contagem não foi registrada. Confere a conexão e registra de novo.') }
    finally { setBusy(false) }
  }
  return <form onSubmit={submit} className="op-form"><div className="op-fields">
    <label>Contagem física de {row.name} no {site} ({row.unit})<Input type="number" min="0" step="0.001" required
      disabled={busy} value={value} onChange={e => { ticket.current = ''; setValue(e.target.value) }} /></label></div>
    <p className="stk-caption">Saldo no sistema: {qty(row.balance, row.unit)}.</p>
    <Button disabled={busy} variant="outline">{busy ? 'Registrando…' : 'Registrar contagem'}</Button>
    {error && <p role="alert">{error}</p>}</form>
}

function SupplyRows({ rows, site, editable, saved }: { rows: SupplyRow[]; site: SupplySite; editable: boolean; saved: () => void }) {
  const [search, setSearch] = useState('')
  const [filter, setFilter] = useState('all')
  const [limit, setLimit] = useState(40)
  const visible = rows.filter(r => (r.code + ' ' + r.name).toLocaleLowerCase('pt-BR').includes(search.trim().toLocaleLowerCase('pt-BR')) &&
    (filter === 'all' || (filter === 'warnings' ? r.warnings.length > 0 : (r.need ?? 0) > 0)))
  return <section className="stk-panel"><div className="stk-panel-title"><h2>{site === '1059' ? 'Abastecimento semanal' : 'Transferências do 1059'}</h2>
    <span>{visible.length} de {rows.length} produtos</span></div>
    <div className="op-fields supply-filters"><label>Buscar produto<Input type="search" value={search} placeholder="Nome ou código"
      onChange={e => { setSearch(e.target.value); setLimit(40) }} /></label>
      <label>Mostrar<select aria-label="Mostrar" value={filter} onChange={e => { setFilter(e.target.value); setLimit(40) }}>
        <option value="all">Todos os produtos</option><option value="needed">Com necessidade</option><option value="warnings">Com avisos</option></select></label></div>
    {visible.length === 0 ? <p role="status">{rows.length ? 'Nenhum produto com esses filtros. Tira algum e tenta de novo.' :
      'Nenhum produto vinculado a este estoque. Vincule em Configurações → Produtos.'}</p> :
    <Table title={'Reposição do estoque ' + site} columns={['Produto', 'Saldo utilizável', 'Consumo médio/dia', 'Necessidade', 'Sugestão', 'Separação e conferência']}>
      {visible.slice(0,limit).map(r => <tr key={r.id}><th scope="row"><ItemName name={r.name} code={r.code} />
        {(site === '1059' || r.defaultStock !== site) && <small className="stk-code">Estoque padrão {r.defaultStock}{r.stocks.length > 1 ? ' · também em ' + r.stocks.filter(c => c !== r.defaultStock).join(', ') : ''}</small>}</th>
        <td data-label="Saldo utilizável">{qty(r.usable, r.unit)}</td>
        <td data-label="Consumo médio/dia">{qty(r.daily, r.unit)}{r.through && <small className="stk-code">{r.recordedDays} dias · até {date(r.through)}</small>}</td>
        <td data-label="Necessidade">{qty(r.need, r.unit)}</td>
        <td data-label="Sugestão">{r.suggested == null ? '—' : qty(r.suggested, r.unit)}<small className="stk-code">{r.status}</small></td>
        <td data-label="Separação e conferência">
          {r.transferLots.map(l => <div key={l.batch}><strong>{l.batch}</strong> · {qty(l.quantity, r.unit)}<small className="stk-code">Validade {expiry(l.expiry)}</small></div>)}
          <details><summary>{r.warnings.length ? r.warnings.length + (r.warnings.length === 1 ? ' aviso' : ' avisos') : 'Conferir produto'}</summary>
            <p>Primeiro lote para dispensação no {site}: {r.dispenseFirst ? r.dispenseFirst.batch + ' · ' + expiry(r.dispenseFirst.expiry) : 'indisponível'}.</p>
            <p>Acurácia: {r.accuracy == null ? 'sem contagens' : qty(r.accuracy) + '% (' + r.checks + (r.checks === 1 ? ' contagem)' : ' contagens)')}.</p>
            {r.warnings.map((w, i) => <p key={i}><strong>{w.kind} · {w.stock}</strong><br />{w.message}</p>)}
            {editable && <CountForm site={site} row={r} saved={saved} />}
          </details></td></tr>)}</Table>}
    {visible.length > limit && <Button variant="outline" onClick={() => setLimit(limit + 40)}>Mostrar mais produtos</Button>}
  </section>
}

function SupplySummary({ rows, site }: { rows: SupplyRow[]; site: SupplySite }) {
  const measured = rows.filter(row => row.need != null)
  const supplied = measured.filter(row => row.need === 0).length
  const percent = measured.length ? Math.round(100 * supplied / measured.length) : null
  const warned = rows.filter(row => row.warnings.length).length
  return <div className="op-supply">
    <section className="stk-panel"><div className="op-supply-title"><Boxes aria-hidden="true" size={19} /><h2>Abastecimento do {site}</h2></div>
      {percent === null ? <p className="op-unavailable">Sem produtos avaliáveis</p> : <><strong className="op-percent">{percent}%</strong>
        <progress max={100} value={percent} aria-label={'Nível de abastecimento do estoque ' + site} />
        <p className="stk-caption">{supplied} de {measured.length} {measured.length === 1 ? 'produto avaliado' : 'produtos avaliados'} sem necessidade de reposição.</p></>}
    </section>
    <section className="stk-panel"><div className="op-supply-title"><TriangleAlert aria-hidden="true" size={19} /><h2>Produtos com avisos</h2></div>
      <strong className="op-percent">{warned}</strong>
      <p className="stk-caption">de {rows.length} {rows.length === 1 ? 'produto vinculado' : 'produtos vinculados'}. Confira os avisos na coluna de separação.</p>
    </section>
  </div>
}

export const canCount = (user: Session) => user.roles.some(r => ['Admin','Farmacia','Almoxarifado'].includes(r))

export default function SupplyPanel({ user }: { user: Session }) {
  const [site, setSite] = useState<SupplySite>('997')
  const [notice, setNotice] = useState('')
  const read = useCallback((signal: AbortSignal) => readSupply(site, signal), [site])
  const { data, loading, error, retry } = useServiceRead(read)
  return <div className="op-page"><section className="stk-panel"><div className="stk-panel-title">
    <h2>Planejamento de reposição</h2><Link to="/Configuracoes">Configurar estoque padrão</Link></div>
    <div className="stk-tools"><label className="supply-site">Estoque <select aria-label="Estoque" value={site} onChange={e => { setSite(e.target.value as SupplySite); setNotice('') }}>
      <option value="997">997</option><option value="998">998</option><option value="1059">1059</option></select></label>
      <Button disabled={loading} variant="outline" onClick={retry}>Atualizar consulta</Button></div>
    <p className="stk-caption">{site === '1059' ? 'Previsão para sete dias. Considera o consumo dos produtos vinculados aos três estoques e os lotes disponíveis até cada dia.' :
      'Necessidade para um dia de consumo no estoque padrão. Os lotes do 1059 são sugeridos por ordem de vencimento.'}</p>
    {data && <p className="stk-caption">Consumo de {date(data.from)} a {date(data.today)} · {data.stockUpdated ?
      'Espelho de ' + new Date(data.stockUpdated).toLocaleDateString('pt-BR', { timeZone: 'America/Sao_Paulo' }) : 'Espelho indisponível'}</p>}
  </section>
    {notice && <p role="status">{notice}</p>}
    {data && <SupplySummary rows={data.items} site={site} />}
    {loading ? <section className="stk-panel" role="status"><span className="sr-only">Vendo o que a enfermagem vai pedir amanhã…</span>
      <Skeleton className="stk-sk-title" /><div className="stk-sk-table" aria-hidden="true">
        {[0,1,2,3].map(i => <div key={i}><Skeleton /><Skeleton /><Skeleton /></div>)}</div></section> : error ? <section className="stk-panel"><p role="alert">{error}</p>
      <Button onClick={retry}>Tentar novamente</Button></section> : data && <SupplyRows key={site} rows={data.items} site={site}
      editable={canCount(user)}
      saved={() => { setNotice('Contagem registrada. Acurácia atualizada.'); retry() }} />}
  </div>
}
