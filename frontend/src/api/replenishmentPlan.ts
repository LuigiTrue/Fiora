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

export async function loadDailyPlan(signal?: AbortSignal): Promise<DailyPlan> {
  const data = await (await request('/api/reposicao/diaria', { signal })).json() as DailyPlan
  if (!Array.isArray(data.sites) || !data.consumption) throw new Error('A sugestão de reposição veio incompleta. Atualize a página.')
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
  NoConsumption: 'Sem consumo', UnitMismatch: 'Conferir unidade',
}
/** Tom do estado: crítico quando falta saldo em todas as origens; atenção quando há algo a fazer. */
export const statusTone: Record<ReplenishmentStatus, 'critical' | 'warning' | 'regular' | 'neutral'> = {
  NoStock: 'critical', Partial: 'critical', Replenish: 'warning', UnitMismatch: 'warning', Separated: 'regular', Stocked: 'regular',
  NoConsumption: 'neutral',
}
/** Ordem das origens: o 1059 primeiro, depois a CAF, o Almoxarifado e o que aguarda tipo. */
export const sourceOrder = ['1059', '999', '996', '']
/** Separar no 1059; pedir à CAF e ao Almoxarifado. */
export const doneLabel = (source: string | null) => source === '1059' ? 'Separado' : 'Solicitado'
export const needsWork = (p: DailyProduct) => p.lines.length > 0 || p.shortfall > 0
