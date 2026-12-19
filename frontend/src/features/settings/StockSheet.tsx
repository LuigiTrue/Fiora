import { useCallback, useId, useMemo, useState, type FormEvent, type ReactNode } from 'react'
import { Link } from 'react-router-dom'
import {
  legacySector, linkStockProducts, loadStockProducts, purchaseRoles, roleLabel, suggestionLabel, savePurchaseRole, saveStockName, saveStockProduct,
  type Catalog, type PurchaseRole, type StockProduct, type StockProducts, type StockSite,
} from '@/api/productSettings'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { Skeleton } from '@/components/ui/skeleton'
import { useNotifications } from '@/components/layout/Notifications'
import { qty } from '@/features/stock/presentation'
import { productHref } from '@/modules'
import { useServiceRead } from '@/lib/useServiceRead'
import { matches, SearchField } from './SettingsParts'

const failure = (error: unknown, fallback: string) => error instanceof Error ? error.message : fallback
const plural = (count: number, one: string, many: string) => `${count} ${count === 1 ? one : many}`

/**
 * Painel do estoque em Configurações → Estoques: nome mostrado nas telas, entrada no pedido de compras e produtos
 * vinculados. Num estoque que entra no pedido, a marcação "Pedido pelo setor" tira o produto do cálculo do pedido.
 * Cada mudança é gravada na hora; a lista de estoques é recarregada quando o painel fecha.
 */
export function StockEditor({ site, catalog, changed }: { site: StockSite; catalog: Catalog; changed: (now: boolean) => void }) {
  const read = useCallback((signal: AbortSignal) => loadStockProducts(site.id, signal), [site.id])
  const { data, error, retry } = useServiceRead(read)
  const [fresh, setFresh] = useState<StockProducts>()
  const sheet = fresh ?? data
  const { notify } = useNotifications()
  // Nome e papel mudam a lista de estoques na hora; vínculos só mudam as contagens, recarregadas ao fechar.
  const refresh = (now: boolean) => async () => {
    changed(now)
    try { setFresh(await loadStockProducts(site.id)) }
    catch { retry() }
  }
  if (error && !sheet) return <div className="cfg-form"><p role="alert">Os produtos deste estoque não carregaram. {error}</p>
    <Button variant="outline" onClick={retry}>Tentar de novo</Button></div>
  return <div className="cfg-form">
    <NameForm site={site} name={sheet?.name ?? site.name} editable={catalog.editable} saved={refresh(true)} notify={notify} />
    <RoleField site={site} role={sheet ? sheet.role : site.purchaseRole} editable={catalog.editable} saved={refresh(true)} notify={notify} />
    {sheet ? <ProductsField sheet={sheet} catalog={catalog} saved={refresh(false)} notify={notify} /> : <ProductsLoading />}
  </div>
}

type Saved = { saved: () => Promise<void>; notify: (message: string) => void }

function NameForm({ site, name, editable, saved, notify }: { site: StockSite; name: string; editable: boolean } & Saved) {
  const [draft, setDraft] = useState(name)
  const [busy, setBusy] = useState(false)
  const field = useId()
  const value = draft.trim()
  async function submit(event: FormEvent) {
    event.preventDefault()
    if (!value || value === name) return
    setBusy(true)
    try {
      await saveStockName(site.id, value)
      notify('Nome do estoque salvo. As outras telas já mostram o nome novo.')
      await saved()
    } catch (error) { notify(failure(error, 'O nome não foi salvo. Tenta de novo em alguns segundos.')) }
    finally { setBusy(false) }
  }
  if (!editable) return null
  return <form onSubmit={submit}><fieldset disabled={busy}><legend>Nome</legend>
    <label className="cfg-field" htmlFor={field}>Nome nas telas do Fiora</label>
    <div className="cfg-inline">
      <Input id={field} value={draft} maxLength={120} autoComplete="off" onChange={e => setDraft(e.target.value)} aria-describedby={field + '-hint'} />
      <Button type="submit" variant="outline" disabled={!value || value === name}>{busy ? 'Salvando…' : 'Salvar nome'}</Button>
    </div>
    <p className="cfg-meta" id={field + '-hint'}>O código {site.code} continua vindo do espelho de estoque.</p>
  </fieldset></form>
}

