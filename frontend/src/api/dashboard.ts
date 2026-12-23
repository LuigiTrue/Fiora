import { request } from './client'
import type { components } from './schema'

type Schema = components['schemas']
/** Campos obrigatórios na resposta; os listados em `Nullable` podem vir nulos (o OpenAPI perde o nulo de enum opcional). */
export type Fields<T, Nullable extends keyof T = never> = { [K in keyof T]-?: K extends Nullable ? Exclude<T[K], undefined> | null : NonNullable<T[K]> }

export type Xyz = Schema['XyzCriticality']
/** Linha de Críticos ou de Sob demanda (nesta, sem `reason`). `ruptureOn` conta só o estoque de hoje, sem SC. */
export type CriticalProduct = Fields<Schema['CriticalProduct'], 'coverage' | 'ruptureOn' | 'abc' | 'xyz' | 'reason' | 'lastConsumption' | 'minimum' | 'minimumStock'>
export type RuptureProduct = Fields<Schema['RuptureProduct'], 'abc' | 'xyz'>
export type RuptureWindow = Fields<Schema['RuptureWindow']>
export type SlowProduct = Fields<Schema['SlowProduct'], 'value' | 'coverage' | 'lastConsumption' | 'expiringValue' | 'nextExpiry' | 'abc'>
export type TransferSuggestion = Fields<Schema['TransferSuggestion']>
export type DashboardRules = Fields<Schema['DashboardRules']>
/** Crítico retirado da lista: volta sozinho em `returnsOn`. */
export type DismissedProduct = { product: CriticalProduct; reason: string | null; by: string; at: string; returnsOn: string }
export type HomePanel = {
  today: string
  freshness: Fields<Schema['DashboardFreshness'], 'mirrorAt' | 'consumptionThrough' | 'sectorFrom' | 'sectorTo' | 'coverageFrom' | 'coverageTo'>
  rules: DashboardRules
  kpis: Fields<Schema['DashboardKpis'], 'idleValue'>
  critical: CriticalProduct[]
  /** Uso esporádico com pouco estoque: não conta como crítico. */
  onDemand: CriticalProduct[]
  dismissed: DismissedProduct[]
  rupture: RuptureProduct[]
  ruptureWindows: RuptureWindow[]
  slow: SlowProduct[]
  transfers: TransferSuggestion[]
}

/** Indicadores das outras áreas. `invoices` vem vazio para o perfil que não abre o acompanhamento de notas. */
export type AreaIndicators = Omit<Schema['AreaIndicators'], 'invoices'> & { invoices: Schema['InvoiceArea'] | null }
export async function readAreas(signal: AbortSignal): Promise<AreaIndicators> {
  return (await request('/api/inicio/areas', { signal })).json()
}

/** Painel do Início: todo o cálculo (cobertura, projeção, baixo giro e transferências) é feito no servidor. */
export async function readPanel(signal: AbortSignal): Promise<HomePanel> {
  return (await request('/api/inicio/painel', { signal })).json()
}
