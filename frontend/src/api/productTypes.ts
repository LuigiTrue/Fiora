import { post, request } from './client'
import type { components } from './schema'

type Schema = components['schemas']
export type ProductKind = Schema['ProductKind']
export type ProductSpecies = Schema['ProductSpecies']
export type TypeBasis = Schema['TypeBasis']
export type ProductTypeSuggestion = { kind: ProductKind | null; species: ProductSpecies | null; basis: TypeBasis; review: boolean }
export type ProductTypeRow = Required<Omit<Schema['ProductTypeRow'], 'kind' | 'species' | 'suggestion' | 'family' | 'updatedBy' | 'updatedAt'>> & {
  kind: ProductKind | null; species: ProductSpecies | null; suggestion: ProductTypeSuggestion
  family: string | null; updatedBy: string | null; updatedAt: string | null
}
export type ProductTypeView = Schema['ProductTypeView']
export type ProductTypePage = Omit<Required<Schema['ProductTypePage']>, 'products'> & { products: ProductTypeRow[] }
export type ProductTypeQuery = { view?: ProductTypeView; catalog: boolean; search: string; limit: number }

/** Tipo em vigor de cada produto: o gravado em Configurações ou, sem ele, a sugestão do Fiora. Sem `view`, o servidor escolhe a lista. */
export async function loadProductTypes({ view, catalog, search, limit }: ProductTypeQuery, signal?: AbortSignal): Promise<ProductTypePage> {
  const query = new URLSearchParams({ catalogo: String(catalog), limite: String(limit), ...(view && { situacao: view }), ...(search && { busca: search }) })
  return (await request(`/api/estoque/configuracoes/tipos?${query}`, { signal })).json()
}
/** Tipo vazio apaga o gravado e o produto volta à sugestão. */
export const saveProductType = (itemId: number, kind: ProductKind | null, species: ProductSpecies | null) =>
  post(`/api/estoque/configuracoes/tipos/${itemId}`, { kind: kind ?? undefined, species: species ?? undefined })
export async function confirmProductTypes(itemIds: number[]): Promise<{ confirmed: number }> {
  return (await post('/api/estoque/configuracoes/tipos/confirmacao', { itemIds })).json()
}

export const kindLabels: Record<ProductKind, string> = { Medication: 'Medicamento', Solution: 'Soro', Material: 'Material' }
export const kindPlurals: Record<ProductKind, string> = { Medication: 'Medicamentos', Solution: 'Soros', Material: 'Materiais' }
export const speciesLabels: Record<ProductSpecies, string> = {
  Controlled: 'Controlado', Antibiotic: 'Antibiótico', Antifungal: 'Antifúngico', Antiviral: 'Antiviral', HighAlert: 'Alta vigilância',
}
export const kinds = Object.keys(kindLabels) as ProductKind[]
export const species = Object.keys(speciesLabels) as ProductSpecies[]
const basisLabels: Record<TypeBasis, string> = {
  Saved: 'Gravado', Species: 'Pela espécie do MV', Catalog: 'Pela categoria do catálogo', Name: 'Pelo nome', None: 'Sem sugestão',
}
export const basisLabel = (basis: TypeBasis) => basisLabels[basis]
