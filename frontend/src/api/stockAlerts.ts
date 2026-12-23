import { post, request } from './client'
import type { components } from './schema'
import type { DashboardRules, HomePanel, Xyz } from './dashboard'

type Schema = components['schemas']
export type AttentionKind = Schema['AttentionKind']
export type AttentionDelivery = Schema['AttentionDelivery']
export type AttentionPrice = Schema['AttentionPrice']
export type AlertLimits = Schema['AlertLimits']
export type AwaitingEntryList = Schema['AwaitingEntryList']
// O OpenAPI perde o nulo de registro e de enum opcionais.
export type AttentionRow = Omit<Schema['AttentionRow'], 'delivery' | 'price' | 'xyz'> & {
  delivery: AttentionDelivery | null
  price: AttentionPrice | null
  xyz: Xyz | null
}
export type AttentionReport = Omit<Schema['AttentionReport'], 'rows' | 'rules' | 'freshness'> & {
  rows: AttentionRow[]
  rules: DashboardRules
  freshness: HomePanel['freshness']
}

/** Produtos que pedem atenção, com todas as ocorrências de cada um. As regras são do servidor. */
export async function readAttention(signal: AbortSignal): Promise<AttentionReport> {
  return (await request('/api/estoque/atencao', { signal })).json()
}

export async function readLimits(signal: AbortSignal): Promise<AlertLimits> {
  return (await request('/api/estoque/atencao/limites', { signal })).json()
}
export async function saveLimits(limits: AlertLimits): Promise<AlertLimits> {
  return (await post('/api/estoque/atencao/limites', limits)).json()
}

/** Produtos que já chegaram em NF do acompanhamento e esperam a entrada no sistema. Só para quem edita operações. */
export async function readAwaitingEntry(): Promise<AwaitingEntryList> {
  return (await request('/api/estoque/criticos/sem-entrada')).json()
}

/** Tira o produto da lista de críticos por 15 dias, para todos os usuários. */
export const dismissCritical = (itemId: number, reason: string) => post(`/api/estoque/criticos/${itemId}/retirada`, { reason: reason || null })
export const restoreCritical = (itemId: number) => post(`/api/estoque/criticos/${itemId}/retorno`)
