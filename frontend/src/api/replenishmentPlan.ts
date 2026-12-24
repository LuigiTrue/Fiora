import { post, request } from './client'
import type { components } from './schema'
import type { ProductKind } from './productTypes'

type Schema = components['schemas']
export type ReplenishmentStatus = NonNullable<Schema['ReplenishmentStatus']>
export type ReplenishmentLot = { batch: string; expiry: string | null; quantity: number }
export type PickView = Required<Schema['ReplenishmentPickView']>
/** Parte da reposição que vem de um estoque. Sem `source`, o produto precisa de tipo para saber se vai à CAF ou ao Almoxarifado. */
export type ReplenishmentLine = { source: string | null; quantity: number; lots: ReplenishmentLot[]; pick: PickView | null }
export type DailyProduct = Required<Omit<Schema['DailyProduct'], 'kind' | 'lines' | 'daily' | 'annual' | 'recent' | 'minimum' | 'coverage' | 'expiresBy'>> & {
  kind: ProductKind | null
  lines: ReplenishmentLine[]
  daily: number | null
  annual: number | null
  recent: number | null
  minimum: number | null
  coverage: number | null
  expiresBy: string | null
}
export type DailySite = { code: string; products: DailyProduct[] }
export type ConsumptionWindow = { from: string | null; through: string | null; months: number; recentMonths: number; partialMonths: number }
export type DailyPlan = {
  today: string
  mirrorAt: string | null
  coverageDays: number
  consumption: ConsumptionWindow
  sites: DailySite[]
  controlled: number
  direct: number
  editable: boolean
}
export type PickInput = { id: string; destination: string; source: string; itemId: number; unit: string; lots: { batch: string; quantity: number }[] }
/** Pedido do 1059 à CAF e ao Almoxarifado: `usable` e `coverage` são do 1059; `daily` soma o 997 e o 998. */
export type HubPlan = {
  today: string
  mirrorAt: string | null
  coverageDays: number
  consumption: ConsumptionWindow
  products: DailyProduct[]
  controlled: number
  direct: number
  editable: boolean
}
export type CoverageBands = { kind: ProductKind | null; empty: number; critical: number; attention: number; regular: number; noConsumption: number }
export type StockCoverage = { site: string; criticalBelow: number; regularFrom: number; kinds: CoverageBands[] }
/** Um dia num destino: `products` e `stocked` ficam nulos no dia sem espelho. */
export type SupplyDay = { day: string; site: string; products: number | null; stocked: number | null; fromHub: number; fromSuppliers: number }
export type PriorityProduct = {
  site: string; itemId: number; code: string; name: string; unit: string; coverage: number | null; status: ReplenishmentStatus
  need: number; shortfall: number
}
export type ReplenishmentIndicators = {
  today: string
  mirrorAt: string | null
  historyDays: number
  stocks: StockCoverage[]
  history: SupplyDay[]
  priorities: PriorityProduct[]
}

export type AlertKind = NonNullable<Schema['ReplenishmentAlertKind']>
export type AlertLevel = NonNullable<Schema['ReplenishmentAlertLevel']>
/** Lote citado num aviso; `left` é o que sobra no vencimento, no consumo atual. */
export type AlertLot = { batch: string; expiry: string | null; quantity: number; left: number | null }
/**
 * Um aviso de um produto num estoque. FEFO: `lots` saíram, `first` devia ter saído antes e `day` é o espelho da saída.
 * `amount` é o saldo fora do lugar ou o que sobra no vencimento; `rate`, o consumo diário da projeção.
 */
export type ReplenishmentAlert = {
  kind: AlertKind; level: AlertLevel; site: string; itemId: number; code: string; name: string; unit: string; lots: AlertLot[]
  first: AlertLot | null; day: string | null; amount: number | null; rate: number | null; checks: number | null; matches: number | null
}
export type ReplenishmentAlerts = {
  today: string; mirrorAt: string | null; usageDays: number; mirrorDays: number; expiryDays: number; accuracyDays: number
  accuracyTarget: number; review: number; alerts: ReplenishmentAlert[]
}

export async function loadDailyPlan(signal?: AbortSignal): Promise<DailyPlan> {
  const data = await (await request('/api/reposicao/diaria', { signal })).json() as DailyPlan
  if (!Array.isArray(data.sites) || !data.consumption) throw new Error('A sugestão de reposição veio incompleta. Atualize a página.')
  return data
}

/** Coberturas do 1059: o padrão é a semana. */
export const hubDays = { default: 7, min: 1, max: 30, presets: [5, 7, 10, 15] } as const

export async function loadHubPlan(days: number, signal?: AbortSignal): Promise<HubPlan> {
  const data = await (await request(`/api/reposicao/fracionamento?dias=${days}`, { signal })).json() as HubPlan
  if (!Array.isArray(data.products) || !data.consumption) throw new Error('O pedido do 1059 veio incompleto. Atualize a página.')
  return data
}

export async function loadIndicators(signal?: AbortSignal): Promise<ReplenishmentIndicators> {
  const data = await (await request('/api/reposicao/indicadores', { signal })).json() as ReplenishmentIndicators
  if (!Array.isArray(data.stocks) || !Array.isArray(data.history) || !Array.isArray(data.priorities))
    throw new Error('Os indicadores vieram incompletos. Atualize a página.')
  return data
}

export async function loadAlerts(signal?: AbortSignal): Promise<ReplenishmentAlerts> {
  const data = await (await request('/api/reposicao/avisos', { signal })).json() as ReplenishmentAlerts
  if (!Array.isArray(data.alerts)) throw new Error('Os avisos vieram incompletos. Atualize a página.')
  return data
}

export const savePick = (input: PickInput) => post('/api/reposicao/separacoes', input)
export const undoPick = (id: string) => post(`/api/reposicao/separacoes/${id}/exclusao`)

/** Estoques que recebem a reposição diária. */
export const destinations = ['997', '998'] as const
export type Destination = typeof destinations[number]
export const siteNames: Record<string, string> = {
  '997': 'Farmácia Central', '998': 'Farmácia do Centro Cirúrgico', '1059': 'Fracionamento', '999': 'CAF', '996': 'Almoxarifado',
}
/** "Fracionamento (1059)". */
export const siteLabel = (code: string) => siteNames[code] ? `${siteNames[code]} (${code})` : code
export const statusLabels: Record<ReplenishmentStatus, string> = {
  Replenish: 'Repor', Partial: 'Parcial', NoStock: 'Sem saldo', Separated: 'Separado', Stocked: 'Abastecido',
  NoConsumption: 'Sem consumo', UnitMismatch: 'Conferir unidade', Unavailable: 'Saldo parcial',
}
/** Tom do estado: crítico quando falta saldo em todas as origens; atenção quando há algo a fazer. */
export const statusTone: Record<ReplenishmentStatus, 'critical' | 'warning' | 'regular' | 'neutral'> = {
  NoStock: 'critical', Partial: 'critical', Replenish: 'warning', UnitMismatch: 'warning', Separated: 'regular', Stocked: 'regular',
  NoConsumption: 'neutral', Unavailable: 'neutral',
}
/** Ordem das origens: o 1059 primeiro, depois a CAF, o Almoxarifado e o que aguarda tipo. */
export const sourceOrder = ['1059', '999', '996', '']
/** Separar no 1059; pedir à CAF e ao Almoxarifado. */
export const doneLabel = (source: string | null) => source === '1059' ? 'Separado' : 'Solicitado'
export const needsWork = (p: DailyProduct) => p.lines.length > 0 || p.shortfall > 0
