import { useId, useState } from 'react'
import { TriangleAlert } from 'lucide-react'
import { Link, useLocation } from 'react-router-dom'
import { Quantity } from '@/components/shared/Quantity'
import { loadProductSettings, roleLabel, suggestionLabel, type Catalog, type Product, type StockSite } from '@/api/productSettings'
import { Alert, AlertDescription, AlertTitle } from '@/components/ui/alert'
import { Button } from '@/components/ui/button'
import { useNotifications } from '@/components/layout/Notifications'
import { StockSelect } from '@/features/stock/StockSelect'
import { productHref } from '@/modules'
import { brl } from '@/features/stock/presentation'
import { useServiceRead } from '@/lib/useServiceRead'
import { RuleForm } from './ProductRuleForm'
import { SettingsLoading } from './SettingsLoading'
import { StockEditor } from './StockSheet'
import { Entry, matches, SearchField } from './SettingsParts'

function ProductEditor({ product, catalog, saved }: { product: Product; catalog: Catalog; saved: () => Promise<void> }) {
  const [busy, setBusy] = useState(false)
  const title = useId()
  const count = product.issues.length
  return <>
    <p className="cfg-meta">Saldo atual · <Quantity value={product.balance} unit={product.unit} /> · {brl(product.stockValue)}</p>
    {count > 0 && <Alert className="cfg-alert" role="group" aria-labelledby={title}><TriangleAlert aria-hidden="true" />
      <AlertTitle id={title}>{count === 1 ? '1 alerta para revisar' : `${count} alertas para revisar`}</AlertTitle>
      <AlertDescription><ul className="cfg-issues">{product.issues.map(issue => <li key={issue}>{issue}</li>)}</ul></AlertDescription>
    </Alert>}
    <RuleForm key={product.settings.version} product={product} catalog={catalog} saved={saved} busy={busy} setBusy={setBusy} />
    <fieldset className="cfg-form" disabled><legend>Classificação e vínculos</legend>
      <p className="cfg-meta">A família (mestre e filhos) fica na <Link className="item-link" to={productHref(product.code)}>ficha do produto</Link>, aba Família, e a criticidade XYZ na Análise de estoque. O tipo usado na reposição (medicamento, soro ou material) fica na aba Tipos de produto. Meta de acurácia e inclusão no pedido de compras ainda estão indisponíveis: o serviço de configurações não guarda essas regras.</p>
    </fieldset>
  </>
}

const others = (p: Product) => (p.settings.stocks ?? []).filter(code => code !== p.settings.defaultStock).length

function Products({ catalog, reload }: { catalog: Catalog; reload: () => Promise<void> }) {
  const [query, setQuery] = useState('')
  const [filter, setFilter] = useState('all')
  const [open, setOpen] = useState<number>()
  const { notify } = useNotifications()
  const records = catalog.products.filter(p => matches(query, p.name, p.code) && (filter === 'all' || p.issues.length > 0))
  const flagged = catalog.products.filter(p => p.issues.length).length
  return <section className="cfg-panel cfg-products"><header className="cfg-table-head"><div><h2>Catálogo de produtos</h2>
    <p className="cfg-meta" role="status">{records.length} {records.length === 1 ? 'produto' : 'produtos'} · {flagged} para revisão</p></div>
    <div className="cfg-filters"><SearchField label="Buscar produto por nome ou código" value={query} change={setQuery} />
      <StockSelect label="Mostrar produtos" value={filter} onChange={setFilter}
        options={[{ value: 'all', label: 'Todos os produtos' }, { value: 'issues', label: 'Para revisão' }]} /></div></header>
    <div className="cfg-columns" aria-hidden="true"><span>Produto</span><span>Estoque padrão</span><span>Estoque mínimo</span><span /></div>
    <ul className="cfg-list">{records.map(p => <Entry key={p.id} name={p.name} code={p.code} description="Produto"
      open={open === p.id} onOpenChange={value => setOpen(value ? p.id : undefined)}
      details={<><span className="cfg-class">{p.settings.defaultStock ?? 'Sem vínculo'}{others(p) > 0 && <small> +{others(p)} {others(p) === 1 ? 'estoque' : 'estoques'}</small>}{p.issues.length > 0 && <small> · {p.issues.length} {p.issues.length === 1 ? 'alerta' : 'alertas'}</small>}</span>
        <span className="cfg-min">{p.settings.minimum == null ? 'Sem mínimo' : <Quantity value={p.settings.minimum} unit={p.settings.targetUnit ?? p.unit} />}</span></>}>
      {() => <ProductEditor product={p} catalog={catalog} saved={async () => {
        setOpen(undefined)
        notify('Configuração do produto salva.')
        await reload()
      }} />}
    </Entry>)}</ul>
    {!records.length && <p className="cfg-empty">{catalog.products.length ? <>Nada com esse nome. Confere o código, que zero à esquerda conta. <button onClick={() => { setQuery(''); setFilter('all') }}>Limpar busca</button></> :
      'O catálogo está vazio. Exporte o espelho de estoque para carregar os produtos.'}</p>}
  </section>
}

