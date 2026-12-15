import type { components } from '@/api/schema'

type Source = components['schemas']['UnitPriceSource']
const labels: Record<Source, string> = { Financial: 'Relatório financeiro', StockEntries: 'Entradas com nota', Manual: 'Valor manual' }
const short = (iso: string) => iso.slice(5, 7) + '/' + iso.slice(0, 4)

/** Fonte do valor unitário e, quando herdado, a competência de onde ele veio. */
export function priceOrigin(source: Source | null | undefined, origin: string | null | undefined, month: string) {
  if (!source || !origin) return 'Sem valor até esta competência'
  const label = labels[source] + ' de ' + short(origin)
  return origin.slice(0, 7) < month.slice(0, 7) ? 'Herdado · ' + label : label
}

export const monthLabel = short