function RoleField({ site, role, editable, saved, notify }: { site: StockSite; role: PurchaseRole | null; editable: boolean } & Saved) {
  const [draft, setDraft] = useState(role)
  const [busy, setBusy] = useState(false)
  const name = useId()
  const sector = legacySector(role)
  // Radio com seta do teclado muda a escolha a cada tecla: por isso a gravação espera o botão.
  async function save(next: PurchaseRole | null) {
    if (next == null) return
    setBusy(true)
    try {
      await savePurchaseRole(site.id, next)
      notify(next === 0 ? 'Estoque incluído no pedido de compras. Recalcule os pedidos em revisão para usar o saldo dele.'
        : 'Estoque fora do pedido de compras. Recalcule os pedidos em revisão para tirar o saldo dele.')
      setDraft(next)
      await saved()
    } catch (error) { notify(failure(error, 'A escolha não foi salva. Tenta de novo em alguns segundos.')) }
    finally { setBusy(false) }
  }
  const suggestion = role == null && site.suggestedRole != null && site.suggestionReason
  return <form onSubmit={e => { e.preventDefault(); void save(draft) }}>
    <fieldset disabled={busy || !editable} aria-busy={busy}><legend>Entra no pedido de compras?</legend>
      {role == null && <p className="cfg-meta cfg-pending">Pendente: o saldo fica fora do pedido de compras e do Início até alguém escolher.</p>}
      {sector && <p className="cfg-meta cfg-pending">Configuração antiga: estoque do setor {sector}, fora do saldo. Escolha Sim e marque abaixo os produtos que o setor pede.</p>}
      {editable ? <div className="cfg-choices">
        {purchaseRoles.map(option => <label key={option.value} className="stk-choice">
          <input type="radio" name={name} checked={draft === option.value} onChange={() => setDraft(option.value)} />
          <span><strong>{option.label}</strong><small>{option.hint}</small></span>
        </label>)}
      </div> : <p>{roleLabel(role)}</p>}
      {suggestion && <p className="cfg-meta cfg-suggestion">Sugestão: {suggestionLabel(site.suggestedRole)}, porque {site.suggestionReason}.
        {editable && <> <button type="button" className="cfg-text-button" onClick={() => void save(site.suggestedRole!)}>Aceitar sugestão</button></>}</p>}
      {editable && <div className="cfg-role-actions"><Button type="submit" variant="outline" disabled={draft == null || draft === role}>{busy ? 'Salvando…' : 'Salvar escolha'}</Button></div>}
    </fieldset>
  </form>
}

function ProductsLoading() {
  return <div role="status" className="cfg-products-loading"><span className="sr-only">Juntando os produtos deste estoque…</span>
    <div aria-hidden="true"><Skeleton className="cfg-sk-heading" />{[0, 1, 2, 3].map(i => <div className="cfg-sk-row" key={i}><Skeleton /><Skeleton /></div>)}</div>
  </div>
}

const visibleResults = 8

