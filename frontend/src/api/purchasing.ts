import { post, request } from './client'
import type { components } from './schema'

type Schema = components['schemas']
// Os registros C# sempre enviam todos os campos; o OpenAPI gerado apenas não os marca como obrigatórios.
export type OrderSummary = Required<Schema['OrderSummaryDto']>
export type Stage = Required<Schema['StageDto']>
export type MonthTotal = Required<Schema['MonthTotalDto']>
export type OrderLine = Omit<Required<Schema['OrderLineDto']>, 'history'> & { history: (MonthTotal | null)[] }
export type PendingItem = Required<Schema['PendingItemDto']>
/** Estoque que faz o próprio pedido de algum produto (marcado em Configurações → Estoques). */
export type Sector = Required<Schema['SectorDto']>
/** Produto pedido pelo setor. `stocks` traz os códigos dos estoques; fica vazio em pedidos antigos, que só guardavam o nome do setor. */
export type SectorItem = Required<Schema['SectorItemDto']>
/** Produto cujo tipo ou marcação de estoque mudou depois da criação do pedido. `from` e `to` são seções: o id do tipo, −1 (sem tipo) ou −5 (pedido pelo setor). */
export type ConfigChange = Required<Schema['ConfigChangeDto']>
/** Tipo do cadastro que este pedido pode usar. `active` falso: não recebe mais produtos. */
export type OrderType = Required<Schema['OrderTypeDto']>
/** SC que aprova a sugestão: os produtos que estão nela ficam confirmados. */
export type LinkedSolicitation = Required<Schema['LinkedSolicitation']>
export type Order = Omit<Required<Schema['OrderDto']>, 'stages' | 'lines' | 'unclassified' | 'sectors' | 'sectorItems' | 'pendingStocks' | 'configChanges' | 'types' | 'solicitations'> &
  { solicitations: LinkedSolicitation[]; stages: Stage[]; lines: OrderLine[]; unclassified: PendingItem[]; sectors: Sector[]; sectorItems: SectorItem[]; pendingStocks: Required<Schema['PendingStockDto']>[]; configChanges: ConfigChange[]; types: OrderType[] }
/** Estoque por local, últimas entradas com nota e SCs em aberto do produto, com a família somada. */
export type ItemContext = Omit<Required<Schema['ItemContext']>, 'stocks' | 'entries' | 'solicitations'> &
  { stocks: Required<Schema['ItemStock']>[]; entries: Required<Schema['ItemEntry']>[]; solicitations: Required<Schema['ItemSolicitation']>[] }
export type Receipt = { number: string; ordered: number; received: number; due: string | null }
export type ProjectedDay = { date: string; incoming: number; loss: number; balance: number; unmet: number; simulated: number | null; simulatedUnmet: number | null }
export type Calculation = {
  reference: string; abc: string | null; abcAnalysis: string | null; xyz: string | null
  price: number | null; priceMonth: string | null; demand: number | null; reserve: number | null; target: number | null
  stock: number | null; incoming: number | null; net: number | null; packs: number | null; suggested: number | null; expired: number | null
  kits: { exchange: number; recomposition: number; types: string[]; lots: { location: string; batch: string }[] } | null
  position: Schema['PositionContext'] | null
  /** Nome atual de cada estoque dos lotes (Configurações → Estoques). */
  stockNames?: Record<string, string> | null
  protection: (Omit<Required<Schema['Protection']>, 'pattern' | 'reserve'> & { pattern: Required<Schema['DemandProfile']>; reserve: number | null }) | null
  shortage: string | null; incompleteData: boolean; alerts: string[]
  policy: { horizon: number; lead: number | null; safety: number; percent: boolean; lag: number; serviceLevel: boolean }
  forecast: { rate: number | null; window: number | null; reason: string; limited: boolean }
  evidence: { pack: number | null; minimum: number; ordersChecked: boolean; stockChecked: boolean; replaceStock: boolean; by: string | null; at: string | null; receipts: Receipt[] }
  history: { date: string; quantity: number }[]
  lots: { location: string; batch: string; expiry: string; quantity: number; eligible: boolean }[]
  projection: ProjectedDay[]
}

const base = '/api/compras/pedidos'
const json = async <T>(response: Response) => (await response.json()) as T

export const listOrders = async (signal: AbortSignal) => json<OrderSummary[]>(await request(base, { signal }))
export const openOrder = async (id: string, signal: AbortSignal) => json<Order>(await request(`${base}/${id}`, { signal }))
export const orderItem = async (id: string, itemId: number, version: number, signal: AbortSignal) =>
  json<Calculation>(await request(`${base}/${id}/itens/${itemId}?versao=${version}`, { signal }))
export const itemContext = async (id: string, itemId: number, signal: AbortSignal) =>
  json<ItemContext>(await request(`${base}/${id}/itens/${itemId}/contexto`, { signal }))

export const createOrder = async (input: { id: string; description: string; reference: string; notes: string; transfersCheckedAt: string }) => json<Order>(await post(base, input))
export const recalculate = async (id: string, version: number) => json<Order>(await post(`${base}/${id}/recalcular`, { version }))
export const recalculateStage = async (id: string, section: number, input: { version: number; lead: number | null; safety: number; percent: boolean; lag: number; serviceLevel: boolean }) =>
  json<Order>(await post(`${base}/${id}/etapas/${section}`, input))
export const finishStage = async (id: string, section: number, version: number) => json<Order>(await post(`${base}/${id}/etapas/${section}/conclusao`, { version }))
export const saveReview = async (id: string, version: number, quantities: Record<number, number>, approve: boolean, keepalive = false) =>
  json<Order>(await post(`${base}/${id}/revisao`, { version, quantities, approve }, undefined, keepalive))
export const adjust = async (id: string, itemId: number, version: number, approved: number, reason: string) =>
  json<Order>(await post(`${base}/${id}/itens/${itemId}/ajuste`, { version, approved, reason }))
/** Grava o tipo no cadastro do produto e o leva à parte do pedido desse tipo. */
export const classify = async (id: string, itemId: number, version: number, typeId: number) =>
  json<Order>(await post(`${base}/${id}/itens/${itemId}/tipo`, { version, typeId }))
export const applyConfiguration = async (id: string, version: number) => json<Order>(await post(`${base}/${id}/configuracao`, { version }))
export const verify = async (id: string, itemId: number, input: { version: number; pack: number | null; minimum: number; ordersChecked: boolean; stockChecked: boolean; receipts: Receipt[] }) =>
  json<Order>(await post(`${base}/${id}/itens/${itemId}/conferencia`, { ...input, pack: input.pack ?? undefined, receipts: input.receipts.map(r => ({ ...r, due: r.due ?? undefined })) }))
/** Lê a SC do PDF, guarda e vincula à sugestão. Vale também depois de concluída a revisão. */
export async function linkSolicitation(id: string, file: File, quotation: string) {
  const body = new FormData()
  body.append('pdf', file)
  if (quotation) body.append('quotation', quotation)
  return json<Order>(await post(`${base}/${id}/solicitacoes`, body))
}
export const unlinkSolicitation = async (id: string, solicitationId: number) => json<Order>(await post(`${base}/${id}/solicitacoes/${solicitationId}/exclusao`))
/** Apaga a sugestão com os cálculos dela. SCs e entregas ficam como estão. */
export const deleteOrder = (id: string) => post(`${base}/${id}/exclusao`)
