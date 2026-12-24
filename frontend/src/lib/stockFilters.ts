import type { components } from '@/api/schema'
import { categoryNames } from './categories'
import { isScoped, none, readScope, writeScope } from './productScope'

// Filtros de Itens em estoque. O endereço da página é o estado: a lista, o caminho de navegação e a volta da Ficha leem daqui.
export type Situation = components['schemas']['StockSituation']

export const situations: Record<Situation, string> = {
  Critico: 'Críticos',
  Urgente: 'Urgentes',
  SobDemanda: 'Sob demanda',
  Ruptura: 'Ruptura prevista',
  Regular: 'Regulares',
  Excesso: 'Excesso',
  Parado: 'Parados',
  SemConsumo: 'Sem consumo',
  SemMovimento: 'Sem estoque e sem consumo',
  UnidadeDivergente: 'Unidade divergente',
  SaldoParcial: 'Saldo parcial',
}
export const balances = { com: 'Com saldo', sem: 'Sem saldo' }
export const requests = { com: 'Com SC aberta', sem: 'Sem SC aberta', atrasada: 'SC com entrega atrasada' }
export const expiries = { 30: 'Vence em 30 dias', 60: 'Vence em 60 dias', 90: 'Vence em 90 dias', vencido: 'Com saldo vencido' }
export const abcClasses = { A: 'Curva A', B: 'Curva B', C: 'Curva C', sem: 'Sem curva ABC' }
export const xyzClasses = { X: 'Criticidade X', Y: 'Criticidade Y', Z: 'Criticidade Z', sem: 'Sem criticidade XYZ' }
/** A primeira é a padrão e não vai para o endereço. */
export const orders = [
  { value: '', label: 'Menor cobertura' },
  { value: 'Cobertura:desc', label: 'Maior cobertura' },
  { value: 'Ruptura', label: 'Ruptura mais próxima' },
  { value: 'Validade', label: 'Validade mais próxima' },
  { value: 'Valor:desc', label: 'Maior valor' },
  { value: 'Saldo:desc', label: 'Maior saldo' },
  { value: 'Nome', label: 'Nome de A a Z' },
]

const known = (map: object) => (value: string) => Object.hasOwn(map, value)
const text = (max: number) => (value: string) => value.trim().length > 0 && value.length <= max
const days = (value: string) => /^\d{1,5}$/.test(value)
/** Na ordem em que aparecem no caminho de navegação. */
const filters: Record<string, { valid: (value: string) => boolean; label: (value: string) => string }> = {
  situacao: { valid: known(situations), label: v => situations[v as Situation] },
  estoque: { valid: text(50), label: v => 'Estoque ' + v },
  local: { valid: text(50), label: v => 'Saldo no ' + v },
  saldo: { valid: known(balances), label: v => balances[v as keyof typeof balances] },
  grupo: { valid: known(categoryNames), label: v => categoryNames[Number(v)] },
  abc: { valid: known(abcClasses), label: v => abcClasses[v as keyof typeof abcClasses] },
  xyz: { valid: known(xyzClasses), label: v => xyzClasses[v as keyof typeof xyzClasses] },
  coberturaMin: { valid: days, label: v => `Cobertura a partir de ${Number(v)} dias` },
  coberturaMax: { valid: days, label: v => `Cobertura até ${Number(v)} dias` },
  validade: { valid: known(expiries), label: v => expiries[v as unknown as keyof typeof expiries] },
  sc: { valid: known(requests), label: v => requests[v as keyof typeof requests] },
  fornecedor: { valid: text(255), label: v => 'Fornecedor ' + v.trim() },
  busca: { valid: text(100), label: v => `“${v.trim()}”` },
}

/** Tipo e espécie têm a barra própria no alto da tela, com os nomes do cadastro; aqui só entram no caminho de navegação. */
const scopeLabel = 'Tipo e espécie'

/** Só os filtros conhecidos e com valor válido: endereço editado à mão não derruba a consulta. */
export function readFilters(search: string | URLSearchParams) {
  const source = new URLSearchParams(search), clean = new URLSearchParams()
  for (const [key, { valid }] of Object.entries(filters)) {
    const values = key === 'situacao' ? [...new Set(source.getAll(key))] : source.getAll(key).slice(0, 1)
    for (const value of values) if (valid(value)) clean.append(key, value.trim())
  }
  writeScope(clean, readScope(source))
  const order = source.get('ordem')
  if (order && orders.some(o => o.value === order)) clean.set('ordem', order)
  const page = Number(source.get('pagina'))
  if (Number.isInteger(page) && page > 1 && page <= 100000) clean.set('pagina', String(page))
  return clean
}

export type ActiveFilter = { key: string; value: string; label: string }
/** Filtros ligados, prontos para o caminho de navegação e para as etiquetas da lista. Ordem e página não são filtros. */
export const activeFilters = (search: string | URLSearchParams): ActiveFilter[] =>
  [...readFilters(search)].filter(([key]) => Object.hasOwn(filters, key)).map(([key, value]) => ({ key, value, label: filters[key].label(value) }))

/** Filtros ligados no caminho de navegação: os da lista e, num item só, o tipo e a espécie. */
export const filterTrail = (search: string | URLSearchParams) =>
  [...(isScoped(readScope(search)) ? [scopeLabel] : []), ...activeFilters(search).map(f => f.label)]

/** Parâmetros da API: os mesmos nomes do endereço, com a direção separada da ordem. */
export function apiQuery(search: string | URLSearchParams, extra: Record<string, string> = {}) {
  const query = readFilters(search)
  const [order, direction] = (query.get('ordem') ?? '').split(':')
  query.delete('ordem')
  if (order) query.set('ordem', order)
  if (direction) query.set('desc', 'true')
  if (query.get('especie') === none) {
    query.delete('especie')
    query.set('semEspecie', 'true')
  }
  for (const [key, value] of Object.entries(extra)) query.set(key, value)
  return query.toString()
}
