import { batches, linkSlips, readInvoices, readSlips, type OpmeInvoice, type OpmeSlip } from '@/api/opme'
import { supplierName } from '@/features/capture/documents'
import { containsInvoiceNumber } from '@/features/capture/storage'
import { safeName } from '@/features/capture/supporting/files'
import { bytesOf, holds, openMonth, pdfsIn, saveDocument } from './folders'
import { documentName, originalName, patientFolderName, plain, slipsFolder } from './names'

export type Slip = { file: File; data: OpmeSlip }
/** Uma nota recebida, já com o que a pessoa conferiu na prévia. */
export type Draft = {
  id: number
  file: File
  invoice: OpmeInvoice
  number: string
  patient: string
  surgery: string
  /** Índice do boleto, ou -1 sem boleto. */
  slip: number
  /** Como o boleto foi vinculado: `nota`, `unico` ou `ordem`. `mao`: escolhido na prévia. */
  level?: string
  include: boolean
}

const limit = 300 * 1024 * 1024
/** Abre os ZIPs e devolve só os PDFs, com nomes únicos. Pastas dentro do ZIP são ignoradas. */
export async function unpack(files: File[]): Promise<{ pdfs: File[]; ignored: string[] }> {
  const pdfs: File[] = [], ignored: string[] = [], used = new Set<string>()
  function add(name: string, data: BlobPart, date?: number) {
    const clean = safeName(name.split(/[\\/]/).pop()!)
    let unique = clean
    for (let n = 2; used.has(plain(unique)); n++) unique = clean.replace(/(\.pdf)?$/i, ' ' + n + '$1')
    used.add(plain(unique))
    pdfs.push(new File([data], unique, { type: 'application/pdf', lastModified: date }))
  }
  for (const file of files) {
    if (/\.pdf$/i.test(file.name)) { add(file.name, file, file.lastModified); continue }
    if (!/\.zip$/i.test(file.name)) { ignored.push(file.name); continue }
    if (file.size > limit) throw new Error('O arquivo ' + file.name + ' passa de 300 MB. Extraia e escolha os PDFs.')
    const { unzipSync } = await import('fflate')
    let content: Record<string, Uint8Array>
    try { content = unzipSync(await bytesOf(file), { filter: entry => /\.pdf$/i.test(entry.name) && !/(^|\/)(__MACOSX|\.)/.test(entry.name) && entry.originalSize <= 20 * 1024 * 1024 }) }
    catch { throw new Error('O arquivo ' + file.name + ' não abriu como ZIP. Extraia no computador e escolha os PDFs.') }
    const names = Object.keys(content)
    if (!names.length) ignored.push(file.name)
    for (const name of names) add(name, content[name] as Uint8Array<ArrayBuffer>)
  }
  return { pdfs, ignored }
}

/** Lê notas e boletos em lotes e sugere o boleto de cada nota. */
export async function analyze(invoices: File[], slips: File[], signal: AbortSignal, progress: (text: string) => void) {
  const read: OpmeInvoice[] = []
  for (const lot of batches(invoices)) {
    progress(`Lendo as notas… ${read.length} de ${invoices.length}`)
    read.push(...await readInvoices(lot, signal))
  }
  const found: Slip[] = []
  for (const lot of batches(slips)) {
    progress(`Lendo os boletos… ${found.length} de ${slips.length}`)
    found.push(...(await readSlips(lot, signal)).map((data, i) => ({ file: lot[i], data })))
  }
  progress('Vinculando os boletos às notas…')
  const links = read.length && found.length ? await linkSlips(read, found.map(s => s.data), signal) : []
  const drafts = read.map((invoice, i): Draft => {
    const link = links.find(l => l.invoice === i)
    const number = invoice.number ?? /[0-9]{3,9}/.exec(invoices[i].name)?.[0]?.replace(/^0+/, '') ?? ''
    return { id: i, file: invoices[i], invoice, number, patient: invoice.patient?.toUpperCase() ?? '', surgery: invoice.surgery ?? '',
      slip: link?.slip ?? -1, level: link?.level, include: true }
  })
  // O que precisa de olho humano vem antes: dado que faltou, depois vínculo só pela ordem.
  const weight = (d: Draft) => problemOf(d) ? 0 : d.level === 'ordem' ? 1 : 2
  return { drafts: drafts.sort((a, b) => weight(a) - weight(b) || a.id - b.id), slips: found }
}

