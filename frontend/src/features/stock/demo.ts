import type { AbcResult, BatchStock, ConsumptionHistory, StockAnalysisData, StockItemsData, ConsumptionOverview, ConsumptionRow, Criticality, CriticalityChange, ExpiryHorizon, InventoryLine, ItemCriticality, ProductStock, TransferRow } from './contracts'

export const reference = '2026-11-30'
export const locations: Record<string, string> = { '996': 'Almoxarifado', '997': 'Farmácia Central', '999': 'CAF', '1040': 'Centro Cirúrgico' }
const batch = (batch: string, validity: string | null, balances: [string, number][]): BatchStock =>
  ({ batch, validity, locations: balances.map(([locationId, quantity]) => ({ locationId, quantity })) })

// IStockJsonService.GetAllAsync: um produto, vários lotes, saldos por local.
export const products: ProductStock[] = [
  { code: 'MED-0234', name: 'Soro fisiológico 500 mL', unit: 'fr', itemType: 6, totalStock: 1480, batches: [
    batch('SF-2612', '2026-12-10', [['997', 380], ['1040', 120]]), batch('SF-2705', '2027-05-18', [['997', 980]])] },
  { code: 'MAT-0182', name: 'Compressa estéril', unit: 'pct', itemType: 7, totalStock: 52, batches: [batch('CE-2704', '2027-04-12', [['997', 40], ['1040', 12]])] },
  { code: 'HIG-0046', name: 'Detergente hospitalar', unit: 'L', itemType: 11, totalStock: 360, batches: [batch('DH-2701', '2027-01-14', [['996', 240], ['999', 120]])] },
  { code: 'EPI-0113', name: 'Máscara PFF2', unit: 'un', itemType: 9, totalStock: 240, batches: [batch('PF-2710', '2027-10-22', [['996', 240]])] },
  { code: 'CME-0081', name: 'Indicador químico classe 5', unit: 'un', itemType: 20, totalStock: 0, batches: [] },
  { code: 'MAT-0316', name: 'Campo cirúrgico estéril', unit: 'un', itemType: 7, totalStock: 96, batches: [batch('CC-2702', '2027-02-19', [['1040', 96]])] },
]
const [saline, gauze, cleaner, mask, indicator, drape] = products
// Inventário executivo: preços e valores do espelho, independentes do valor consumido.
export const lines: InventoryLine[] = [
  { code: saline.code, unitPrice: 6, value: 8880, minimum: 400, maximum: 1800, status: 'Saudável' },
  { code: gauze.code, unitPrice: 2, value: 104, minimum: 60, maximum: 480, status: 'Reposição' },
  { code: cleaner.code, unitPrice: 5.5, value: 1980, minimum: 90, maximum: 300, status: 'Acima do máximo' },
  { code: mask.code, unitPrice: 4, value: 960, minimum: 100, maximum: 800, status: 'Saudável' },
  { code: indicator.code, unitPrice: 10, value: 0, minimum: 20, maximum: 100, status: 'Ruptura' },
  { code: drape.code, unitPrice: null, value: null, minimum: null, maximum: null, status: 'Sem mínimo' },
]
function consumption(p: ProductStock, itemId: number, fields: Omit<ConsumptionRow, 'code' | 'name' | 'unit' | 'itemId'>): ConsumptionRow {
  return { code: p.code, name: p.name, unit: p.unit, itemId, ...fields }
}
const consumptionRows = [
  consumption(drape, 106, { quantity: 54, average: 3, days: 18, complete: false, price: null, priceSource: null, priceMonth: null, previousQuantity: null, variation: null, value: null }),
  consumption(gauze, 102, { quantity: 600, average: 20, days: 30, complete: true, price: 2, priceSource: 'Financial', priceMonth: '2026-11-01', previousQuantity: 500, variation: 20, value: 1200 }),
  consumption(cleaner, 103, { quantity: 200, average: 6.667, days: 30, complete: true, price: 5.5, priceSource: 'Financial', priceMonth: '2026-11-01', previousQuantity: 250, variation: -20, value: 1100 }),
  consumption(indicator, 105, { quantity: 10, average: .333, days: 30, complete: true, price: 10, priceSource: 'Financial', priceMonth: '2026-11-01', previousQuantity: 10, variation: 0, value: 100 }),
  consumption(mask, 104, { quantity: 100, average: 3.333, days: 30, complete: true, price: 4, priceSource: 'Financial', priceMonth: '2026-11-01', previousQuantity: 125, variation: -20, value: 400 }),
  consumption(saline, 101, { quantity: 1200, average: 40, days: 30, complete: true, price: 6, priceSource: 'Financial', priceMonth: '2026-11-01', previousQuantity: 1000, variation: 20, value: 7200 }),
]
export const overview = {
  month: '2026-11-01', rows: { items: consumptionRows, pageNumber: 1, pageSize: 25, totalCount: 6 },
  history: [
    { month: '2026-08-01', itemCount: 5, pricedItems: 5, partialItems: 0, knownValue: 7900 },
    { month: '2026-09-01', itemCount: 6, pricedItems: 6, partialItems: 0, knownValue: 8500 },
    { month: '2026-10-01', itemCount: 6, pricedItems: 5, partialItems: 0, knownValue: 8975 },
    { month: '2026-11-01', itemCount: 6, pricedItems: 5, partialItems: 1, knownValue: 10000 },
  ],
} satisfies ConsumptionOverview

