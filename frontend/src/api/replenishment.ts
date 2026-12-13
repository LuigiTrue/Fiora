import { post, request, type SupplySite } from './client'
import type { components } from './schema'

type Schema = components['schemas']
export type SupplyRow = Required<Omit<Schema['SupplyItem'], 'transferLots' | 'warnings' | 'dispenseFirst'>> & {
  transferLots: Required<Schema['SupplyLot']>[]
  warnings: Required<Schema['SupplyWarning']>[]
  dispenseFirst: Required<Schema['SupplyLot']> | null
}
export async function readSupply(site: SupplySite, signal: AbortSignal) {
  const data = await (await request(`/api/reposicao/${site}`, { signal })).json() as Required<Omit<Schema['SupplyPlan'], 'items'>> & { items: SupplyRow[] }
  if (data.stock !== site || !Array.isArray(data.items)) throw new Error('Resposta de reposição incompleta.')
  return data
}
export const saveCount = (site: SupplySite, input: Required<Schema['PhysicalCheck']>) =>
  post(`/api/reposicao/${site}/contagens`, input)
