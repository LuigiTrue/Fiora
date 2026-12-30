import { post, request } from './client'
import type { components } from './schema'

type Data = components['schemas']
export type OpmeInvoice = Data['OpmeInvoice']
export type OpmeSlip = Data['OpmeSlip']
export type OpmeSlipLink = Data['OpmeSlipLink']
export type OpmeReport = Data['OpmeReport']
export type OpmeTrace = Data['OpmeTrace']
export type OpmeSave = Data['OpmeSave']
export type OpmeCardInput = Data['OpmeCardInput']
export type OpmeSync = Data['OpmeSync']
export type OpmeSupplier = Data['OpmeSupplier']
export type OpmeKind = 'nota' | 'entrada' | 'saida' | 'checklist' | 'boleto'
export type OpmeDocument = Omit<Data['OpmeDocument'], 'kind'> & { kind: OpmeKind }
export type OpmeProcess = Omit<Data['OpmeProcess'], 'status' | 'missing' | 'documents'> & {
  status: 'andamento' | 'aguardando' | 'finalizado'
  missing: OpmeKind[]
  documents: OpmeDocument[]
}
export type OpmeCardPlan = Omit<Data['OpmeCardPlan'], 'status' | 'process'> & {
  /** `registro`: há registro sem cartão identificado; `encontrado`: cartão aberto desta nota feito em outro lugar. */
  status: 'pronto' | 'registro' | 'encontrado' | 'criado'
  process?: OpmeProcess
}
export type OpmeReportQuery = {
  kind: 'entrada' | 'saida'
  number?: string | null; cnpj?: string | null; patient?: string | null
  notice?: string | null; attendance?: string | null; lots: string[]
}

const batch = { files: 20, bytes: 18 * 1024 * 1024 }
/** A API lê até 30 arquivos e 21 MiB por pedido: a lista vai em lotes, na ordem. */
export function batches<T extends { size: number }>(files: T[]) {
  const lots: T[][] = []
  let bytes = 0
  for (const file of files) {
    const last = lots.at(-1)
    if (!last || last.length >= batch.files || bytes + file.size > batch.bytes) { lots.push([file]); bytes = file.size }
    else { last.push(file); bytes += file.size }
  }
  return lots
}

function pdfs(files: File[]) {
  const form = new FormData()
  for (const file of files) form.append('Pdfs', file, file.name)
  return form
}

export async function readInvoices(files: File[], signal?: AbortSignal): Promise<OpmeInvoice[]> {
  return (await post('/api/opme/notas', pdfs(files), signal)).json()
}
export async function readSlips(files: File[], signal?: AbortSignal): Promise<OpmeSlip[]> {
  return (await post('/api/opme/boletos', pdfs(files), signal)).json()
}
export async function linkSlips(invoices: OpmeInvoice[], slips: OpmeSlip[], signal?: AbortSignal): Promise<OpmeSlipLink[]> {
  return (await post('/api/opme/vinculos', {
    invoices: invoices.map(({ number, cnpj, issued, total, parts }) => ({ number, cnpj, issued, total, parts })),
    slips: slips.map(({ origin, number, amount, due, issued, cnpjs }) => ({ origin, number, amount, due, issued, cnpjs })),
  }, signal)).json()
}
export async function readReports(files: File[], query: OpmeReportQuery, signal?: AbortSignal): Promise<OpmeReport[]> {
  const form = pdfs(files)
  form.append('Metadata', JSON.stringify(query))
  return (await post('/api/opme/relatorios', form, signal)).json()
}

export async function processes(year: number, signal?: AbortSignal): Promise<OpmeProcess[]> {
  return (await request(`/api/opme/processos?ano=${year}`, { signal })).json()
}
export async function saveProcess(input: OpmeSave, signal?: AbortSignal): Promise<OpmeProcess> {
  return (await post('/api/opme/processos', input, signal)).json()
}
/** O que já existe desta nota: processo, envio para assinatura ou cartão da Captura. */
export async function trace(key: string, signal?: AbortSignal): Promise<Omit<OpmeTrace, 'process'> & { process?: OpmeProcess }> {
  return (await post('/api/opme/registro', { key }, signal)).json()
}

/** Desconsidera o envio da nota para assinatura e libera outro. `documentId` é o envio mostrado no aviso. */
export async function discardSending(key: string, documentId: string | undefined, signal?: AbortSignal): Promise<{ process?: OpmeProcess; warning?: string | null }> {
  return (await post('/api/opme/reenvio', { key, documentId }, signal)).json()
}

export async function prepareOpmeCard(key: string, signal?: AbortSignal): Promise<OpmeCardPlan> {
  return (await post('/api/opme/cartao/preparar', { key }, signal)).json()
}
export async function createOpmeCard(input: OpmeCardInput, signal?: AbortSignal): Promise<OpmeCardPlan> {
  return (await post('/api/opme/cartao', input, signal)).json()
}
export async function attachDocument(key: string, kind: OpmeKind, file: File, signal?: AbortSignal): Promise<OpmeProcess> {
  const form = new FormData()
  form.append('Pdf', file, file.name)
  form.append('Key', key)
  form.append('Kind', kind)
  form.append('Name', file.name)
  return (await post('/api/opme/anexos', form, signal)).json()
}
export async function syncProcess(key: string, signal?: AbortSignal): Promise<Omit<OpmeSync, 'process'> & { process: OpmeProcess }> {
  return (await post('/api/opme/sincronizar', { key }, signal)).json()
}

export async function suppliers(signal?: AbortSignal): Promise<OpmeSupplier[]> {
  return (await request('/api/opme/fornecedores', { signal })).json()
}
export async function saveSupplier(supplier: OpmeSupplier, signal?: AbortSignal): Promise<OpmeSupplier> {
  return (await post('/api/opme/fornecedores', supplier, signal)).json()
}
