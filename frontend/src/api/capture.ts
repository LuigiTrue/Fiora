import { post } from './client'
import type { components } from './schema'

export type Invoice = components['schemas']['CapturedInvoice']

export async function capture(chave: string, signal: AbortSignal): Promise<Invoice> {
  return (await post('/api/notas-fiscais/captura', { chave }, signal)).json()
}

export type InvoicePdf = components['schemas']['InvoicePdf']
/** Lê a nota de um PDF escolhido, sem consultar o Portal Danfe. Sem texto legível, `chave` volta vazia e precisa ser digitada. */
export async function readInvoicePdf(pdf: Blob, chave: string | undefined, signal: AbortSignal): Promise<InvoicePdf> {
  const body = new FormData()
  body.append('Pdf', pdf, 'nota.pdf')
  if (chave) body.append('Chave', chave)
  return (await post('/api/notas-fiscais/arquivo', body, signal)).json()
}
