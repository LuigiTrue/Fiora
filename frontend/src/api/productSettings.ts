import { post, request } from './client'
import type { components } from './schema'

type Schema = components['schemas']
export type ExportSettings = Required<Schema['ExportSettings']>
export type Product = Required<Omit<Schema['ConfiguredProduct'], 'settings'>> & { settings: ExportSettings }
export type ProductPage = { products: Product[]; total: number; review: number }
export type StockSite = Required<Schema['StockSite']>
export type Sites = { sites: StockSite[]; editable: boolean }

/** Quantas linhas uma lista de Configurações traz de cada vez. */
export const step = 40

/** Começo do catálogo, em ordem de nome; `review` traz só os produtos com alerta. */
export async function loadProducts({ review, limit }: { review: boolean; limit: number }, signal?: AbortSignal): Promise<ProductPage> {
  return (await request(`/api/estoque/configuracoes/produtos?revisao=${review}&limite=${limit}`, { signal })).json()
}
export async function loadProduct(code: string, signal?: AbortSignal): Promise<Product> {
  return (await request(`/api/estoque/configuracoes/produtos/${encodeURIComponent(code)}`, { signal })).json()
}
export async function loadSites(signal?: AbortSignal): Promise<Sites> {
  return (await request('/api/estoque/configuracoes/estoques', { signal })).json()
}
export type PurchaseRole = Schema['PurchaseStockRole']
/**
 * Papel do estoque no pedido de compras, sempre escolhido à mão desde 17/12/2026. Sem papel, o estoque fica pendente e
 * fora do saldo. 1, 2 e 3 são os setores da configuração antiga: aparecem, mas não podem ser escolhidos de novo.
 */
export const purchaseRoles: { value: PurchaseRole; label: string; hint: string }[] = [
  { value: 0, label: 'Sim', hint: 'O saldo entra no pedido de compras.' },
  { value: 4, label: 'Não: carrinho, maleta ou kit', hint: 'Abastecido pelo estoque central. Fica fora do saldo.' },
  { value: 5, label: 'Não: outro estoque', hint: 'Estoque de setor que consome. Fica fora do saldo.' },
]
const legacyRoles: Partial<Record<PurchaseRole, string>> = { 1: 'Nutrição', 2: 'CME', 3: 'Hemodiálise' }
export const legacySector = (role: PurchaseRole | null | undefined) => role == null ? undefined : legacyRoles[role]
export const roleLabel = (role: PurchaseRole | null | undefined) => role == null ? 'Pendente'
  : purchaseRoles.find(r => r.value === role)?.label ?? `Não: setor ${legacySector(role)} (configuração antiga)`
const suggestions: Partial<Record<PurchaseRole, string>> = { 0: 'Sim, entra no pedido', 4: 'Não, é carrinho, maleta ou kit', 5: 'Não, é outro estoque' }
export const suggestionLabel = (role: PurchaseRole | null | undefined) => role == null ? '' : suggestions[role] ?? roleLabel(role)
export const savePurchaseRole = (id: number, role: PurchaseRole | null) =>
  post(`/api/estoque/configuracoes/estoques/${id}/pedido`, { role })
export const saveStockName = (id: number, name: string) =>
  post(`/api/estoque/configuracoes/estoques/${id}/nome`, { name })

export type StockProduct = Required<Omit<Schema['StockProduct'], 'hint'>> & { hint?: string | null }
export type StockProducts = Required<Omit<Schema['StockProducts'], 'products' | 'loose' | 'role'>> & { role: PurchaseRole | null; products: StockProduct[]; loose: StockProduct[] }
/** As contagens vêm completas; `limit` e `loose` dizem quantas linhas de vinculados e de sem vínculo voltam. */
export async function loadStockProducts(id: number, { search, limit, loose }: { search: string; limit: number; loose: number }, signal?: AbortSignal): Promise<StockProducts> {
  const query = new URLSearchParams({ limite: String(limit), soltos: String(loose), ...(search && { busca: search }) })
  return (await request(`/api/estoque/configuracoes/estoques/${id}/produtos?${query}`, { signal })).json()
}
/** Vincula ou desvincula; <c>sectorOrder</c> marca o produto como pedido pelo setor (fora do pedido de compras). */
export const saveStockProduct = (id: number, itemId: number, linked: boolean, sectorOrder?: boolean) =>
  post(`/api/estoque/configuracoes/estoques/${id}/produtos/${itemId}`, { linked, sectorOrder: sectorOrder ?? null })
/** Vincula de uma vez os produtos informados; os já vinculados ficam como estão. Devolve quantos ganharam vínculo agora. */
export async function linkStockProducts(id: number, itemIds: number[]): Promise<{ linked: number }> {
  return (await post(`/api/estoque/configuracoes/estoques/${id}/produtos/vinculos`, { itemIds })).json()
}
export const saveProductSettings = (id: number, settings: ExportSettings) =>
  post(`/api/estoque/configuracoes/${id}`, settings)
