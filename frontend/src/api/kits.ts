import { post, request } from './client'
import type { components } from './schema'

type Schema = components['schemas']
export type KitStock = Required<Schema['KitStock']>
export type KitPart = Required<Schema['KitPart']>
export type KitType = Omit<Required<Schema['KitTypeView']>, 'stocks' | 'components'> & { stocks: KitStock[]; components: KitPart[] }
export type KitSuggestion = { stocks: KitStock[]; components: KitPart[] }
export type ExpiringLot = Required<Schema['ExpiringLot']>
export type KitOverview = { today: string; window: number; types: KitType[]; suggestions: KitSuggestion[]; expiring: ExpiringLot[]; editable: boolean }
export type KitInput = { name: string; stocks: number[]; components: { itemId: number; quantity: number }[] }

const base = '/api/estoque/configuracoes/carrinhos'
// Carrinhos, maletas e kits: composição padrão confirmada e lotes que vencem nesses estoques.
export const readKits = async (signal?: AbortSignal): Promise<KitOverview> => (await request(base, { signal })).json()
export const saveKit = (id: number | null, input: KitInput) => post(id == null ? base : `${base}/${id}`, input)
export const removeKit = (id: number) => post(`${base}/${id}/exclusao`)
