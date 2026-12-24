import type { CatalogTerms, RestockMode } from '@/api/productCatalog'

// Filtros do catálogo de Configurações. Como em Itens em estoque, o endereço da página é o estado.
export const situations = { confirmar: 'A confirmar', 'sem-tipo': 'Sem tipo', alerta: 'Com alerta', fora: 'Fora da Reposição', gravado: 'Com tipo gravado' }
export const criticalities = { Z: 'Z · Alta', Y: 'Y · Média', X: 'X · Baixa', sem: 'Sem criticidade' }
export const restocks = { automatica: 'Automática', sempre: 'Sempre acompanhar', demanda: 'Sob demanda' }
/** Reúne 997, 998 e 1059. */
export const supplyStock = 'reposicao'

const situationQuery: Record<keyof typeof situations, string> = { confirmar: 'Review', 'sem-tipo': 'NoType', alerta: 'Alert', fora: 'Excluded', gravado: 'Saved' }
const restockQuery: Record<keyof typeof restocks, RestockMode> = { automatica: 'Automatic', sempre: 'Always', demanda: 'OnDemand' }
const known = (map: object) => (value: string) => Object.hasOwn(map, value)
const id = (value: string) => /^[1-9]\d{0,8}$/.test(value)
const text = (max: number) => (value: string) => value.trim().length > 0 && value.length <= max

/** Na ordem das etiquetas. */
const filters: Record<string, (value: string) => boolean> = {
  busca: text(100), tipo: id, especie: v => v === 'sem' || id(v), situacao: known(situations),
  criticidade: known(criticalities), reposicao: known(restocks), estoque: text(50),
}
/** Filtros atrás de "Mais filtros". */
export const extraFilters = ['especie', 'criticidade', 'reposicao', 'estoque']

/** Só os filtros conhecidos e com valor válido. "Sem espécie" não se combina com espécies. */
export function readCatalogFilters(source: URLSearchParams) {
  const clean = new URLSearchParams()
  for (const [key, valid] of Object.entries(filters)) {
    let values = [...new Set(source.getAll(key).filter(valid))]
    if (key !== 'especie') values = values.slice(0, 1)
    else if (values.includes('sem')) values = ['sem']
    for (const value of values) clean.append(key, value.trim())
  }
  return clean
}

/** Os mesmos filtros com os nomes que a API espera. */
export function catalogQuery(clean: URLSearchParams) {
  const query = new URLSearchParams()
  for (const [key, value] of clean) {
    if (key === 'especie' && value === 'sem') query.set('semEspecie', 'true')
    else if (key === 'criticidade') {
      if (value === 'sem') query.set('semCriticidade', 'true')
      else query.set('criticidade', String('XYZ'.indexOf(value)))
    }
    else if (key === 'situacao') query.set(key, situationQuery[value as keyof typeof situations])
    else if (key === 'reposicao') query.set(key, restockQuery[value as keyof typeof restocks])
    else query.append(key, value)
  }
  return query.toString()
}

type Names = Pick<CatalogTerms, 'types' | 'species'> & { stocks: { code: string; name: string }[] }
export type CatalogTag = { key: string; value: string; label: string }
/** Uma etiqueta por filtro ligado, com o nome do cadastro. */
export function catalogTags(clean: URLSearchParams, names: Names): CatalogTag[] {
  const label = (key: string, value: string) => {
    switch (key) {
      case 'busca': return `Busca: ${value}`
      case 'tipo': return names.types.find(t => String(t.id) === value)?.name ?? 'Tipo excluído'
      case 'especie': return value === 'sem' ? 'Sem espécie' : names.species.find(s => String(s.id) === value)?.name ?? 'Espécie excluída'
      case 'situacao': return situations[value as keyof typeof situations]
      case 'criticidade': return value === 'sem' ? criticalities.sem : `Criticidade ${criticalities[value as keyof typeof criticalities]}`
      case 'reposicao': return `Reposição: ${restocks[value as keyof typeof restocks]}`
      default: return value === supplyStock ? 'Estoques da Reposição' : names.stocks.find(s => s.code === value)?.name ?? `Estoque ${value}`
    }
  }
  return [...clean].map(([key, value]) => ({ key, value, label: label(key, value) }))
}

const plain = (value: string) => value.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLocaleLowerCase('pt-BR').replace(/\s+/g, ' ').trim()
/** Cadastro com nome igual ou parecido (um começa com o outro), para ninguém criar "Uso oral" ao lado de "Oral". */
export function similarTerm<T extends { name: string }>(name: string, terms: T[]): { term: T; same: boolean } | undefined {
  const key = plain(name)
  const same = terms.find(t => plain(t.name) === key)
  if (same) return { term: same, same: true }
  const close = key.length < 3 ? undefined : terms.find(t => {
    const other = plain(t.name)
    return other.length > 2 && (other.startsWith(key) || key.startsWith(other) || other.endsWith(' ' + key) || key.endsWith(' ' + other))
  })
  return close && { term: close, same: false }
}
