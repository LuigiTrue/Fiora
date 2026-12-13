import { products, locations, lines, xyz } from '@/features/stock/demo'
import { level } from '@/features/stock/presentation'
import { readObject } from './preferences'

export const catalog = [...products].sort((a,b) => a.name.localeCompare(b.name, 'pt-BR'))
export const stores = Object.entries(locations).map(([code,name]) => ({code,name})).sort((a,b) => a.name.localeCompare(b.name, 'pt-BR'))
export const initialRules = Object.fromEntries(catalog.map(product => [product.code, {
  criticality: level(xyz.find(x => x.item.code === product.code)?.criticality ?? null),
  accuracy: '', type: String(product.itemType), minimum: lines.find(l => l.code === product.code)?.minimum?.toString() ?? '',
  purchases: true, parent: '',
}]))
export type Rule = typeof initialRules[string]
export const initialLinks = Object.fromEntries(stores.map(store => [store.code, catalog.filter(product =>
  product.batches.some(batch => batch.locations.some(location => location.locationId === store.code))).map(p => p.code)]))

export function productRules(raw: string | null) {
  return readObject(raw, initialRules)
}
export function canBeParent(code: string, candidate: string, rules: Record<string,Rule>) {
  const visited = new Set([code])
  for (let next = candidate; next; next = rules[next]?.parent) {
    if (!rules[next] || visited.has(next)) return false
    visited.add(next)
  }
  return true
}
export function matches(query: string, ...fields: string[]) {
  const normalize = (text: string) => text.normalize('NFD').replace(/[\u0300-\u036f]/g,'').toLocaleLowerCase('pt-BR')
  return normalize(fields.join(' ')).includes(normalize(query.trim()))
}
