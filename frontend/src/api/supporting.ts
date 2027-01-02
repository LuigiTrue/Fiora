import { post } from './client'
import type { components } from './schema'
import type { Person, Receipt } from './autentique'

export type QuotationAnalysis = components['schemas']['QuotationAnalysis']
export type EntryAnalysis = components['schemas']['EntryAnalysis']
/** Entrada da NF no Soul MV, registrada na Captura: código, SCs e quem deu a entrada. */
export type InvoiceEntry = components['schemas']['InvoiceEntryView']
export type SupportingBox = components['schemas']['SupportingBox']
export type SupportingKind = 'cotacao' | 'entrada'

function form(pdf: Uint8Array<ArrayBuffer>, metadata: object, name = 'documento.pdf') {
  const body = new FormData()
  body.append('pdf', new Blob([pdf], { type: 'application/pdf' }), name)
  body.append('metadata', JSON.stringify(metadata))
  return body
}

export async function analyzeQuotation(pdf: Uint8Array<ArrayBuffer>, input: { cnpj?: string; supplier?: string; quotation?: string },
  signal?: AbortSignal): Promise<QuotationAnalysis> {
  return (await post('/api/documentos-apoio/cotacao/analise', form(pdf, input), signal)).json()
}

export async function analyzeEntry(pdf: Uint8Array<ArrayBuffer>, input: { number?: string; cnpj?: string },
  signal?: AbortSignal): Promise<EntryAnalysis> {
  return (await post('/api/documentos-apoio/entrada/analise', form(pdf, input), signal)).json()
}

/** Grava a entrada da NF. Sem SC, só com `withoutSolicitation`. Salvar de novo substitui a anterior. */
export async function saveEntry(input: components['schemas']['InvoiceEntryInput'], signal?: AbortSignal): Promise<InvoiceEntry> {
  return (await post('/api/documentos-apoio/entrada', input, signal)).json()
}

export async function findEntry(key: string, signal?: AbortSignal): Promise<InvoiceEntry | undefined> {
  const response = await post('/api/documentos-apoio/entrada/consulta', { key }, signal)
  return response.status === 204 ? undefined : response.json()
}

export async function extractPages(pdf: Uint8Array<ArrayBuffer>, pages: number[], signal?: AbortSignal) {
  const response = await post('/api/documentos-apoio/paginas', form(pdf, { pages }), signal)
  return new Uint8Array(await response.arrayBuffer())
}

export async function sendSupporting(pdf: Uint8Array<ArrayBuffer>, input: { kind: SupportingKind; key: string; title: string;
  sandbox: boolean; signer: Person; box: SupportingBox }, signal?: AbortSignal): Promise<Receipt> {
  return (await post('/api/documentos-apoio/envios', form(pdf, input, input.kind + '.pdf'), signal)).json()
}

export async function supportingRegistered(kind: SupportingKind, key: string, signal?: AbortSignal): Promise<Receipt | undefined> {
  const response = await post('/api/documentos-apoio/registro', { kind, key }, signal)
  return response.status === 204 ? undefined : response.json()
}

export async function checkSupporting(kind: SupportingKind, key: string, sandbox: boolean, signal?: AbortSignal): Promise<Receipt> {
  return (await post('/api/documentos-apoio/conferir', { kind, key, sandbox }, signal)).json()
}

export async function supportingVersion(kind: SupportingKind, key: string, signal?: AbortSignal) {
  const response = await post('/api/documentos-apoio/versao', { kind, key }, signal)
  if (response.status !== 204) return new Uint8Array(await response.arrayBuffer())
}
