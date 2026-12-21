import { post, request } from './client'
import type { components } from './schema'

type Schema = components['schemas']
export type SolicitationOverview = Schema['SolicitationOverview']
export type Solicitation = Schema['SolicitationView']
export type SolicitationImport = Schema['SolicitationImport']
export type SolicitationCheck = Schema['SolicitationCheckResult']

const base = '/api/compras/solicitacoes'
/** Solicitações de compra do Soul MV lidas das pastas de cotação. Sem `all`, só as abertas e parciais. */
export const readSolicitations = async (all: boolean, signal?: AbortSignal): Promise<SolicitationOverview> =>
  (await request(all ? `${base}?todas=true` : base, { signal })).json()
export const sweepSolicitations = async (): Promise<SolicitationImport> => (await post(`${base}/drive`)).json()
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
