import { request } from './client'
import type { components } from './schema'

type Schema = components['schemas']
export type ArrivalStatus = Schema['ArrivalStatus']
export type ArrivalLine = Schema['ArrivalLine']
export type ArrivalEntry = Schema['ArrivalEntry']
export type ArrivalStage = Schema['ArrivalStage']
export type ArrivalSupplier = Schema['ArrivalSupplier']
export type ArrivalOverview = Schema['ArrivalOverview']

// Chegada dos produtos dos pedidos aprovados, pelo Registro de Produtos das NFs. Sem pedido, abre o aprovado mais recente.
export const readArrivals = async (request_: string | null, signal?: AbortSignal): Promise<ArrivalOverview> =>
  (await request(request_ ? `/api/compras/acompanhamento?pedido=${encodeURIComponent(request_)}` : '/api/compras/acompanhamento', { signal })).json()
