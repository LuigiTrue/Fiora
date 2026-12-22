import { useState } from 'react'
import { TriangleAlert } from 'lucide-react'
import { useLocation } from 'react-router-dom'
import { loadSites, roleLabel, suggestionLabel, type Sites, type StockSite } from '@/api/productSettings'
import { Alert, AlertDescription, AlertTitle } from '@/components/ui/alert'
import { Button } from '@/components/ui/button'
import { StockSelect } from '@/features/stock/StockSelect'
import { plural } from '@/lib/format'
import { useReload } from '@/lib/useReload'
import { SettingsLoading } from './SettingsLoading'
import { StockEditor } from './StockSheet'
import { Entry, matches, SearchField } from './SettingsParts'

const stockFilters = [
  { value: 'all', label: 'Todos os estoques' }, { value: 'pending', label: 'Pendentes' },
  { value: 'included', label: 'No pedido de compras' }, { value: 'out', label: 'Fora do pedido' },
]
const showStock = (filter: string, s: StockSite) => filter === 'all' || (filter === 'pending' ? s.purchaseRole == null
  : filter === 'included' ? s.purchaseRole === 0 : s.purchaseRole != null && s.purchaseRole !== 0)

function Stores({ data: { sites, editable }, reload }: { data: Sites; reload: () => Promise<void> }) {
  const [query, setQuery] = useState('')
  const [filter, setFilter] = useState('all')
  // ?estoque=1055 abre o estoque pedido, como no atalho da aba Pedido dos setores do pedido de compras.
  const asked = new URLSearchParams(useLocation().search).get('estoque')
  const [open, setOpen] = useState(() => sites.find(s => s.code === asked)?.id)
  const [dirty, setDirty] = useState(false)
  const pending = sites.filter(s => s.purchaseRole == null)
  const records = sites.filter(s => matches(query, s.name, s.code) && showStock(filter, s))
  function changed(now: boolean) {
    if (now) void reload()
    else setDirty(true)
  }
  function toggle(id: number, value: boolean) {
    setOpen(value ? id : undefined)
    if (!value && dirty) { setDirty(false); void reload() }
  }
  return <section className="cfg-panel cfg-stores"><header className="cfg-table-head"><div><h2>Cadastro de estoques</h2>
    <p className="cfg-meta" role="status">{plural(records.length, 'estoque', 'estoques')} · {plural(pending.length, 'pendente', 'pendentes')}</p>
    <p className="cfg-meta">Só o saldo dos estoques com <strong>Sim</strong> conta no pedido de compras e na Visão geral.</p></div>
    <div className="cfg-filters"><SearchField label="Buscar estoque por nome ou código" value={query} change={setQuery} />
      <StockSelect label="Mostrar estoques" value={filter} onChange={setFilter} options={stockFilters} /></div></header>
    {pending.length > 0 && <Alert className="cfg-alert cfg-stores-alert"><TriangleAlert aria-hidden="true" />
      <AlertTitle>{plural(pending.length, 'estoque pendente', 'estoques pendentes')}</AlertTitle>
      <AlertDescription>Saldo pendente fica fora do pedido. Abra cada um e responda Sim ou Não.
        {filter !== 'pending' && <> <button type="button" className="cfg-text-button" onClick={() => setFilter('pending')}>Mostrar pendentes</button></>}</AlertDescription>
    </Alert>}
    <div className="cfg-columns" aria-hidden="true"><span>Estoque</span><span>Pedido de compras</span><span>Produtos vinculados</span><span /></div>
    <ul className="cfg-list">{records.map(s => <Entry key={s.id} name={s.name} code={s.code} description="Estoque"
      open={open === s.id} onOpenChange={value => toggle(s.id, value)}
      details={<><span className="cfg-role"><span className={s.purchaseRole === 0 ? 'cfg-class' : undefined}>{roleLabel(s.purchaseRole)}</span>
        {s.purchaseRole == null && s.suggestedRole != null && <small>Sugestão: {suggestionLabel(s.suggestedRole)}</small>}</span>
        <span className="cfg-linked">{s.linked === 0 ? 'Nenhum' : s.linked}{s.purchaseRole === 0 && s.sectorOrders > 0 && <small> · {s.sectorOrders} do setor</small>}
          <small className="cfg-balance">{s.products} com saldo</small></span></>}>
      {() => <StockEditor site={s} editable={editable} changed={changed} />}
    </Entry>)}</ul>
    {!records.length && <p className="cfg-empty">{sites.length ? <>Nada com esse nome. Confere o código, que zero à esquerda conta. <button type="button" onClick={() => { setQuery(''); setFilter('all') }}>Limpar busca</button></> : 'Nenhum estoque cadastrado.'}</p>}
  </section>
}

export function StockSettings() {
  const { value, error, retry, reload } = useReload(loadSites)
  if (value) return <Stores data={value} reload={reload} />
  return error ? <section className="stk-panel"><p role="alert">Os estoques não carregaram. {error}</p><Button variant="outline" onClick={retry}>Tentar de novo</Button></section>
    : <SettingsLoading kind="catalog" />
}
