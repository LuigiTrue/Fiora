import { post, request } from './client'
import type { Criticality } from './intelligence'
import type { components } from './schema'

type Schema = components['schemas']
export type ExportSettings = Required<Schema['ExportSettings']>
export type RestockMode = Schema['RestockMode']
export type TypeBasis = Schema['TypeBasis']
export type BulkAction = Schema['BulkAction']
export type CatalogProduct = Omit<Required<Schema['CatalogProduct']>, 'typeId' | 'family' | 'criticality' | 'defaultStock'> & {
  typeId: number | null; family: string | null; criticality: Criticality; defaultStock: string | null }
export type CatalogType = Required<Schema['CatalogTypeRow']>
export type CatalogSpecies = Omit<Required<Schema['CatalogSpeciesRow']>, 'groupId'> & { groupId: number | null }
export type CatalogGroup = Required<Schema['CatalogGroupRow']>
export type CatalogTerms = { types: CatalogType[]; species: CatalogSpecies[]; groups: CatalogGroup[]; counts: Required<Schema['CatalogCounts']>
  /** `termsEditable`: tipos, espécies e grupos valem para todos os setores. `typeRequired`: só administradores deixam produto sem tipo. */
  editable: boolean; termsEditable: boolean; criticalityEditable: boolean; typeRequired: boolean }
export type CatalogPage = { products: CatalogProduct[]; total: number; codes: string[]; itemIds: number[] }
export type CatalogDetail = {
  product: CatalogProduct; balance: number; stockValue: number | null; settings: ExportSettings; issues: string[]; directTo997: boolean
  suggested: { typeId: number | null; species: number[]; basis: TypeBasis }; classifiedAt: string | null; classifiedBy: string | null
  criticalityVersion: number; masterCode: string | null; masterName: string | null
}
export type BulkUndo = Schema['BulkUndo']
export type BulkResult = { changed: number; same: number; noType: number; confirmed: number; undo: BulkUndo | null }
export type BulkInput = Schema['BulkInput']

const root = '/api/estoque/configuracoes'

/** Tipos, espécies e grupos, com quantos produtos usam cada um. */
export async function loadTerms(signal?: AbortSignal): Promise<CatalogTerms> {
  return (await request(`${root}/classificacao`, { signal })).json()
}
/** Começo da lista filtrada; `codes` e `itemIds` trazem todos os produtos que atendem aos filtros. */
export async function loadCatalog(query: string, limit: number, signal?: AbortSignal): Promise<CatalogPage> {
  return (await request(`${root}/produtos?${query && query + '&'}limite=${limit}`, { signal })).json()
}
export async function loadProduct(code: string, signal?: AbortSignal): Promise<CatalogDetail> {
  return (await request(`${root}/produtos/${encodeURIComponent(code)}`, { signal })).json()
}
export const saveProduct = (itemId: number, input: Schema['CatalogProductInput']) => post(`${root}/produtos/${itemId}`, input)

export async function previewBulk(input: BulkInput, signal?: AbortSignal): Promise<BulkResult> {
  return (await post(`${root}/produtos/lote/previa`, input, signal)).json()
}
export async function applyBulk(input: BulkInput): Promise<BulkResult> {
  return (await post(`${root}/produtos/lote`, input)).json()
}
export async function undoBulk(undo: BulkUndo): Promise<{ restored: number; kept: number }> {
  return (await post(`${root}/produtos/lote/desfazer`, undo)).json()
}

export type TermKind = 'tipos' | 'especies' | 'grupos'
type TermInput = Schema['TypeInput' | 'SpeciesInput' | 'GroupInput']
/** Cria (sem `id`) ou altera um tipo, uma espécie ou um grupo. Devolve o id gravado. */
export async function saveTerm(kind: TermKind, id: number | null, input: TermInput): Promise<number> {
  return (await (await post(id == null ? `${root}/${kind}` : `${root}/${kind}/${id}`, input)).json()).id
}
export const removeTerm = (kind: TermKind, id: number) => post(`${root}/${kind}/${id}/exclusao`)
export const orderGroups = (ids: number[]) => post(`${root}/grupos/ordem`, { ids })

/** A tabela de Críticos ainda não usa esta escolha: por enquanto ela só fica gravada. */
export const restockModes: { value: RestockMode; label: string; hint: string }[] = [
  { value: 'Automatic', label: 'Automática', hint: 'O Fiora decide pelo consumo.' },
  { value: 'Always', label: 'Sempre acompanhar', hint: 'Avisa mesmo com pouco uso do produto.' },
  { value: 'OnDemand', label: 'Sob demanda', hint: 'Só compra quando alguém pede.' },
]
export const restockLabel = (mode: RestockMode) => restockModes.find(m => m.value === mode)?.label ?? mode
const basisLabels: Record<TypeBasis, string> = {
  Saved: 'gravado', Species: 'pela espécie do MV', Catalog: 'pela categoria do catálogo', Name: 'pelo nome', None: 'sem sugestão',
}
export const basisLabel = (basis: TypeBasis) => basisLabels[basis]
