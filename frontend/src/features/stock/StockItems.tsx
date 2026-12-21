import { useEffect, useRef, useState } from 'react'
import { Quantity } from '@/components/shared/Quantity'
import { PageTabList } from '@/components/ui/PageTabList'
import { PendingProducts } from '@/features/invoices/PendingProducts'
import { Dialog, Tabs } from 'radix-ui'
import { Banknote, Box, CircleAlert, ArrowDownUp, ChevronRight, Layers3, ListRestart, Search, X } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { usePreviewLoading } from '@/lib/usePreviewLoading'
import { StockLoading } from './StockLoading'
import { StockSelect } from './StockSelect'
import { useNotifications } from '@/components/layout/Notifications'
import { itemsDemo } from './demo'
import { brl, categoryNames, date, ItemName, Metric, noExpiry, period, qty, StockReference } from './presentation'
import type { ProductStock, StockItemsData } from './contracts'

function ItemSheet({ product, data }: { product: ProductStock; data: StockItemsData }) {
  return <Dialog.Root><Dialog.Trigger asChild><Button className="stk-arrow" variant="outline" size="icon" aria-label={'Abrir detalhes de ' + product.name}><ChevronRight size={18} /></Button></Dialog.Trigger>
    <Dialog.Portal><Dialog.Overlay className="stk-overlay" /><Dialog.Content className="stk-sheet">
      <ItemDetails product={product} data={data} />
    </Dialog.Content></Dialog.Portal></Dialog.Root>
}

function ItemDetails({ product, data }: { product: ProductStock; data: StockItemsData }) {
  const { loading } = usePreviewLoading()
  const { lines, histories, locations, reference } = data
  const line = lines.find(l => l.code === product.code)
  const consumption = histories.find(h => h.item.code === product.code)?.item
  return <>
      <div className="stk-sheet-head"><span><Layers3 size={16} aria-hidden="true" /> {loading ? 'Detalhes do produto' : product.code}</span>
        <Dialog.Close asChild><Button variant="outline" size="icon" aria-label="Fechar detalhes"><X size={18} /></Button></Dialog.Close></div>
      <Dialog.Title className={loading ? 'sr-only' : undefined}>{product.name}</Dialog.Title><Dialog.Description className={loading ? 'sr-only' : undefined}>{categoryNames[product.itemType] ?? 'Outros'} · Unidade: {product.unit}</Dialog.Description>
      {loading ? <StockLoading section="sheet" /> : <>
      <div className="stk-metrics"><Metric label="Saldo em estoque" value={qty(product.totalStock,product.unit)} />
        <Metric label="Valor do saldo" value={line ? brl(line.value) : 'Sem avaliação'} /></div>
      <h3>Posição e consumo</h3>
      <dl className="stk-facts">
        <div><dt>Preço unitário do estoque</dt><dd>{brl(line?.unitPrice)}</dd></div>
        <div><dt>Limites mínimo / máximo</dt><dd>{qty(line?.minimum)} / <Quantity value={line?.maximum} unit={product.unit} /></dd></div>
        <div><dt>Consumo em {period(reference)}</dt><dd><Quantity value={consumption?.quantity} unit={product.unit} /></dd></div>
        <div><dt>Consumo médio diário</dt><dd><Quantity value={consumption?.average} unit={product.unit + '/dia'} /></dd></div>
        <div><dt>Cobertura do consumo</dt><dd>{consumption ? qty(consumption.days, 'dias') + (consumption.complete ? ' · Completa' : ' · Parcial') : 'Sem registro'}</dd></div>
      </dl>
      <h3>Lotes e vencimentos</h3>
      {product.batches.length ? product.batches.map(b => <section key={b.batch + b.validity} className="stk-lot">
        <header><strong>{b.batch}</strong><strong><Quantity value={b.locations.reduce((n, l) => n + l.quantity, 0)} unit={product.unit} /></strong></header>
        <p>{noExpiry(b.validity) ? 'Sem validade' : b.validity ? 'Validade em ' + date(b.validity) : 'Validade não informada'}</p>
        <dl>{b.locations.map(l => <div key={l.locationId}><dt>{locations[l.locationId] ?? l.locationId}</dt><dd><Quantity value={l.quantity} unit={product.unit} /></dd></div>)}</dl>
      </section>) : <p>Nenhum lote registrado. Ou acabou, ou alguém dispensou sem lançar.</p>}
    </>}
  </>
}

