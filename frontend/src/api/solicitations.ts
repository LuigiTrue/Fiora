import type { Period } from '@/lib/period'
import { post, request } from './client'
import type { components } from './schema'

type Schema = components['schemas']
export type SolicitationOverview = Schema['SolicitationOverview']
export type Solicitation = Schema['SolicitationView']
/** SC citada no comprovante de entrada de uma NF e ainda não importada. */
export type MissingSolicitation = Schema['MissingSolicitation']
export type SolicitationImport = Schema['SolicitationImport']
export type SolicitationCheck = Schema['SolicitationCheckResult']
export type SolicitationLine = Schema['SolicitationLineView']
export type SolicitationArrival = Schema['SolicitationArrival']
export type SolicitationSummary = Schema['SolicitationSummary']
export type SolicitationProductSearch = Schema['SolicitationProductSearch']

const base = '/api/compras/solicitacoes'
/** SCs do Soul MV emitidas no período (até 3 meses). Sem `all`, só as que ainda têm algo a receber ou a confirmar. */
export const readSolicitations = async ({ from, to }: Period, all: boolean, signal?: AbortSignal): Promise<SolicitationOverview> =>
  (await request(`${base}?de=${from}&ate=${to}${all ? '&todas=true' : ''}`, { signal })).json()
export const sweepSolicitations = async (): Promise<SolicitationImport> => (await post(`${base}/drive`)).json()
/** Lê do Drive as solicitações salvas no período (datas aaaa-mm-dd, até 93 dias). */
export const sweepPeriod = async (from: string, to: string): Promise<SolicitationImport> =>
  (await post(`${base}/drive/periodo`, { from, to })).json()

/** Itens das solicitações com o produto: pelos códigos (ficha do produto) ou pelo texto digitado (código ou descrição). */
export async function searchSolicitations(search: { text?: string; codes?: string[] }, signal?: AbortSignal): Promise<SolicitationProductSearch> {
  const query = new URLSearchParams()
  if (search.text) query.set('q', search.text)
  for (const code of search.codes ?? []) query.append('codigo', code)
  return (await request(`${base}/produtos?${query}`, { signal })).json()
}

/** "cotação 1234567" ou "cotações 1234567, 7654321": a mesma solicitação pode ser reaproveitada em várias cotações. */
export const quotationsLabel = (quotations: string[]) =>
  quotations.length === 0 ? '' : (quotations.length === 1 ? 'cotação ' : 'cotações ') + quotations.join(', ')

export const solicitationStatus: Record<string, string> = { Aberta: 'Em aberto', Parcial: 'Entrega parcial', 'A confirmar': 'A confirmar', Entregue: 'Entregue', Encerrada: 'Encerrada' }
export async function uploadSolicitation(file: File, quotation: string): Promise<SolicitationImport> {
  const body = new FormData()
  body.append('pdf', file)
  if (quotation) body.append('quotation', quotation)
  return (await post(`${base}/arquivo`, body)).json()
}
export const closeSolicitation = (id: number, close: boolean) => post(`${base}/${id}/${close ? 'encerramento' : 'reabertura'}`)

export const checkMarkers = { start: '--- Conferência com a solicitação de compra ---', end: '--- Fim da conferência ---' }
/** Confere a NF com a solicitação da cotação e registra a entrega. Repetir com a mesma chave substitui a conferência. */
export async function checkSolicitation(key: string, quotation: string, xml: string, signal?: AbortSignal): Promise<SolicitationCheck> {
  return (await post(`${base}/conferencia`, { key, quotation, xml }, signal)).json()
}
