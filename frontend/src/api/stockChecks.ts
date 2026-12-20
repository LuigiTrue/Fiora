import { post, request, type SupplySite } from './client'
import type { components } from './schema'

type Schema = components['schemas']
/** Produto que pode ser contado: saldo no sistema (todos os lotes) e contagens da janela, com as que bateram. */
export type CountRow = Required<Schema['StockCheckRow']>
export type CountSheet = Required<Omit<Schema['StockCheckSheet'], 'items'>> & { items: CountRow[] }

export async function readCounts(site: SupplySite, signal: AbortSignal): Promise<CountSheet> {
  const data = await (await request(`/api/reposicao/${site}/contagens`, { signal })).json() as CountSheet
  if (data.stock !== site || !Array.isArray(data.items)) throw new Error('A lista de contagens veio incompleta. Atualize a página.')
  return data
}

export const saveCount = (site: SupplySite, input: Required<Schema['PhysicalCheck']>) =>
  post(`/api/reposicao/${site}/contagens`, input)
