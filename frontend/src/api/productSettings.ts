import { post, request } from './client'
import type { components } from './schema'

type Schema = components['schemas']
export type ExportSettings = Required<Schema['ExportSettings']>
export type Product = Required<Omit<Schema['ConfiguredProduct'], 'settings'>> & { settings: ExportSettings }
export type Catalog = { products: Product[]; locations: Required<Schema['StockSite']>[]; editable: boolean }

export async function loadProductSettings(signal?: AbortSignal): Promise<Catalog> {
  return (await request('/api/estoque/configuracoes', { signal })).json()
}
export const saveProductSettings = (id: number, settings: ExportSettings) =>
  post(`/api/estoque/configuracoes/${id}`, settings)
