import { useCallback, useState } from 'react'
import type { Session, SupplySite } from '@/api/client'
import { readSupply } from '@/api/replenishment'
import { Button } from '@/components/ui/button'
import { Unavailable } from '@/components/shared/Unavailable'
import { StockSelect } from '@/features/stock/StockSelect'
import { ItemName, qty, Table } from '@/features/stock/presentation'
import { useServiceRead } from '@/lib/useServiceRead'
import { Skeleton } from '@/components/ui/skeleton'
import { canCount, CountForm } from './SupplyPanel'

const sites: SupplySite[] = ['997', '998', '1059']

export function StockErrors({ user }: { user: Session }) {
  const [site, setSite] = useState<SupplySite>('997')
  const [editing, setEditing] = useState(false)
  const [itemId, setItemId] = useState('')
  const [notice, setNotice] = useState('')
  const read = useCallback((signal: AbortSignal) => readSupply(site, signal), [site])
  const { data, loading, error, retry } = useServiceRead(read)
  const counted = data?.items.filter(row => row.checks > 0) ?? []
  const selected = data?.items.find(row => String(row.id) === itemId)
  const editable = canCount(user)
  return <>
    <section className="stk-panel"><div className="stk-panel-title"><h2>Acurácia por produto</h2>
      {editable && <Button aria-expanded={editing} aria-controls="op-count-form" disabled={!data}
        onClick={() => { setEditing(!editing); setItemId(''); setNotice('') }}>{editing ? 'Fechar cadastro' : 'Registrar contagem'}</Button>}</div>
      <p className="stk-caption">Acurácia é a porcentagem de contagens em que o saldo físico coincide com o registrado.</p>
      <div className="stk-tools"><StockSelect label="Estoque" value={site} onChange={value => { setSite(value as SupplySite); setItemId(''); setNotice('') }}
        options={sites.map(value => ({ value, label: 'Estoque ' + value }))} /></div>
      {notice && <p role="status">{notice}</p>}
      {editing && data && <div id="op-count-form" className="op-form"><h3>Nova contagem</h3><div className="op-fields">
        <label>Produto<select aria-label="Produto" value={itemId} onChange={event => setItemId(event.target.value)}>
          <option value="">Selecione o produto</option>
          {data.items.map(row => <option key={row.id} value={row.id}>{row.name} · {row.code}</option>)}</select></label></div>
        {selected && <CountForm key={selected.id} site={site} row={selected}
          saved={() => { setEditing(false); setItemId(''); setNotice('Contagem registrada. Acurácia recalculada.'); retry() }} />}
      </div>}
      {loading ? <div role="status"><span className="sr-only">Recontando as contagens…</span><div className="stk-sk-table" aria-hidden="true">
        {[0, 1, 2, 3].map(i => <div key={i}><Skeleton /><Skeleton /><Skeleton /></div>)}</div></div> : error ? <><p role="alert">Falha ao consultar as contagens. {error}</p>
        <Button onClick={retry}>Tentar novamente</Button></> : counted.length ?
        <Table title="Acurácia por produto" columns={['Produto', 'Contagens', 'Com erro', 'Acurácia']}>{counted.map(row =>
          <tr key={row.id}><th scope="row"><ItemName name={row.name} code={row.code} /></th><td data-label="Contagens">{row.checks}</td>
            <td data-label="Com erro">{row.accuracy == null ? '—' : row.checks - Math.round(row.accuracy * row.checks / 100)}</td>
            <td data-label="Acurácia">{row.accuracy == null ? 'Sem contagens' : qty(row.accuracy) + '%'}</td></tr>)}</Table> :
        <p className="stk-empty">Nenhuma contagem registrada no estoque {site}.</p>}
    </section>
    <Unavailable title="Histórico de conferências">A consulta das contagens registradas, com data, saldo no sistema, quantidade física e observação, ainda está indisponível.</Unavailable>
  </>
}