export function problemOf(draft: Draft) {
  if (!draft.number) return 'Número da nota não identificado'
  if (!draft.patient.trim()) return 'Informe o paciente'
  if (!/^20[0-9]{2}-[0-9]{2}-[0-9]{2}$/.test(draft.surgery)) return 'Informe o dia do procedimento'
}

export type Created = { created: number; reused: number; kept: number; failed: { label: string; text: string }[] }

/** Cria as pastas do mês com a nota original e o boleto. A mesma nota nunca ganha duas pastas. */
export async function createFolders(root: FileSystemDirectoryHandle, input: { year: number; month: number; drafts: Draft[]; slips: Slip[]; sheets: File[]
  supplier: (invoice: OpmeInvoice) => string }, signal: AbortSignal, progress: (text: string) => void): Promise<Created> {
  const target = await openMonth(root, input.year, input.month)
  const taken = [...target.folders]
  const result: Created = { created: 0, reused: 0, kept: 0, failed: [] }
  const chosen = input.drafts.filter(d => d.include && !problemOf(d))
  for (const [i, draft] of chosen.entries()) {
    signal.throwIfAborted()
    progress(`Criando a pasta ${i + 1} de ${chosen.length}…`)
    try {
      const day = Number(draft.surgery.slice(8, 10))
      const base = plain(patientFolderName(day, draft.patient))
      let dir: FileSystemDirectoryHandle | undefined
      for (const name of taken.filter(n => plain(n) === base || new RegExp('^ [0-9]{2}$').test(plain(n).slice(base.length)) && plain(n).startsWith(base))) {
        const existing = await target.dir.getDirectoryHandle(name)
        if ((await pdfsIn(existing)).some(f => containsInvoiceNumber(f.name, Number(draft.number)))) { dir = existing; break }
      }
      if (dir) result.reused++
      else {
        const name = patientFolderName(day, draft.patient, taken)
        dir = await target.dir.getDirectoryHandle(name, { create: true })
        taken.push(name)
        result.created++
      }
      // A mesma nota pode já estar na pasta com outro nome.
      const data = await bytesOf(draft.file)
      if (!await holds(dir, data)) await saveDocument(dir, originalName(draft.number), data, signal)
      if (draft.slip >= 0) await saveDocument(dir, documentName('boleto', input.supplier(draft.invoice), draft.number, draft.patient), await bytesOf(input.slips[draft.slip].file), signal)
    } catch (error) {
      signal.throwIfAborted()
      result.failed.push({ label: 'NF ' + draft.number + ' · ' + draft.patient, text: error instanceof Error && error.constructor === Error ? error.message : 'A pasta não foi gravada. Confira a permissão.' })
    }
  }
  const loose = input.slips.filter((_, i) => !chosen.some(d => d.slip === i))
  if (loose.length) {
    progress('Guardando os boletos sem nota…')
    const dir = await target.dir.getDirectoryHandle(slipsFolder, { create: true })
    for (const slip of loose) await saveDocument(dir, slip.file.name, await bytesOf(slip.file), signal)
    result.kept = loose.length
  }
  for (const sheet of input.sheets) {
    progress('Guardando os checklists…')
    await saveDocument(target.dir, sheet.name, await bytesOf(sheet), signal)
  }
  return result
}

export const shortSupplier = (invoice: OpmeInvoice, saved: Record<string, string>) =>
  supplierName((invoice.cnpj && saved[invoice.cnpj]) || invoice.supplier || 'FORNECEDOR')
