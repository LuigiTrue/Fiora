import { post, request } from './client'
import type { components } from './schema'

type Schema = components['schemas']
export type SolicitationOverview = Schema['SolicitationOverview']
export type Solicitation = Schema['SolicitationView']
export type SolicitationImport = Schema['SolicitationImport']
export type SolicitationCheck = Schema['SolicitationCheckResult']
export type SolicitationLine = Schema['SolicitationLineView']
export type SolicitationArrival = Schema['SolicitationArrival']
export type SolicitationSummary = Schema['SolicitationSummary']
export type SolicitationTracking = Schema['SolicitationTracking']
export type SolicitationProductSearch = Schema['SolicitationProductSearch']

const base = '/api/compras/solicitacoes'
/** Solicitações de compra do Soul MV lidas das pastas de cotação. Sem `all`, só as abertas e parciais. */
export const readSolicitations = async (all: boolean, signal?: AbortSignal): Promise<SolicitationOverview> =>
  (await request(all ? `${base}?todas=true` : base, { signal })).json()
export const sweepSolicitations = async (): Promise<SolicitationImport> => (await post(`${base}/drive`)).json()
/** Lê do Drive as solicitações salvas no período (datas aaaa-mm-dd, até 93 dias). */
export const sweepPeriod = async (from: string, to: string): Promise<SolicitationImport> =>
  (await post(`${base}/drive/periodo`, { from, to })).json()

/** Chegada por solicitação: sem `id`, a mais atrasada da lista. Sem `all`, só as abertas e parciais. */
export async function readSolicitationTracking(id: number | null, all: boolean, signal?: AbortSignal): Promise<SolicitationTracking> {
  const query = new URLSearchParams()
  if (id != null) query.set('solicitacao', String(id))
  if (all) query.set('todas', 'true')
  return (await request(`${base}/acompanhamento?${query}`, { signal })).json()
}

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

export const solicitationStatus: Record<string, string> = { Aberta: 'Em aberto', Parcial: 'Entrega parcial', Entregue: 'Entregue', Encerrada: 'Encerrada' }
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
