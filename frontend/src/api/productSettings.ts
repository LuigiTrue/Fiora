import { post, request } from './client'
import type { components } from './schema'

type Schema = components['schemas']
export type ExportSettings = Required<Schema['ExportSettings']>
export type Product = Required<Omit<Schema['ConfiguredProduct'], 'settings'>> & { settings: ExportSettings }
export type Catalog = { products: Product[]; locations: Required<Schema['StockSite']>[]; editable: boolean }

export async function loadProductSettings(signal?: AbortSignal): Promise<Catalog> {
  return (await request('/api/estoque/configuracoes', { signal })).json()
}
export type PurchaseRole = Schema['PurchaseStockRole']
// Papel do estoque no pedido de compras; vazio volta ao padrão (8 estoques do pedido e 3 de setor).
export const purchaseRoles: { value: PurchaseRole; label: string }[] = [
  { value: 0, label: 'Conta no pedido' }, { value: 1, label: 'Setor: Nutrição' }, { value: 2, label: 'Setor: CME' },
  { value: 3, label: 'Setor: Hemodiálise' }, { value: 4, label: 'Carrinho, maleta ou kit' }, { value: 5, label: 'Outro estoque de setor' },
]
export const savePurchaseRole = (id: number, role: PurchaseRole | null) =>
  post(`/api/estoque/configuracoes/estoques/${id}/pedido`, { role })
export const saveProductSettings = (id: number, settings: ExportSettings) =>
  post(`/api/estoque/configuracoes/${id}`, settings)

export type PriceSource = Schema['UnitPriceSource']
export type PriceMonth = Required<Schema['ProductPriceMonth']>
export type ProductPrices = Required<Omit<Schema['ProductPrices'], 'months'>> & { months: PriceMonth[] }
// Valor unitário por competência: vigente pela hierarquia (manual, financeiro, entradas, mês anterior) e o manual, se houver.
export async function loadProductPrices(id: number, signal?: AbortSignal): Promise<ProductPrices> {
  return (await request(`/api/estoque/configuracoes/${id}/precos`, { signal })).json()
}
// Valor nulo remove o valor manual e devolve a competência à hierarquia.
export const saveProductPrice = (id: number, month: string, unitPrice: number | null) =>
  post(`/api/estoque/configuracoes/${id}/precos`, { month, unitPrice })