function ProductsField({ sheet, catalog, saved, notify }: { sheet: StockProducts; catalog: Catalog } & Saved) {
  const [search, setSearch] = useState('')
  const [filter, setFilter] = useState('')
  const [busy, setBusy] = useState<number>()
  const [bulk, setBulk] = useState<'confirm' | 'saving'>()
  const help = useId()
  const included = sheet.role === 0
  const editable = catalog.editable
  const linked = sheet.products.filter(p => p.linked)
  const loose = sheet.products.filter(p => !p.linked)
  const ordered = linked.filter(p => p.sectorOrder).length
  const linkedIds = useMemo(() => new Set(linked.map(p => p.itemId)), [linked])
  const term = search.trim()
  const found = term.length < 2 ? [] : catalog.products.filter(p => !linkedIds.has(p.id) && matches(term, p.name, p.code))
  const shown = linked.filter(p => matches(filter, p.name, p.code))
  async function save(product: { itemId: number; name: string }, linkedNow: boolean, sectorOrder?: boolean) {
    setBusy(product.itemId)
    try {
      await saveStockProduct(sheet.id, product.itemId, linkedNow, sectorOrder)
      notify(sectorOrder === true ? `${product.name} marcado como pedido pelo setor.`
        : sectorOrder === false ? `${product.name} volta para o pedido de compras.`
        : linkedNow ? `${product.name} vinculado a ${sheet.name}.` : `${product.name} desvinculado de ${sheet.name}.`)
      await saved()
    } catch (error) { notify(failure(error, 'O vínculo não foi salvo. Tenta de novo em alguns segundos.')) }
    finally { setBusy(undefined) }
  }
  async function linkAll() {
    setBulk('saving')
    try {
      const { linked: count } = await linkStockProducts(sheet.id, loose.map(p => p.itemId))
      notify(count === 0 ? `Esses produtos já estavam vinculados a ${sheet.name}.`
        : `${plural(count, 'produto vinculado', 'produtos vinculados')} a ${sheet.name}.`)
      await saved()
    } catch (error) { notify(failure(error, 'Os vínculos não foram salvos. Tenta de novo em alguns segundos.')) }
    finally { setBulk(undefined) }
  }
  const locked = bulk === 'saving'
  return <fieldset className="cfg-stock-products"><legend>Produtos vinculados</legend>
    <p className="cfg-meta" role="status">{linked.length === 0 ? 'Nenhum produto vinculado' : plural(linked.length, 'produto vinculado', 'produtos vinculados')}
      {included && linked.length > 0 && ` · ${plural(ordered, 'pedido pelo setor', 'pedidos pelo setor')}`}</p>
    <p className="cfg-meta" id={help}>{included
      ? <>Marque <strong>Pedido pelo setor</strong> nos produtos que o próprio setor pede. Eles saem do cálculo do pedido de compras e vão para a aba Pedidos dos setores.</>
      : 'Para marcar produtos que o setor pede, escolha Sim em "Entra no pedido de compras?".'}</p>

    {editable && <div className="cfg-product-search">
      <SearchField label="Buscar produto para vincular, por nome ou código" value={search} change={setSearch} />
      {term.length >= 2 && (found.length ? <>
        <ul className="cfg-product-list" aria-label="Produtos encontrados">{found.slice(0, visibleResults).map(p =>
          <ProductRow key={p.id} name={p.name} detail={[p.code, p.unit].join(' · ')} busy={busy === p.id}
            action={<Button type="button" size="sm" variant="outline" disabled={busy === p.id} aria-label={'Vincular ' + p.name}
              onClick={() => void save({ itemId: p.id, name: p.name }, true)}>Vincular</Button>} />)}</ul>
        {found.length > visibleResults && <p className="cfg-meta">Mostrando {visibleResults} de {found.length}. Digite mais do nome ou o código para achar o produto.</p>}
      </> : <p className="cfg-meta">Nenhum produto sem vínculo com esse nome ou código. Confere o código, que zero à esquerda conta.</p>)}
    </div>}

    {linked.length > 8 && <SearchField label="Filtrar vinculados por nome ou código" value={filter} change={setFilter} />}
    {linked.length > 0 && (shown.length ? <ul className="cfg-product-list" aria-label={'Produtos vinculados a ' + sheet.name}>{shown.map(p =>
      <LinkedRow key={p.itemId} product={p} included={included} editable={editable} busy={busy === p.itemId}
        describedBy={help} save={save} />)}</ul>
      : <p className="cfg-meta">Nenhum vinculado com esse nome. <button type="button" className="cfg-text-button" onClick={() => setFilter('')}>Limpar filtro</button></p>)}

    {loose.length > 0 && <>
      <div className="cfg-subhead-row">
        <h3 className="cfg-subhead">Sem vínculo, mas ligados a este estoque</h3>
        {editable && loose.length > 1 && bulk !== 'confirm' &&
          <Button type="button" size="sm" variant="outline" disabled={locked || busy != null} aria-busy={locked}
            onClick={() => setBulk('confirm')}>{locked ? 'Vinculando…' : `Vincular todos (${loose.length})`}</Button>}
      </div>
      {bulk === 'confirm' && <div className="cfg-bulk-confirm" role="group" aria-label="Confirmar vínculo de todos">
        <p className="cfg-meta">Vincular os {loose.length} produtos abaixo a {sheet.name}? Para desfazer depois, é um por um.</p>
        <div className="cfg-bulk-actions">
          <Button type="button" size="sm" autoFocus onClick={() => void linkAll()}>Vincular {loose.length}</Button>
          <Button type="button" size="sm" variant="ghost" onClick={() => setBulk(undefined)}>Cancelar</Button>
        </div>
      </div>}
      <ul className="cfg-product-list" aria-label="Produtos sem vínculo ligados a este estoque" aria-busy={locked}>{loose.map(p =>
        <ProductRow key={p.itemId} name={p.name} busy={busy === p.itemId || locked}
          detail={[p.code, p.balance > 0 ? qty(p.balance, p.unit) + ' aqui' : null, p.hint].filter(Boolean).join(' · ')}
          action={editable && <Button type="button" size="sm" variant="outline" disabled={busy === p.itemId || locked} aria-label={'Vincular ' + p.name}
            onClick={() => void save(p, true)}>Vincular</Button>} />)}</ul>
    </>}
  </fieldset>
}