function ranked(product: ProductStock, rank: number | null, group: string | null, value: number | null, share: number | null, cumulative: number | null, matrixGroup: string) {
  return { code: product.code, name: product.name, rank, class: group, value, share, cumulative, matrixGroup }
}
export const abc: AbcResult = { total: 10000, partial: true,
  classes: [{ class: 'A', count: 2, value: 8400, share: 84 }, { class: 'B', count: 1, value: 1100, share: 11 }, { class: 'C', count: 2, value: 500, share: 5 }],
  products: [ranked(saline, 1, 'A', 7200, 72, 72, 'AZ'), ranked(gauze, 2, 'A', 1200, 12, 84, 'AY'),
    ranked(cleaner, 3, 'B', 1100, 11, 95, 'BX'), ranked(mask, 4, 'C', 400, 4, 99, 'CY'), ranked(indicator, 5, 'C', 100, 1, 100, 'CZ'),
    ranked(drape, null, null, null, null, null, 'Sem ABC')] }
function classified(p: ProductStock, itemId: number, criticality: Criticality): ItemCriticality {
  const { code, name, itemType, unit } = p
  return { item: { itemId, code, name, itemType, unit }, criticality, version: criticality == null ? 0 : 1 }
}
export const xyz = [classified(drape, 106, null), classified(gauze, 102, 1), classified(cleaner, 103, 0), classified(indicator, 105, 2), classified(mask, 104, 1), classified(saline, 101, 2)]
export const audit: CriticalityChange[] = xyz.filter(x => x.criticality !== null).map(x => ({
  itemId: x.item.itemId, changedAt: '2026-11-09T13:30:00Z', changedByUserId: 'farmacia-demo', previousCriticality: null, currentCriticality: x.criticality, reason: 'Revisão do catálogo assistencial.',
}))
export const horizon: ExpiryHorizon = { asOf: reference, updated: '2026-11-30T18:00:00Z', lots: [
  { lot: { code: saline.code, name: saline.name, unit: saline.unit, batchNumber: 'SF-2612', expiry: '2026-12-10', stock: 500, recordedDays: 360, projectedUse: 100, quantityAtRisk: 400 }, unitPrice: 6, value: 2400 },
  { lot: { code: cleaner.code, name: cleaner.name, unit: cleaner.unit, batchNumber: 'DH-2701', expiry: '2027-01-14', stock: 360, recordedDays: 360, projectedUse: 270, quantityAtRisk: 90 }, unitPrice: 5.5, value: 495 },
  { lot: { code: drape.code, name: drape.name, unit: drape.unit, batchNumber: 'CC-2702', expiry: '2027-02-19', stock: 96, recordedDays: 100, projectedUse: 81, quantityAtRisk: 15 }, unitPrice: null, value: null },
] }
export const transfers: TransferRow[] = [
  { balanceId: 81, code: cleaner.code, name: cleaner.name, unit: 'L', batchNumber: 'DH-2701', expiry: '2027-01-14', source: 'Almoxarifado', destination: 'Limpeza', quantity: 240 },
  { balanceId: 82, code: cleaner.code, name: cleaner.name, unit: 'L', batchNumber: 'DH-2701', expiry: '2027-01-14', source: 'CAF', destination: 'Limpeza', quantity: 120 },
]

// Recorte dos últimos dias de GetItemAsync. A resposta completa abrange 90 dias.
export const histories: ConsumptionHistory[] = consumptionRows.map(item => {
  const samples: Record<string, [number | null, number | null, number | null]> = {
    'MED-0234': [38, 42, 40], 'MAT-0182': [21, 20, 19], 'HIG-0046': [6, 8, 6],
    'EPI-0113': [3, 4, 3], 'CME-0081': [0, 1, 0], 'MAT-0316': [null, null, null],
  }
  return { item, through: reference, days: samples[item.code].map((quantity, i) => ({
    date: '2026-11-' + (28 + i), quantity, average7: quantity == null ? null : item.average,
    average30: i === 2 && item.complete ? item.average : null,
  })) }
})

export const itemsDemo = { reference, products, lines, histories, locations } satisfies StockItemsData
export const analysisDemo = { reference, month: overview.month, overview, histories, abc, xyz, audit, horizon, transfers } satisfies StockAnalysisData
