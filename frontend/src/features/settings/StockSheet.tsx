import { useCallback, useId, useState, type FormEvent, type ReactNode } from 'react'
import { Link, useLocation } from 'react-router-dom'
import {
  legacySector, linkStockProducts, loadStockProducts, purchaseRoles, roleLabel, suggestionLabel, savePurchaseRole, saveStockName, saveStockProduct, step,
  type PurchaseRole, type StockProduct, type StockProducts, type StockSite,
} from '@/api/productSettings'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { Skeleton } from '@/components/ui/skeleton'
import { useNotifications } from '@/components/layout/Notifications'
import { qty } from '@/features/stock/presentation'
import { ProductSearch } from '@/features/product/ProductSearch'
import { count, plural } from '@/lib/format'
import { useReload, useSettled } from '@/lib/useReload'
import { productSettingsHref } from '@/modules'
import { More, SearchField } from './SettingsParts'

const failure = (error: unknown, fallback: string) => error instanceof Error ? error.message : fallback

/**
 * Painel do estoque em Configurações → Estoques: nome mostrado nas telas, entrada no pedido de compras e produtos
 * vinculados. Num estoque que entra no pedido, a marcação "Pedido pelo setor" tira o produto do cálculo do pedido.
 * Cada mudança é gravada na hora; a lista de estoques é recarregada quando o painel fecha. Os produtos chegam aos poucos.
 */
