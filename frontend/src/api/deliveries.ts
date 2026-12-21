import type { Period } from '@/lib/period'
import { post, request } from './client'
import type { components } from './schema'

type Schema = components['schemas']
export type DeliveryStatus = Schema['DeliveryStatus']
// O OpenAPI perde o nulo de enum opcional.
export type DeliveryRow = Omit<Schema['DeliveryRow'], 'marked'> & { marked: DeliveryStatus | null }
export type DeliveryOverview = Omit<Schema['DeliveryOverview'], 'rows'> & { rows: DeliveryRow[] }
export type DeliveryInput = Omit<Schema['DeliveryInput'], 'status'> & { status: DeliveryStatus | null }
export type DeliveryChange = Omit<Schema['DeliveryChange'], 'status'> & { status: DeliveryStatus | null }

const base = '/api/compras/entregas'
/** Itens das SCs emitidas no período, um por linha. */
export const readDeliveries = async ({ from, to }: Period, signal?: AbortSignal): Promise<DeliveryOverview> =>
  (await request(`${base}?de=${from}&ate=${to}`, { signal })).json()
export const saveDelivery = async (input: DeliveryInput): Promise<DeliveryRow> => (await post(base, input as Schema['DeliveryInput'])).json()
export const readDeliveryHistory = async (row: Pick<DeliveryRow, 'solicitationId' | 'code' | 'unit'>, signal?: AbortSignal): Promise<DeliveryChange[]> =>
  (await request(`${base}/historico?${new URLSearchParams({ solicitacao: String(row.solicitationId), codigo: row.code, unidade: row.unit })}`, { signal })).json()
