import { useId, useState } from 'react'
import { TriangleAlert } from 'lucide-react'
import { Link } from 'react-router-dom'
import { loadProductSettings, purchaseRoles, savePurchaseRole, type Catalog, type Product, type PurchaseRole } from '@/api/productSettings'
import { Alert, AlertDescription, AlertTitle } from '@/components/ui/alert'
import { Button } from '@/components/ui/button'
import { useNotifications } from '@/components/layout/Notifications'
import { StockSelect } from '@/features/stock/StockSelect'
import { productHref } from '@/modules'
import { brl, qty } from '@/features/stock/presentation'
import { useServiceRead } from '@/lib/useServiceRead'
import { RuleForm } from './ProductRuleForm'
import { SettingsLoading } from './SettingsLoading'
import { Entry, matches, SearchField } from './SettingsParts'

function ProductEditor({ product, catalog, saved }: { product: Product; catalog: Catalog; saved: () => Promise<void> }) {
  const [busy, setBusy] = useState(false)
  const title = useId()
  const count = product.issues.length
  return <>
    <p className="cfg-meta">Saldo atual · {qty(product.balance, product.unit)} · {brl(product.stockValue)}</p>
    {count > 0 && <Alert className="cfg-alert" role="group" aria-labelledby={title}><TriangleAlert aria-hidden="true" />
      <AlertTitle id={title}>{count === 1 ? '1 alerta para revisar' : `${count} alertas para revisar`}</AlertTitle>
      <AlertDescription><ul className="cfg-issues">{product.issues.map(issue => <li key={issue}>{issue}</li>)}</ul></AlertDescription>
    </Alert>}
    <RuleForm key={product.settings.version} product={product} catalog={catalog} saved={saved} busy={busy} setBusy={setBusy} />
    <fieldset className="cfg-form" disabled><legend>Classificação e vínculos</legend>
      <p className="cfg-meta">A família (mestre e filhos) fica na <Link className="item-link" to={productHref(product.code)}>ficha do produto</Link>, aba Família, e a criticidade XYZ na Análise de estoque. Meta de acurácia, tipo de produto e inclusão no pedido de compras ainda estão indisponíveis: o serviço de configurações não guarda essas regras.</p>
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
        <span className="cfg-min">{p.settings.minimum == null ? 'Sem mínimo' : qty(p.settings.minimum, p.settings.targetUnit ?? p.unit)}</span></>}>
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

const roleLabel = (role: PurchaseRole | null) => purchaseRoles.find(r => r.value === role)?.label ?? 'Pendente'

function Stores({ catalog, reload }: { catalog: Catalog; reload: () => Promise<void> }) {
  const [query, setQuery] = useState('')
  const [filter, setFilter] = useState('all')
  const [busy, setBusy] = useState<number>()
  const { notify } = useNotifications()
  const pending = catalog.locations.filter(s => s.purchaseRole == null)
  const records = catalog.locations.filter(s => matches(query, s.name, s.code) && (filter === 'all' || s.purchaseRole == null))
  async function change(id: number, value: string) {
    setBusy(id)
    try {
      await savePurchaseRole(id, value === 'default' ? null : Number(value) as PurchaseRole)
      notify('Papel do estoque salvo. Recalcule os pedidos em revisão para usar a nova regra.')
      await reload()
    } catch (error) { notify(error instanceof Error ? error.message : 'O papel do estoque não foi salvo. Tente de novo.') }
    finally { setBusy(undefined) }
  }
  return <section className="cfg-panel cfg-stores"><header className="cfg-table-head"><div><h2>Cadastro de estoques</h2>
    <p className="cfg-meta" role="status">{records.length} {records.length === 1 ? 'estoque' : 'estoques'} · {pending.length} {pending.length === 1 ? 'pendente' : 'pendentes'}</p>
    <p className="cfg-meta">O papel define como o saldo entra no pedido de compras. Só os estoques que contam no pedido entram no saldo; os de setor indicam quem pede o produto. Estoque novo no espelho fica pendente, fora do saldo, até ser classificado.</p></div>
    <div className="cfg-filters"><SearchField label="Buscar estoque por nome ou código" value={query} change={setQuery} />
      <StockSelect label="Mostrar estoques" value={filter} onChange={setFilter}
        options={[{ value: 'all', label: 'Todos os estoques' }, { value: 'pending', label: 'Pendentes' }]} /></div></header>
    <div className="cfg-columns" aria-hidden="true"><span>Estoque</span><span>Papel no pedido</span><span /></div>
    <ul className="cfg-list">{records.map(s => <li key={s.id}><div className="cfg-entry cfg-static"><span className="cfg-name"><strong>{s.name}</strong>
      <small>{s.code} · {s.products} {s.products === 1 ? 'produto com saldo' : 'produtos com saldo'}{!s.roleSaved && s.purchaseRole != null && ' · padrão'}</small>
      {s.suggestedRole != null && <small className="cfg-suggestion">Sugestão: {roleLabel(s.suggestedRole).toLowerCase()}, porque guarda quase os mesmos produtos que {s.similar?.join(', ')}.
        {catalog.editable && <> <button type="button" className="cfg-text-button" disabled={busy === s.id} onClick={() => void change(s.id, String(s.suggestedRole))}>Aceitar sugestão</button></>}</small>}</span>
      {catalog.editable ? <span aria-busy={busy === s.id}><StockSelect label={'Papel do estoque ' + s.name} value={s.roleSaved ? String(s.purchaseRole) : 'default'}
        onChange={value => { if (s.roleSaved || value !== 'default') void change(s.id, value) }}
        options={[{ value: 'default', label: s.roleSaved ? 'Voltar ao padrão' : s.purchaseRole == null ? 'Pendente' : roleLabel(s.purchaseRole) + ' (padrão)' },
          ...purchaseRoles.map(r => ({ value: String(r.value), label: r.label }))]} /></span>
        : <span>{roleLabel(s.purchaseRole)}</span>}<span /></div></li>)}</ul>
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
