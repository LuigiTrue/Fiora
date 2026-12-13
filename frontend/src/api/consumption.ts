import { request } from './client'
import type { components } from './schema'

type Schema = components['schemas']
export type ConsumptionFilter = Schema['ConsumptionRowFilter']
export type ConsumptionRow = Schema['ConsumptionItemRow']

export async function getConsumption(search: string, filter: ConsumptionFilter, page: number, signal: AbortSignal) {
  const params = new URLSearchParams({ busca: search, filtro: String(filter), pagina: String(page) })
  const response = await request(`/api/estoque/consumo?${params}`, { signal })
  const dto: Schema['ConsumptionOverview'] = await response.json()
  const rows = dto.rows
  if (!dto.month || !Array.isArray(dto.history) || !rows || !Array.isArray(rows.items) ||
      !rows.pageNumber || !rows.pageSize || rows.totalCount == null) {
    throw new Error('A consulta retornou uma resposta de consumo incompleta.')
  }
  return { month: dto.month, history: dto.history, items: rows.items, page: rows.pageNumber,
    pages: Math.max(1, Math.ceil(rows.totalCount / rows.pageSize)), count: rows.totalCount }
}
