import { post, request } from './client'
import type { components } from './schema'

type Schema = components['schemas']
export type PositionOverview = Schema['PositionOverview']
export type PositionSummary = Schema['PositionSummary']

const base = '/api/importacoes/posicao'
// Posição mensal (R_POS_EST): conferência com o espelho do mesmo dia e hierarquia espécie → classe → subclasse.
export const readPosition = async (signal?: AbortSignal): Promise<PositionOverview> => (await request(base, { signal })).json()
export async function importPosition(file: File, date: string): Promise<PositionSummary> {
  const form = new FormData()
  form.append('arquivo', file)
  form.append('data', date)
  return (await post(base, form)).json()
}
