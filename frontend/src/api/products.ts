import { ApiError, post, request } from './client'
import type { components } from './schema'
import type { DashboardRules, Fields, HomePanel } from './dashboard'

type Schema = components['schemas']

export type ProductHit = Fields<Schema['ProductHit'], 'masterCode' | 'masterName'>
export type SheetStatus = Schema['SheetStatus']
export type AlertKind = Schema['AlertKind']
export type AlertLevel = Schema['AlertLevel']
export type LotState = Schema['LotState']
export type SheetPrice = Fields<Schema['SheetPrice']>
export type SheetMember = Omit<Fields<Schema['SheetMember'], 'share'>, 'lastPurchase'> & { lastPurchase: SheetPrice | null }
export type SheetSuggestion = Fields<Schema['SheetSuggestion']>
export type SheetLocation = Fields<Schema['SheetLocation'], 'role'>
export type SheetLot = Fields<Schema['SheetLot'], 'expiry' | 'days'>
export type SheetMonth = Fields<Schema['SheetMonth'], 'quantity'>
export type SheetTrend = Fields<Schema['SheetTrend'], 'percent'>
export type SheetDay = Fields<Schema['SheetDay'], 'quantity'>
export type SheetSector = Fields<Schema['SheetSector']>
export type SheetPoint = Fields<Schema['SheetPoint']>
export type SheetEvent = Fields<Schema['SheetEvent'], 'reference'>
export type SheetOrder = Fields<Schema['SheetOrder']>
export type SheetRequest = Fields<Schema['SheetRequest'], 'quantity'>
export type SheetEntry = Fields<Schema['SheetEntry'], 'invoice'>
export type SheetAlert = Fields<Schema['SheetAlert'], 'quantity' | 'value' | 'date' | 'count' | 'reference' | 'target' | 'detail'>
export type SheetStock = Fields<Schema['SheetStock'], 'name'>
export type SheetPrices = Fields<Schema['SheetPrices'], 'average' | 'last' | 'lastOn' | 'previous' | 'previousOn' | 'variation'>

export type ProductSheet = {
  today: string
  product: Fields<Schema['SheetProduct'], 'abc' | 'xyz'>
  highlight: string | null
  status: SheetStatus
  rules: Omit<Fields<Schema['SheetRules'], 'defaultStock' | 'defaultStockName' | 'minimum' | 'minimumStock' | 'maximum' | 'pack' | 'sourceUnit' | 'targetUnit' | 'milliliters'>, 'stocks'> & { stocks: SheetStock[] }
  kpis: Omit<Fields<Schema['SheetKpis'], 'coverage' | 'ruptureOn' | 'value' | 'averageThrough'>, 'lastPurchase'> & { lastPurchase: SheetPrice | null }
  family: { members: SheetMember[]; shareDays: number; shareMonthly: boolean; suggestions: SheetSuggestion[] }
  locations: SheetLocation[]
  lots: SheetLot[]
  consumption: {
    months: SheetMonth[]
    monthlyAverage: number | null
    trend: SheetTrend | null
    days: SheetDay[]
    dailyAverage: number | null
    sectors: SheetSector[]
    sectorFrom: string | null
    sectorTo: string | null
  }
  projection: { available: boolean; rate: number; level: number; ruptureOn: string | null; points: SheetPoint[]; events: SheetEvent[] }
  purchases: { orders: SheetOrder[]; requests: SheetRequest[]; entries: SheetEntry[]; prices: SheetPrices }
  alerts: SheetAlert[]
  thresholds: DashboardRules
  freshness: HomePanel['freshness']
  editable: boolean
}

/** Ficha do mestre da família do código (com o filho em `highlight` quando o código é de um filho). Cálculo no servidor; código inexistente devolve null. */
export async function readSheet(code: string, signal: AbortSignal): Promise<ProductSheet | null> {
  try {
    return await (await request(`/api/estoque/produtos/${encodeURIComponent(code)}`, { signal })).json()
  } catch (error) {
    if (error instanceof ApiError && error.status === 404) return null
    throw error
  }
}

/** Até 12 produtos pelo código ou pelas palavras do nome. */
export async function searchProducts(term: string, signal: AbortSignal): Promise<ProductHit[]> {
  return (await request(`/api/estoque/produtos?busca=${encodeURIComponent(term)}`, { signal })).json()
}

/** Confirma a sugestão ou vincula manualmente o filho ao mestre (exige perfil de edição). */
export const confirmLink = (itemId: number, masterItemId: number) => post('/api/estoque/familias/vinculos', { itemId, masterItemId })
/** Recusa a sugestão ou desfaz o vínculo; o par não volta a ser sugerido. */
export const rejectLink = (itemId: number, masterItemId: number) => post('/api/estoque/familias/recusas', { itemId, masterItemId })
