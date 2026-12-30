import type { Draft, Receipt } from '@/api/autentique'
import type { Invoice, InvoicePdf } from '@/api/capture'
import type { CardLink } from '@/api/trello'
import type { Destination } from './destination'
import { supplierName, type Documents } from './documents'
import type { Saved } from './storage'
import type { Layout } from './attestation/layout'
import type { generate } from './attestation/pdf'

/** De onde veio o PDF da nota em uso. */
export type Source = 'portal' | 'arquivo' | 'pasta'
/** Nota aberta na Captura. Fica só na memória da página: nada daqui vai para o navegador ou para o endereço. */
export type Result = {
  key: string
  /** O PDF escolhido pela pessoa pode não trazer emissão nem total. */
  invoice: Omit<Invoice, 'pdf' | 'xml' | 'emissao' | 'valorTotal'> & { emissao?: string | null; valorTotal?: number | null }
  source: Source
  fileName?: string
  additionalInfo?: string
  quotationNumber?: string
  /** Vencimentos lidos do PDF, quando não há XML. */
  due?: string[]
  files: Documents
  /** Nome da pasta e dos arquivos: fornecedor e número. */
  name: string
  saved?: Saved
  downloads?: boolean
  root?: Destination
  /** Subpastas da pasta padrão com o número da nota. */
  choices?: string[]
  /** Subpasta escolhida; vazio cria uma com o nome da nota. */
  selected?: string
  destination?: Destination
  warning?: string
  draft?: Layout
  documentTitle?: string
  signing?: Draft
  receipt?: Receipt
  uncertain?: boolean
  card?: CardLink
  processed?: Awaited<ReturnType<typeof generate>>
}

export const steps = [{ id: 'nota', label: '1. Nota fiscal' }, { id: 'assinatura', label: '2. Assinatura' },
  { id: 'documentos', label: '3. Cotação e entrada' }, { id: 'cartao', label: '4. Cartão no Trello' }] as const
export type StepId = typeof steps[number]['id']

export const sent = (item: Pick<Result, 'receipt'>) => item.receipt?.status === 'sent'
/** Etapa em que a nota abre: a primeira que falta. */
export const firstPending = (item: Result): StepId => item.card ? 'cartao' : sent(item) ? 'documentos' : item.processed ? 'assinatura' : 'nota'
/** Depois de gerar ou gravar algum arquivo, o nome não muda mais: os documentos ficariam separados. */
export const named = (item: Result) => !!item.destination || !!item.processed

export function start(key: string, invoice: Result['invoice'], files: Documents & { xml: Uint8Array<ArrayBuffer> }, name: string, source: Source): Result {
  const xml = new DOMParser().parseFromString(new TextDecoder().decode(files.xml), 'application/xml')
  return { key, invoice, files, name, source, additionalInfo: xml.getElementsByTagNameNS('*', 'infCpl')[0]?.textContent?.trim() }
}

/** Nota lida de um PDF escolhido pela pessoa. Sem XML e sem consulta ao portal, a situação fiscal fica em aberto. */
export function fromPdf(read: InvoicePdf & { chave: string }, pdf: Uint8Array<ArrayBuffer>, fileName: string): Result {
  const numero = read.numero ?? Number(read.chave.slice(25, 34))
  return { key: read.chave, source: 'arquivo', fileName, files: { pdf }, name: supplierName(read.fornecedor ?? '') + ' ' + numero,
    additionalInfo: read.informacoes ?? undefined, due: read.vencimentos,
    invoice: { fornecedor: read.fornecedor ?? '', numero, serie: read.serie ?? Number(read.chave.slice(22, 25)), cnpj: read.cnpj ?? read.chave.slice(6, 20),
      emissao: read.emissao, valorTotal: read.valorTotal, situacao: 'Sem consulta ao portal', irregular: false, originalFiscalVerificado: false, tracked: read.tracked ?? false } }
}

/** Troca só o PDF (e o XML, se veio) de uma nota já aberta. Os atestos anteriores eram do arquivo antigo. */
export function replaceFile(item: Result, next: Result): Result {
  const known = item.invoice.fornecedor ? item.invoice : { ...item.invoice, fornecedor: next.invoice.fornecedor }
  return { ...item, files: { pdf: next.files.pdf, xml: next.files.xml ?? item.files.xml }, source: next.source, fileName: next.fileName, processed: undefined,
    invoice: next.source === 'portal' ? next.invoice : known, additionalInfo: next.additionalInfo ?? item.additionalInfo, due: next.due ?? item.due }
}
