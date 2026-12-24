import { useState } from 'react'
import { Dialog } from 'radix-ui'
import { TriangleAlert } from 'lucide-react'
import { useLocation } from 'react-router-dom'
import { loadSites, roleLabel, suggestionLabel, type Sites, type StockSite } from '@/api/productSettings'
import { SectionPanel } from '@/components/fiora/shared'
import { Alert, AlertDescription, AlertTitle } from '@/components/ui/alert'
import { Button } from '@/components/ui/button'
import { StockSelect } from '@/features/stock/StockSelect'
import { count, plural } from '@/lib/format'
import { useReload } from '@/lib/useReload'
import { CatalogChip } from './CatalogParts'
import { SettingsLoading } from './SettingsLoading'
import { StockEditor } from './StockSheet'
import { EditSheet, matches, SearchField } from './SettingsParts'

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
  const current = sites.find(s => s.id === open)
  return <SectionPanel title="Estoques" description="Só o saldo dos estoques com Sim conta no pedido de compras e na Visão geral.">
    <div className="cat-toolbar"><SearchField label="Buscar estoque por nome ou código" value={query} change={setQuery} />
      <StockSelect label="Mostrar estoques" value={filter} onChange={setFilter} options={stockFilters} /></div>
    {pending.length > 0 && <Alert className="cfg-alert cfg-stores-alert"><TriangleAlert aria-hidden="true" />
      <AlertTitle>{plural(pending.length, 'estoque pendente', 'estoques pendentes')}</AlertTitle>
      <AlertDescription>Saldo pendente fica fora do pedido. Abra cada um e responda Sim ou Não.
        {filter !== 'pending' && <> <button type="button" className="cfg-text-button" onClick={() => setFilter('pending')}>Mostrar pendentes</button></>}</AlertDescription>
    </Alert>}
    {records.length > 0 && <div className="cat-scroll" role="region" aria-label="Estoques" tabIndex={0}><table className="data-table cat-table cat-stocks"><caption className="sr-only">Estoques</caption>
      <thead><tr><th scope="col">Estoque</th><th scope="col">Entra no pedido de compras?</th><th scope="col" className="numeric">Produtos vinculados</th><th scope="col" className="numeric">Com saldo</th><th scope="col"><span className="sr-only">Ação</span></th></tr></thead>
      <tbody>{records.map(s => <tr key={s.id}><th scope="row" className="cat-name">{s.name}<small>{s.code}</small></th>
        <td data-label="Entra no pedido?">{s.purchaseRole == null ? <CatalogChip suggested={s.suggestedRole != null}>{s.suggestedRole != null ? suggestionLabel(s.suggestedRole) : 'Pendente'}</CatalogChip> : roleLabel(s.purchaseRole)}
          {s.purchaseRole == null && s.suggestedRole != null && <small>Pendente de resposta</small>}</td>
        <td data-label="Vinculados" className="numeric">{count(s.linked)}{s.purchaseRole === 0 && s.sectorOrders > 0 && <small>{count(s.sectorOrders)} do setor</small>}</td>
        <td data-label="Com saldo" className="numeric">{count(s.products)}</td>
        <td className="cat-go"><Button variant="ghost" size="sm" aria-haspopup="dialog" data-stock={s.id} onClick={() => toggle(s.id, true)}>{editable ? 'Editar' : 'Consultar'}<span className="sr-only"> {s.name}</span></Button></td></tr>)}</tbody></table></div>}
    {!records.length && (sites.length ? <div className="cat-empty"><p>Nada com esse nome. Confere o código, que zero à esquerda conta.</p><Button variant="outline" size="sm" onClick={() => { setQuery(''); setFilter('all') }}>Limpar busca</Button></div> : <p className="cat-empty">Nenhum estoque cadastrado.</p>)}
    <p className="cat-total" role="status">{plural(records.length, 'estoque', 'estoques')}.</p>
    <Dialog.Root open={!!current} onOpenChange={value => { if (!value && current) toggle(current.id, false) }}>
      {current && <EditSheet name={current.name} detail={`Estoque · ${current.code}`} onClosed={() => document.querySelector<HTMLElement>(`[data-stock="${current.id}"]`)?.focus()}><StockEditor site={current} editable={editable} changed={changed} /></EditSheet>}
    </Dialog.Root>
  </SectionPanel>
}

export function StockSettings() {
  const { value, error, retry, reload } = useReload(loadSites)
  if (value) return <Stores data={value} reload={reload} />
  return error ? <SectionPanel title="Estoques"><div className="cat-empty" role="alert"><p>Os estoques não carregaram. {error}</p><Button variant="outline" onClick={retry}>Tentar de novo</Button></div></SectionPanel>
    : <SettingsLoading kind="catalog" />
}