const stockFilters = [
  { value: 'all', label: 'Todos os estoques' }, { value: 'pending', label: 'Pendentes' },
  { value: 'included', label: 'No pedido de compras' }, { value: 'out', label: 'Fora do pedido' },
]
const showStock = (filter: string, s: StockSite) => filter === 'all' || (filter === 'pending' ? s.purchaseRole == null
  : filter === 'included' ? s.purchaseRole === 0 : s.purchaseRole != null && s.purchaseRole !== 0)

function Stores({ catalog, reload }: { catalog: Catalog; reload: () => Promise<void> }) {
  const [query, setQuery] = useState('')
  const [filter, setFilter] = useState('all')
  // ?estoque=1055 abre o estoque pedido, como no atalho da aba Pedido dos setores do pedido de compras.
  const asked = new URLSearchParams(useLocation().search).get('estoque')
  const [open, setOpen] = useState(() => catalog.locations.find(s => s.code === asked)?.id)
  const [dirty, setDirty] = useState(false)
  const pending = catalog.locations.filter(s => s.purchaseRole == null)
  const records = catalog.locations.filter(s => matches(query, s.name, s.code) && showStock(filter, s))
  function changed(now: boolean) {
    if (now) void reload()
    else setDirty(true)
  }
  function toggle(id: number, value: boolean) {
    setOpen(value ? id : undefined)
    if (!value && dirty) { setDirty(false); void reload() }
  }
  return <section className="cfg-panel cfg-stores"><header className="cfg-table-head"><div><h2>Cadastro de estoques</h2>
    <p className="cfg-meta" role="status">{records.length} {records.length === 1 ? 'estoque' : 'estoques'} · {pending.length} {pending.length === 1 ? 'pendente' : 'pendentes'}</p>
    <p className="cfg-meta">Cada estoque tem nome, produtos vinculados e a escolha de entrar ou não no pedido de compras. Só o saldo dos estoques com <strong>Sim</strong> conta no pedido e no Início.</p></div>
    <div className="cfg-filters"><SearchField label="Buscar estoque por nome ou código" value={query} change={setQuery} />
      <StockSelect label="Mostrar estoques" value={filter} onChange={setFilter} options={stockFilters} /></div></header>
    {pending.length > 0 && <Alert className="cfg-alert cfg-stores-alert"><TriangleAlert aria-hidden="true" />
      <AlertTitle>{pending.length === 1 ? '1 estoque pendente' : `${pending.length} estoques pendentes`}</AlertTitle>
      <AlertDescription>O saldo de estoque pendente fica fora do pedido de compras e do Início. Abra cada um e responda se ele entra no pedido.
        {filter !== 'pending' && <> <button type="button" className="cfg-text-button" onClick={() => setFilter('pending')}>Mostrar pendentes</button></>}</AlertDescription>
    </Alert>}
    <div className="cfg-columns" aria-hidden="true"><span>Estoque</span><span>Pedido de compras</span><span>Produtos vinculados</span><span /></div>
    <ul className="cfg-list">{records.map(s => <Entry key={s.id} name={s.name} code={s.code} description="Estoque"
      open={open === s.id} onOpenChange={value => toggle(s.id, value)}
      details={<><span className="cfg-role"><span className={s.purchaseRole === 0 ? 'cfg-class' : undefined}>{roleLabel(s.purchaseRole)}</span>
        {s.purchaseRole == null && s.suggestedRole != null && <small>Sugestão: {suggestionLabel(s.suggestedRole)}</small>}</span>
        <span className="cfg-linked">{s.linked === 0 ? 'Nenhum' : s.linked}{s.purchaseRole === 0 && s.sectorOrders > 0 && <small> · {s.sectorOrders} do setor</small>}
          <small className="cfg-balance">{s.products} com saldo</small></span></>}>
      {() => <StockEditor site={s} catalog={catalog} changed={changed} />}
    </Entry>)}</ul>
    {!records.length && <p className="cfg-empty">{catalog.locations.length ? <>Nada com esse nome. Confere o código, que zero à esquerda conta. <button onClick={() => { setQuery(''); setFilter('all') }}>Limpar busca</button></> : 'Nenhum estoque cadastrado.'}</p>}
  </section>
}

export function CatalogSettings({ kind }: { kind: 'products' | 'stores' }) {
  const { data, loading, error, retry } = useServiceRead(loadProductSettings)
  const [fresh, setFresh] = useState<Catalog>()
  if (loading && !fresh) return <SettingsLoading kind="catalog" />
  if (error) return <section className="stk-panel"><p role="alert">O catálogo não carregou. {error}</p><Button variant="outline" onClick={retry}>Tentar novamente</Button></section>
  const catalog = fresh ?? data
  if (!catalog) return <SettingsLoading kind="catalog" />
  async function reload() {
    try { setFresh(await loadProductSettings()) }
    catch { retry() }
  }
  return kind === 'products' ? <Products catalog={catalog} reload={reload} /> : <Stores catalog={catalog} reload={reload} />
}
