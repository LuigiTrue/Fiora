import { useCallback, useId, useRef, useState } from 'react'
import { Dialog } from 'radix-ui'
import { TriangleAlert } from 'lucide-react'
import { Link, useLocation, useSearchParams } from 'react-router-dom'
import { loadProduct, loadProducts, loadSites, step, type Product, type Sites } from '@/api/productSettings'
import { useNotifications } from '@/components/layout/Notifications'
import { Quantity } from '@/components/shared/Quantity'
import { Alert, AlertDescription, AlertTitle } from '@/components/ui/alert'
import { Button } from '@/components/ui/button'
import { ProductSearch } from '@/features/product/ProductSearch'
import { brl } from '@/features/stock/presentation'
import { StockSelect } from '@/features/stock/StockSelect'
import { count, plural } from '@/lib/format'
import { useReload } from '@/lib/useReload'
import { useServiceRead } from '@/lib/useServiceRead'
import { productHref, withReturn } from '@/modules'
import { RuleForm } from './ProductRuleForm'
import { SettingsLoading } from './SettingsLoading'
import { EditSheet, EntryRow, More } from './SettingsParts'

function ProductEditor({ product, sites, saved }: { product: Product; sites: Sites; saved: () => void }) {
  const [busy, setBusy] = useState(false)
  const title = useId()
  const alerts = product.issues.length
  const back = new URLSearchParams(useLocation().search).get('voltar')
  return <>
    <p className="cfg-meta">Saldo atual · <Quantity value={product.balance} unit={product.unit} /> · {brl(product.stockValue)}</p>
    {alerts > 0 && <Alert className="cfg-alert" role="group" aria-labelledby={title}><TriangleAlert aria-hidden="true" />
      <AlertTitle id={title}>{plural(alerts, 'alerta para revisar', 'alertas para revisar')}</AlertTitle>
      <AlertDescription><ul className="cfg-issues">{product.issues.map(issue => <li key={issue}>{issue}</li>)}</ul></AlertDescription>
    </Alert>}
    <RuleForm key={product.settings.version} product={product} sites={sites} saved={async () => saved()} busy={busy} setBusy={setBusy} />
    <p className="cfg-meta cfg-elsewhere">Família: <Link className="item-link" to={productHref(product.code)}>Ficha do produto</Link>. Medicamento, soro ou material: <Link className="item-link" to={back ? withReturn('/Configuracoes?aba=types', back) : '/Configuracoes?aba=types'}>Tipos de produto</Link>.</p>
  </>
}

/** O produto da linha já veio na lista; o da busca ou da Ficha é lido aqui. Os estoques só são lidos quando um painel abre. */
function ProductPanel({ code, known, saved, closed }: { code: string; known?: Product; saved: () => void; closed: () => void }) {
  const read = useCallback((signal: AbortSignal) => loadProduct(code, signal), [code])
  const [row] = useState(known)
  const one = useServiceRead(read, !row)
  const sites = useServiceRead(loadSites)
  const product = row ?? one.data
  const error = (!row && one.error) || sites.error
  return <EditSheet name={product?.name ?? 'Produto ' + code} detail={'Produto · ' + code} onClosed={closed}>
    {error ? <div className="cfg-form"><p role="alert">A configuração deste produto não abriu. {error}</p>
      <Button variant="outline" onClick={() => { if (one.error) one.retry(); if (sites.error) sites.retry() }}>Tentar de novo</Button></div>
      : product && sites.data ? <ProductEditor product={product} sites={sites.data} saved={saved} /> : <SettingsLoading kind="editor" />}
  </EditSheet>
}

const others = (p: Product) => (p.settings.stocks ?? []).filter(code => code !== p.settings.defaultStock).length

/** Catálogo de Configurações: a busca abre o produto direto, e a lista chega aos poucos. `?produto=` abre o painel do código. */
export function ProductCatalog() {
  const [params, setParams] = useSearchParams()
  const asked = params.get('produto')
  const [filter, setFilter] = useState('all')
  const [limit, setLimit] = useState(step)
  const review = filter === 'issues'
  const read = useCallback((signal: AbortSignal) => loadProducts({ review, limit }, signal), [review, limit])
  const { value: page, error, loading, retry, reload } = useReload(read)
  const { notify } = useNotifications()
  const opener = useRef<HTMLElement | null>(null)
  const search = useRef<HTMLDivElement>(null)
  function show(code: string | null) {
    if (code) opener.current = document.activeElement as HTMLElement
    setParams(current => {
      const next = new URLSearchParams(current)
      if (code) next.set('produto', code)
      else next.delete('produto')
      return next
    }, { replace: true })
  }
  // O foco volta para a linha ou a busca que abriu o painel; quem veio de outra tela encontra o botão de volta.
  function closed() {
    const target = opener.current?.isConnected ? opener.current : document.querySelector<HTMLElement>('.cfg-return a') ?? search.current?.querySelector('input')
    opener.current = null
    target?.focus()
  }
  function saved() {
    show(null)
    notify('Configuração do produto salva.')
    void reload()
  }
  return <section className="cfg-panel cfg-products" aria-busy={loading || undefined}><header className="cfg-table-head"><div><h2>Catálogo de produtos</h2>
    <p className="cfg-meta" role="status">{page ? `${plural(page.total, 'produto', 'produtos')}${review ? '' : ` · ${count(page.review)} para revisão`}` : 'Contando cada caixinha…'}</p></div>
    <div className="cfg-filters" ref={search}><ProductSearch label="Abrir produto por nome ou código" onPick={hit => show(hit.code)} />
      <StockSelect label="Mostrar produtos" value={filter} onChange={value => { setFilter(value); setLimit(step) }}
        options={[{ value: 'all', label: 'Todos os produtos' }, { value: 'issues', label: 'Para revisão' }]} /></div></header>
    {error && <div className="cfg-empty" role="alert">O catálogo não carregou. {error} <button type="button" onClick={retry}>Tentar de novo</button></div>}
    {!page ? !error && <SettingsLoading kind="rows" /> : <>
      <div className="cfg-columns" aria-hidden="true"><span>Produto</span><span>Estoque padrão</span><span>Estoque mínimo</span><span /></div>
      <ul className="cfg-list" aria-label="Catálogo de produtos">{page.products.map(p => <li key={p.id}><EntryRow name={p.name} code={p.code} aria-haspopup="dialog" onClick={() => show(p.code)}>
        <span className="cfg-class">{p.settings.defaultStock ?? 'Sem vínculo'}{others(p) > 0 && <small> +{plural(others(p), 'estoque', 'estoques')}</small>}{p.issues.length > 0 && <small> · {plural(p.issues.length, 'alerta', 'alertas')}</small>}</span>
        <span className="cfg-min">{p.settings.minimum == null ? 'Sem mínimo' : <Quantity value={p.settings.minimum} unit={p.settings.targetUnit ?? p.unit} />}</span>
      </EntryRow></li>)}</ul>
      {!page.total && <p className="cfg-empty">{review ? 'Sem novidade: nenhum produto para revisar.' : 'O catálogo está vazio. Exporte o espelho de estoque para carregar os produtos.'}</p>}
      <More shown={page.products.length} total={page.total} limit={limit} busy={loading} more={setLimit} />
    </>}
    <Dialog.Root open={asked != null} onOpenChange={open => { if (!open) show(null) }}>
      {asked != null && <ProductPanel key={asked} code={asked} known={page?.products.find(p => p.code === asked)} saved={saved} closed={closed} />}
    </Dialog.Root>
  </section>
}
