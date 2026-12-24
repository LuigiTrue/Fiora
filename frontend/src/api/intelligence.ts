import { post, request } from './client'
import type { components } from './schema'

type Schema = components['schemas']
// Os registros C# sempre enviam todos os campos; o OpenAPI gerado apenas não os marca como obrigatórios.
export type SourceHealth = Required<Schema['SourceHealth']>
export type CheckExample = Required<Schema['CheckExample']>
export type QualityCheck = Required<Omit<Schema['QualityCheck'], 'examples'>> & { examples: CheckExample[] }
export type UnitUse = Required<Schema['UnitUse']>
export type DataHealth = { asOf: string; sources: SourceHealth[]; checks: QualityCheck[]; units: UnitUse[] }

export async function dataHealth(signal: AbortSignal): Promise<DataHealth> {
  return (await request('/api/inteligencia/saude-dados', { signal })).json()
}

export type Criticality = Schema['XyzCriticality'] | null
export type Regularity = Schema['ConsumptionRegularity']
export type AbcClass = 'A' | 'B' | 'C'
export type DemandProfile = Required<Schema['DemandProfile']>
export type AbcXyzItem = Omit<Required<Schema['AbcXyzItem']>, 'criticality' | 'class' | 'regularity' | 'pattern'> & { class: AbcClass | null; regularity: Regularity; criticality: Criticality; pattern: DemandProfile | null }
// Padrão de demanda semanal (P4, Syntetos, Boylan e Croston).
export const patternNames: Record<NonNullable<DemandProfile['kind']>, string> = { Suave: 'Suave', Erratico: 'Errático', Intermitente: 'Intermitente', Irregular: 'Irregular', Esporadico: 'Esporádico' }
export const patternLabel = (p: DemandProfile | null | undefined) => p?.kind ? patternNames[p.kind] : 'Sem base'
export type AbcClassSummary = { class: AbcClass; count: number; value: number; share: number | null }
export type AbcXyz = {
  from: string; to: string; total: number; canEditCriticality: boolean
  months: { month: string; complete: boolean }[]
  emptyMonths: string[]
  classes: AbcClassSummary[]
  items: AbcXyzItem[]
}
export type CriticalityChange = { version: number; changedAt: string; changedBy: string; previous: Criticality; current: Criticality; reason: string | null }

export async function abcXyz(from: string | null, to: string | null, signal: AbortSignal): Promise<AbcXyz> {
  const query = new URLSearchParams()
  if (from) query.set('de', from)
  if (to) query.set('ate', to)
  return (await request(`/api/inteligencia/abc-xyz?${query}`, { signal })).json()
}

export async function criticalityHistory(itemId: number, signal: AbortSignal): Promise<CriticalityChange[]> {
  return (await request(`/api/inteligencia/criticidade/${itemId}/historico`, { signal })).json()
}

// Sem criticidade, o campo é omitido e o servidor o recebe como nulo, o que retira a classificação.
export async function setCriticality(itemId: number, criticality: Criticality, expectedVersion: number, reason: string): Promise<{ version: number; criticality: Criticality }> {
  return (await post(`/api/inteligencia/criticidade/${itemId}`, { criticality: criticality ?? undefined, expectedVersion, reason: reason || null })).json()
}

export type AccuracyReport = Schema['AccuracyReport']
export type AccuracyRow = Schema['AccuracyRow']
// P8: previsão do Fiora contra a regra da planilha, cobertura, giro, perda por validade e disponibilidade.
export async function readAccuracy(signal: AbortSignal): Promise<AccuracyReport> {
  return (await request('/api/inteligencia/acuracia', { signal })).json()
}

/** Criticidade XYZ: o que a falta do produto causa. */
export const criticalityLevels: { value: Criticality; title: string; detail: string }[] = [
  { value: 2, title: 'Z · Alta', detail: 'A falta compromete a assistência e não há substituto imediato.' },
  { value: 1, title: 'Y · Média', detail: 'A falta é contornável com substituto ou remanejamento.' },
  { value: 0, title: 'X · Baixa', detail: 'A falta não afeta a assistência.' },
  { value: null, title: 'Sem criticidade', detail: 'Retira a classificação atual.' },
]
export const criticalityLabel = (value: Criticality) => criticalityLevels.find(l => l.value === value)?.title ?? 'Sem criticidade'
