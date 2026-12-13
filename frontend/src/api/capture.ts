import { post } from './client'
import type { components } from './schema'

export type Invoice = components['schemas']['CapturedInvoice']

export async function capture(chave: string, signal: AbortSignal): Promise<Invoice> {
  return (await post('/api/notas-fiscais/captura', { chave }, signal)).json()
}
