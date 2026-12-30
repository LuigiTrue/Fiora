import { batches, readReports, type OpmeReport, type OpmeReportQuery } from '@/api/opme'
import type { Destination } from '@/features/capture/destination'
import { entryCandidates } from '@/features/capture/supporting/files'

export type Found = { file: File; report: OpmeReport }

/**
 * Procura na pasta dos relatórios do Soul MV os PDFs que batem com o processo: primeiro os que têm o número da NF no nome,
 * depois os mais recentes (90 dias). Para no primeiro lote com um relatório que confere.
 */
export async function findReports(folder: Destination, query: OpmeReportQuery, signal: AbortSignal, progress: (text: string) => void) {
  const files = (await entryCandidates(folder, Number(query.number) || -1, signal, 80)).map(f => f.file)
  const found: Found[] = []
  for (const lot of batches(files)) {
    progress(`Lendo os relatórios… ${found.length} de ${files.length}`)
    const reports = await readReports(lot, query, signal)
    found.push(...reports.map((report, i) => ({ report, file: lot[i] })))
    if (reports.some(r => r.matches)) break
  }
  const weight = ({ report }: Found) => report.matches ? 0 : report.kind === query.kind ? 1 : 2
  return found.sort((a, b) => weight(a) - weight(b) || b.report.evidence.length - a.report.evidence.length || b.file.lastModified - a.file.lastModified)
}

/** Copia as páginas escolhidas do PDF digitalizado, na ordem em que aparecem. */
export async function extractPages(source: Uint8Array<ArrayBuffer>, pages: number[]) {
  const { PDFDocument } = await import('pdf-lib')
  const original = await PDFDocument.load(source, { updateMetadata: false })
    .catch(() => { throw new Error('O PDF está protegido ou danificado. Digitalize de novo, sem senha.') })
  const target = await PDFDocument.create()
  for (const page of await target.copyPages(original, [...pages].sort((a, b) => a - b).map(n => n - 1))) target.addPage(page)
  return new Uint8Array(await target.save()) as Uint8Array<ArrayBuffer>
}

/** Páginas já usadas de cada PDF de checklists, só neste navegador: guarda códigos, nunca o nome do paciente ou do arquivo. */
const usedKey = async (file: File) => {
  const hash = await crypto.subtle.digest('SHA-256', new TextEncoder().encode(file.name + ':' + file.size))
  return 'fiora:opme:paginas:' + Array.from(new Uint8Array(hash).slice(0, 8), b => b.toString(16).padStart(2, '0')).join('')
}
export async function usedPages(file: File): Promise<Record<number, string>> {
  try { return JSON.parse(localStorage.getItem(await usedKey(file)) ?? '{}') } catch { return {} }
}
export async function rememberPages(file: File, pages: number[], folder: string) {
  try {
    const used = Object.entries(await usedPages(file)).filter(([, owner]) => owner !== folder)
    localStorage.setItem(await usedKey(file), JSON.stringify(Object.fromEntries([...used, ...pages.map(n => [n, folder])])))
  } catch { /* memória opcional */ }
}
