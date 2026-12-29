import { post, request } from './client'
import type { components } from './schema'
import type { Result } from '@/features/capture/workflow'

export type Person = components['schemas']['Responsible']
export type Settings = components['schemas']['SigningSettings']
export type Receipt = components['schemas']['SigningReceipt']
export type Draft = { title: string; signers: Person[]; sandbox: boolean }

export async function settings(signal: AbortSignal): Promise<Settings> {
  return (await request('/api/autentique/configuracao', { signal })).json()
}
export const saveDefaults = (signers: Person[], signal: AbortSignal) =>
  post('/api/autentique/configuracao', { signers }, signal)

export async function send(result: Pick<Result, 'key' | 'processed'>, draft: Draft, signal: AbortSignal): Promise<Receipt> {
  if (!result.processed) throw new Error('Gere os atestos antes de enviar.')
  const { pdf, regions } = result.processed
  const body = new FormData()
  body.append('pdf', new Blob([pdf], { type: 'application/pdf' }), 'atesto.pdf')
  body.append('metadata', JSON.stringify({ key: result.key, regions, ...draft }))
  return (await post('/api/autentique/envios', body, signal)).json()
}

export async function check(key: string, sandbox: boolean, signal: AbortSignal): Promise<Receipt> {
  return (await post('/api/autentique/conferir', { key, sandbox }, signal)).json()
}

// Leitura local no Fiora. A conferência externa continua sendo uma ação explícita.
export async function registered(chave: string, signal: AbortSignal): Promise<Receipt | undefined> {
  const response = await post('/api/autentique/registro', { chave }, signal)
  return response.status === 204 ? undefined : response.json()
}