const normalize = (s: string) => s.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLocaleLowerCase('pt-BR')
function Position({ data = itemsDemo }: { data?: StockItemsData }) {
  const { products, lines, locations, reference } = data
  const [query,setQuery] = useState('')
  const [location,setLocation] = useState('')
  const [asc,setAsc] = useState(true)
  const { loading, reload } = usePreviewLoading()
  const { notify } = useNotifications()
  const reloadButton = useRef<HTMLButtonElement>(null)
  const manualReload = useRef(false)
  useEffect(() => {
    if (loading || !manualReload.current) return
    manualReload.current = false
    notify('Prévia da posição de estoque recarregada.')
    if (document.activeElement === document.body) reloadButton.current?.focus()
  }, [loading, notify])
  if (loading) return <div className="stk-page stk-items"><StockLoading section="items" /></div>
  const term = normalize(query.trim())
  const valued = lines.filter(line => line.value != null)
  const missingValue = products.length - valued.length
  const rows = products.filter(p => normalize([p.name,p.code,...p.batches.map(b => b.batch)].join(' ')).includes(term) &&
    (!location || p.batches.some(b => b.locations.some(l => l.locationId === location))))
    .sort((a,b) => a.name.localeCompare(b.name,'pt-BR') * (asc ? 1 : -1))
  return <div className="stk-page stk-items">
    <div className="stk-metrics"><Metric icon={Banknote} label="Valor conhecido em estoque" value={valued.length ? brl(valued.reduce((sum,l) => sum + (l.value ?? 0),0)) : 'Sem avaliação'} detail={missingValue ? missingValue + (missingValue === 1 ? ' item sem avaliação' : ' itens sem avaliação') : undefined} />
      <Metric icon={Box} label="Produtos no espelho" value={products.length} />
      <Metric icon={CircleAlert} label="Itens em ruptura" value={lines.filter(l => l.status === 'Ruptura').length} /></div>
    <section className="stk-panel"><div className="stk-panel-title"><h2>Posição por produto</h2><span role="status">{rows.length + (rows.length === 1 ? ' item' : ' itens')}</span></div>
      <div className="stk-tools"><label className="stk-search"><Search size={17} aria-hidden="true" /><Input aria-label="Buscar produto, código ou lote" placeholder="Buscar produto, código ou lote" value={query} onChange={e => setQuery(e.target.value)} /></label>
        <StockSelect label="Local com saldo registrado" value={location} onChange={setLocation} options={[
          { value: '', label: 'Todos os locais' }, ...Object.entries(locations).map(([value,label]) => ({ value,label })),
        ]} />
        {import.meta.env.DEV && <Button ref={reloadButton} variant="outline" onClick={() => { manualReload.current = true; reload() }}><ListRestart size={16} />Simular carga</Button>}</div>
      <div className="stk-scroll" aria-busy={loading} role="region" aria-label="Grade de itens em estoque" tabIndex={0}>
        <table className="stk-table"><caption className="sr-only">Posição total por produto, considerando todos os locais</caption><thead><tr>
          <th aria-sort={asc ? 'ascending' : 'descending'}><button className="stk-sort" onClick={() => setAsc(!asc)}>Produto <ArrowDownUp size={14} /></button></th>
          <th>Saldo total</th><th>Valor do saldo</th><th>Situação</th><th><span className="sr-only">Detalhes</span></th>
        </tr></thead><tbody>{rows.map(p => {
          const line = lines.find(l => l.code === p.code)
          return <tr key={p.code}><th scope="row"><ItemName name={p.name} code={p.code} link={false} /></th><td data-label="Saldo total"><Quantity value={p.totalStock} unit={p.unit} /></td><td data-label="Valor">{line ? brl(line.value) : 'Sem avaliação'}</td>
            <td><span className="stk-tag" data-alert={line?.status === 'Reposição' || line?.status === 'Ruptura'}>{line?.status ?? 'Sem avaliação'}</span></td><td><ItemSheet data={data} product={p} /></td></tr>
        })}</tbody></table></div>
      {!rows.length && <p className="stk-empty">Procuramos em todas as prateleiras e nada. <button onClick={() => { setQuery(''); setLocation('') }}>Limpar filtros</button></p>}
    </section>
    <StockReference reference={reference} />
  </div>
}

const stockTabs = [
  { id: 'position', label: 'Posição de estoque' },
  { id: 'pending', label: 'Produtos não lançados no sistema' },
]

export default function StockItems({ username }: { username: string }) {
  return <Tabs.Root defaultValue="position" className="nf-stock-tabs">
    <PageTabList label="Itens em estoque" tabs={stockTabs} />
    <Tabs.Content value="position"><Position /></Tabs.Content>
    <Tabs.Content className="stk-page" value="pending"><PendingProducts username={username} /></Tabs.Content>
  </Tabs.Root>
}
