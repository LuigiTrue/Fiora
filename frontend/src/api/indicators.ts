import { request } from './client'
import type { components } from './schema'

type Schema = components['schemas']
type Fields<T, Nullable extends keyof T> = { [K in keyof T]-?: K extends Nullable ? Exclude<T[K], undefined> : NonNullable<T[K]> }
export type DashboardRow = Fields<Schema['DashboardRow'], 'abc' | 'coverage'>
export type Indicators = Fields<Omit<Schema['StockIndicators'], 'rows' | 'accuracy' | 'categories'>, 'updated' | 'risk' | 'turnover' | 'turnoverReason'> & {
  rows: DashboardRow[]
  accuracy: Fields<Schema['AccuracyPoint'], 'percent'>[]
  categories: Fields<Schema['CategoryTurn'], 'turns' | 'reason'>[]
}

export async function readIndicators(month: string, signal: AbortSignal): Promise<Indicators> {
  const params = new URLSearchParams()
  if (month) params.set('mes', month + '-01')
  const response = await request(`/api/estoque/indicadores?${params}`, { signal })
  return response.json()
}