function ProductRow({ name, detail, action, busy, children }: {
  name: string; detail: string; action?: ReactNode; busy?: boolean; children?: ReactNode
}) {
  return <li className="cfg-product" aria-busy={busy}>
    <span className="cfg-name"><strong>{name}</strong><small>{detail}</small>{children}</span>
    {action && <span className="cfg-product-actions">{action}</span>}
  </li>
}

function LinkedRow({ product: p, included, editable, busy, describedBy, save }: {
  product: StockProduct; included: boolean; editable: boolean; busy: boolean; describedBy: string
  save: (product: StockProduct, linked: boolean, sectorOrder?: boolean) => Promise<void>
}) {
  const detail = [p.code, p.balance > 0 ? qty(p.balance, p.unit) + ' aqui' : 'sem saldo aqui', p.isDefault && 'estoque padrão'].filter(Boolean).join(' · ')
  return <ProductRow name={p.name} detail={detail} busy={busy}
    action={<>
      {included && (editable
        ? <label className="cfg-check cfg-sector"><input type="checkbox" checked={p.sectorOrder} disabled={busy} aria-describedby={describedBy}
            aria-label={'Pedido pelo setor: ' + p.name} onChange={e => void save(p, true, e.target.checked)} /><span>Pedido pelo setor</span></label>
        : p.sectorOrder && <span className="cfg-class">Pedido pelo setor</span>)}
      {editable && (p.isDefault
        ? <Link className="cfg-text-button cfg-default-link" to={productHref(p.code)} title="Troque o estoque padrão na tela do produto">Padrão do produto</Link>
        : <button type="button" className="cfg-text-button" disabled={busy} aria-label={'Desvincular ' + p.name} onClick={() => void save(p, false)}>Desvincular</button>)}
    </>}>
    {included && p.inherited && <small className="cfg-inherited">Marcado pela escolha antiga da aba Quem pede.</small>}
  </ProductRow>
}
