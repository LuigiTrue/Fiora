// Projeções de leitura dos modelos de backend/Models. A consulta de consumo já tem contrato HTTP.
import type { components } from '@/api/schema'

export type ConsumptionRow = Required<components['schemas']['ConsumptionItemRow']>
export type ConsumptionOverview = components['schemas']['ConsumptionOverview']
export type BatchStock = { batch: string; validity: string | null; locations: { locationId: string; quantity: number }[] }
export type ProductStock = { code: string; name: string; unit: string; itemType: number; totalStock: number; batches: BatchStock[] }
export type InventoryLine = { code: string; unitPrice: number | null; value: number | null; minimum: number | null; maximum: number | null; status: string }
export type Criticality = 0 | 1 | 2 | null
type ItemReference = Pick<ProductStock, 'code' | 'name' | 'unit' | 'itemType'> & { itemId: number }
export type ItemCriticality = { item: ItemReference; version: number; criticality: Criticality }
export type CriticalityChange = { itemId: number; changedAt: string; previousCriticality: Criticality; currentCriticality: Criticality; changedByUserId: string; reason: string | null }
export type AbcResult = {
  total: number; partial: boolean
  products: { code: string; name: string; value: number | null; class: string | null; rank: number | null; share: number | null; cumulative: number | null; matrixGroup: string }[]
  classes: { class: string; count: number; value: number; share: number | null }[]
}
export type ExpiryHorizon = {
  asOf: string; updated: string | null
  lots: { lot: { code: string; name: string; unit: string; batchNumber: string; expiry: string; stock: number; recordedDays: number; projectedUse: number | null; quantityAtRisk: number }; unitPrice: number | null; value: number | null }[]
}
export type TransferRow = { balanceId: number; code: string; name: string; unit: string; batchNumber: string; expiry: string; source: string; destination: string; quantity: number }
export type ConsumptionDay = { date: string; quantity: number | null; average7: number | null; average30: number | null }
export type ConsumptionHistory = { item: ConsumptionRow; through: string; days: ConsumptionDay[] }

export interface StockItemsData {
  reference: string
  products: ProductStock[]
  lines: InventoryLine[]
  histories: ConsumptionHistory[]
  locations: Record<string, string>
}
export interface StockAnalysisData {
  reference: string
  month: string
  overview: Omit<Required<ConsumptionOverview>, 'history' | 'rows'> & {
    history: Required<components['schemas']['ConsumptionMonth']>[]
    rows: { items: ConsumptionRow[]; pageSize: number; pageNumber: number; totalCount: number }
  }
  histories: ConsumptionHistory[]
  abc: AbcResult
  xyz: ItemCriticality[]
  audit: CriticalityChange[]
  horizon: ExpiryHorizon
  transfers: TransferRow[]
}
