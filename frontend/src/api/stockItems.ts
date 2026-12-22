import { request } from './client'
import type { components } from './schema'
import type { DashboardRules, HomePanel, Xyz } from './dashboard'

type Schema = components['schemas']
export type StockItemRequest = Schema['StockItemRequest']
// O OpenAPI perde o nulo de registro e de enum opcionais.
export type StockItemRow = Omit<Schema['StockItemRow'], 'request' | 'xyz'> & { request: StockItemRequest | null; xyz: Xyz | null }
export type StockItemsPage = Omit<Schema['StockItemsPage'], 'rows' | 'rules' | 'freshness'> & {
  rows: StockItemRow[]
  rules: DashboardRules
  freshness: HomePanel['freshness']
}

/** Itens em estoque: um produto por família. Busca, filtros, ordem e página são resolvidos no servidor. */
export async function readStockItems(query: string, signal?: AbortSignal): Promise<StockItemsPage> {
  return (await request(`/api/estoque/itens?${query}`, { signal })).json()
}
