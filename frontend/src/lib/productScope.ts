import type { ProductClasses } from '@/api/productClasses'

// Filtro geral por tipo e espécie. O endereço da página é o estado, com nomes próprios: `tipo` já é a ocorrência em Atenção.
export const scopeKeys = ['tipoProduto', 'especie'] as const
/** Sem tipo ou sem espécie. */
export const none = 'sem'
export type Scope = { type: string; species: string[] }

const id = /^[1-9]\d{0,8}$/

/** Só os valores válidos: endereço editado à mão não derruba a tela. */
export function readScope(search: string | URLSearchParams): Scope {
  const params = new URLSearchParams(search)
  const type = params.get('tipoProduto') ?? '', species = params.getAll('especie')
  return {
    type: type === none || id.test(type) ? type : '',
    species: species.includes(none) ? [none] : [...new Set(species.filter(s => id.test(s)))],
  }
}

export const isScoped = ({ type, species }: Scope) => type !== '' || species.length > 0
/** Muda quando o filtro muda: serve de chave para voltar à página 1. */
export const scopeKey = ({ type, species }: Scope) => isScoped({ type, species }) ? type + '|' + species.join(',') : ''

export function writeScope(params: URLSearchParams, { type, species }: Scope) {
  for (const key of scopeKeys) params.delete(key)
  if (type) params.set('tipoProduto', type)
  for (const value of species) params.append('especie', value)
  return params
}

/** Parâmetros novos da tela sem perder o filtro geral: trocar de aba ou abrir um pedido não o desliga. */
export const keepScope = (current: string | URLSearchParams, next: Record<string, string>) => writeScope(new URLSearchParams(next), readScope(current))

/** Link para outra tela com o mesmo filtro. Sem filtro, o endereço fica como estava. */
export function withScope(href: string, current: string | URLSearchParams) {
  const scope = writeScope(new URLSearchParams(), readScope(current)).toString()
  return scope ? href + (href.includes('?') ? '&' : '?') + scope : href
}

const plain = (code: string) => code.trim().replace(/^0+(?=.)/, '')

/**
 * Diz se um produto, pelo código, atende ao filtro. No mesmo grupo vale qualquer espécie marcada; entre grupos, é preciso ter uma
 * de cada. Produto fora do cadastro conta como sem tipo e sem espécie. O PDF da SC pode trazer o código sem os zeros à esquerda.
 */
export function scopeMatcher({ type, species }: Scope, classes: ProductClasses): (code: string) => boolean {
  const byCode = new Map(classes.products.map(p => [p.code, p]))
  const byPlain = new Map(classes.products.map(p => [plain(p.code), p]))
  const groups = new Map<number, number[]>()
  // Espécie que ninguém usa não filtra, como em Configurações: um endereço antigo mostra a lista, não um vazio sem explicação.
  for (const s of classes.species) if (species.includes(String(s.id))) groups.set(s.groupId ?? 0, [...groups.get(s.groupId ?? 0) ?? [], s.id])
  return code => {
    const product = byCode.get(code) ?? byPlain.get(plain(code))
    const has = product?.species ?? []
    return (!type || (type === none ? product?.typeId == null : product?.typeId === Number(type)))
      && (species[0] !== none || has.length === 0)
      && [...groups.values()].every(group => group.some(s => has.includes(s)))
  }
}

export type ScopeTag = { key: typeof scopeKeys[number]; value: string; label: string }

/** Filtros ligados, com o nome do cadastro. */
export function scopeTags({ type, species }: Scope, classes: Pick<ProductClasses, 'types' | 'species'> | undefined): ScopeTag[] {
  const name = (list: { id: number; name: string }[] | undefined, value: string, gone: string) =>
    !list ? '…' : list.find(t => String(t.id) === value)?.name ?? gone
  return [
    ...(type ? [{ key: 'tipoProduto' as const, value: type, label: type === none ? 'Sem tipo' : name(classes?.types, type, 'Tipo sem produto') }] : []),
    ...species.map(value => ({ key: 'especie' as const, value, label: value === none ? 'Sem espécie' : name(classes?.species, value, 'Espécie sem produto') })),
  ]
}