export function StockEditor({ site, editable, changed }: { site: StockSite; editable: boolean; changed: (now: boolean) => void }) {
  const [filter, setFilter] = useState('')
  const [limit, setLimit] = useState(step)
  const [loose, setLoose] = useState(step)
  const search = useSettled(filter.trim())
  const read = useCallback((signal: AbortSignal) => loadStockProducts(site.id, { search, limit, loose }, signal), [site.id, search, limit, loose])
  const { value: sheet, error, loading, retry, reload } = useReload(read)
  const { notify } = useNotifications()
  // Nome e papel mudam a lista de estoques na hora; vínculos só mudam as contagens, recarregadas ao fechar.
  const refresh = (now: boolean) => async () => {
    changed(now)
    await reload()
  }
  if (error && !sheet) return <div className="cfg-form"><p role="alert">Os produtos deste estoque não carregaram. {error}</p>
    <Button variant="outline" onClick={retry}>Tentar de novo</Button></div>
  return <div className="cfg-form">
    <NameForm site={site} name={sheet?.name ?? site.name} editable={editable} saved={refresh(true)} notify={notify} />
    <RoleField site={site} role={sheet ? sheet.role : site.purchaseRole} editable={editable} saved={refresh(true)} notify={notify} />
    {sheet ? <ProductsField sheet={sheet} editable={editable} saved={refresh(false)} notify={notify} list={{ filter, search, limit, loose, loading, setLimit, setLoose,
      setFilter: value => { setFilter(value); setLimit(step) } }} /> : <ProductsLoading />}
    {error && sheet && <p role="alert">A lista não atualizou. {error} <button type="button" className="cfg-text-button" onClick={retry}>Tentar de novo</button></p>}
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
    <p className="cfg-meta" id={field + '-hint'}>O código {site.code} vem do espelho e não muda.</p>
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
      {role == null && <p className="cfg-meta cfg-pending">Pendente: o saldo fica fora do pedido até alguém escolher.</p>}
      {sector && <p className="cfg-meta cfg-pending">Configuração antiga, do setor {sector}: escolha Sim e marque abaixo o que ele pede.</p>}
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

type List = {
  filter: string; search: string; limit: number; loose: number; loading: boolean
  setFilter: (value: string) => void; setLimit: (limit: number) => void; setLoose: (limit: number) => void
}

function ProductsField({ sheet, editable, saved, notify, list }: { sheet: StockProducts; editable: boolean; list: List } & Saved) {
  const [busy, setBusy] = useState<number>()
  const [bulk, setBulk] = useState<'confirm' | 'saving'>()
  const help = useId()
  const { search: address } = useLocation()
  const included = sheet.role === 0
  const loose = sheet.looseIds.length
  // Trocar o estoque padrão é na configuração do produto; a volta reabre este painel.
  function settings(code: string) {
    const back = new URLSearchParams(address)
    back.set('aba', 'stores')
    back.set('estoque', sheet.code)
    return productSettingsHref(code, '/Configuracoes?' + back)
  }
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
      const { linked: total } = await linkStockProducts(sheet.id, sheet.looseIds)
      notify(total === 0 ? `Esses produtos já estavam vinculados a ${sheet.name}.`
        : `${plural(total, 'produto vinculado', 'produtos vinculados')} a ${sheet.name}.`)
      await saved()
    } catch (error) { notify(failure(error, 'Os vínculos não foram salvos. Tenta de novo em alguns segundos.')) }
    finally { setBulk(undefined) }
  }
  const locked = bulk === 'saving'
  return <fieldset className="cfg-stock-products"><legend>Produtos vinculados</legend>
    <p className="cfg-meta" role="status">{sheet.linked === 0 ? 'Nenhum produto vinculado' : plural(sheet.linked, 'produto vinculado', 'produtos vinculados')}
      {included && sheet.linked > 0 && ` · ${plural(sheet.sectorOrders, 'pedido pelo setor', 'pedidos pelo setor')}`}</p>
    <p className="cfg-meta" id={help}>{included
      ? <><strong>Pedido pelo setor</strong> tira o produto do pedido de compras e leva para Pedidos dos setores.</>
      : 'Para marcar o que o setor pede, responda Sim na pergunta acima.'}</p>

    {editable && <ProductSearch label="Vincular produto por nome ou código" exclude={sheet.products.map(p => p.code)}
      onPick={hit => void save({ itemId: hit.itemId, name: hit.name }, true)} />}

    {sheet.linked > 8 && <SearchField label="Filtrar vinculados por nome ou código" value={list.filter} change={list.setFilter} />}
    {sheet.products.length > 0 ? <ul className="cfg-product-list" aria-label={'Produtos vinculados a ' + sheet.name} aria-busy={list.loading || undefined}>{sheet.products.map(p =>
      <LinkedRow key={p.itemId} product={p} included={included} editable={editable} busy={busy === p.itemId}
        settings={settings(p.code)} describedBy={help} save={save} />)}</ul>
      : sheet.linked > 0 && <p className="cfg-meta">Nenhum vinculado com esse nome. <button type="button" className="cfg-text-button" onClick={() => list.setFilter('')}>Limpar filtro</button></p>}
    <More shown={sheet.products.length} total={sheet.found} limit={list.limit} busy={list.loading} more={list.setLimit} />

    {loose > 0 && <>
      <div className="cfg-subhead-row">
        <h3 className="cfg-subhead">Sem vínculo, mas ligados a este estoque</h3>
        {editable && loose > 1 && bulk !== 'confirm' &&
          <Button type="button" size="sm" variant="outline" disabled={locked || busy != null} aria-busy={locked}
            onClick={() => setBulk('confirm')}>{locked ? 'Vinculando…' : `Vincular todos (${count(loose)})`}</Button>}
      </div>
      {bulk === 'confirm' && <div className="cfg-bulk-confirm" role="group" aria-label="Confirmar vínculo de todos">
        <p className="cfg-meta">Vincular os {count(loose)} produtos sem vínculo a {sheet.name}? Para desfazer, é um por um.</p>
        <div className="cfg-bulk-actions">
          <Button type="button" size="sm" autoFocus onClick={() => void linkAll()}>Vincular {count(loose)}</Button>
          <Button type="button" size="sm" variant="ghost" onClick={() => setBulk(undefined)}>Cancelar</Button>
        </div>
      </div>}
      <ul className="cfg-product-list" aria-label="Produtos sem vínculo ligados a este estoque" aria-busy={locked}>{sheet.loose.map(p =>
        <ProductRow key={p.itemId} name={p.name} busy={busy === p.itemId || locked}
          detail={[p.code, p.balance > 0 ? qty(p.balance, p.unit) + ' aqui' : null, p.hint].filter(Boolean).join(' · ')}
          action={editable && <Button type="button" size="sm" variant="outline" disabled={busy === p.itemId || locked} aria-label={'Vincular ' + p.name}
            onClick={() => void save(p, true)}>Vincular</Button>} />)}</ul>
      <More shown={sheet.loose.length} total={loose} limit={list.loose} busy={list.loading} more={list.setLoose} />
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

function LinkedRow({ product: p, included, editable, busy, settings, describedBy, save }: {
  product: StockProduct; included: boolean; editable: boolean; busy: boolean; settings: string; describedBy: string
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
        ? <Link className="cfg-text-button cfg-default-link" to={settings} title="Trocar o estoque padrão na configuração do produto" aria-label={'Padrão do produto: configurar ' + p.name}>Padrão do produto</Link>
        : <button type="button" className="cfg-text-button" disabled={busy} aria-label={'Desvincular ' + p.name} onClick={() => void save(p, false)}>Desvincular</button>)}
    </>}>
    {included && p.inherited && <small className="cfg-inherited">Marcado pela escolha antiga da aba Quem pede.</small>}
  </ProductRow>
}
