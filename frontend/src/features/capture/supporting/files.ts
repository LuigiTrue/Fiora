import type { SupportingKind } from '@/api/supporting'
import type { Result } from '../workflow'
import { download } from '../documents'
import { containsInvoiceNumber, entries, write } from '../storage'
import { permitted, type Destination } from '../destination'

const labels: Record<SupportingKind, string> = { cotacao: 'COTAÇÃO', entrada: 'ENTRADA' }
const limit = 20 * 1024 * 1024

// Mesmo padrão da NF: "<fornecedor> <número> - COTAÇÃO.pdf". A versão assinada recebe " - ASSINADA <hash>".
export const supportingName = (result: Result, kind: SupportingKind) => result.name + ' - ' + labels[kind] + '.pdf'

// Nome seguro para Windows e para a sincronização, que ignora arquivos iniciados por "." ou "~".
export function safeName(value: string) {
  const clean = value.normalize('NFC').replace(/[<>:"/\\|?*\u0000-\u001f\u007f\u202a-\u202e\u2066-\u2069]/g, ' ')
    .replace(/\s+/g, ' ').trim().replace(/^[.~ ]+/, '')
  const dot = clean.lastIndexOf('.')
  const extension = dot > 0 && clean.length - dot <= 6 ? clean.slice(dot).toLowerCase() : ''
  const base = Array.from(extension ? clean.slice(0, dot) : clean).slice(0, 120).join('').replace(/[. ]+$/, '')
  return (/^(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])$/i.test(base) ? '_' + base : base || 'documento') + extension
}

// Pasta da NF: a da captura ou, na retomada pela chave, a subpasta da nota dentro da pasta padrão (criada se faltar).
export async function resolveFolder(result: Result): Promise<Destination | undefined> {
  if (!result.name.trim() || result.name.startsWith(' ')) throw new Error('Informe o nome do fornecedor na etapa Nota fiscal.')
  const target = result.destination ?? result.root
  if (!target) return undefined
  // Pastas com o mesmo número podem ser de outro fornecedor: quem escolhe é a pessoa.
  if (!result.destination && result.choices?.length && result.selected === undefined) throw new Error('Escolha a pasta desta nota na etapa Nota fiscal.')
  if (!await permitted(target)) throw new Error('Autorize a gravação na pasta das notas e tente novamente.')
  return result.destination ?? await target.getDirectoryHandle(result.selected || result.name, { create: true }) as Destination
}

// Sem pasta (navegador sem acesso a pastas locais), o arquivo é baixado.
export async function saveToFolder(folder: Destination | undefined, name: string, data: Uint8Array<ArrayBuffer>, signal: AbortSignal) {
  if (folder) {
    if (!await write(folder, name, data, signal)) throw new Error('O arquivo “' + name + '” não foi gravado na pasta da NF.')
    return
  }
  download(new Blob([data], { type: /\.pdf$/i.test(name) ? 'application/pdf' : 'application/octet-stream' }), name)
}

export async function readPdf(file: File) {
  if (!file.size || file.size > limit) throw new Error('Escolha um PDF de até 20 MiB.')
  const bytes = new Uint8Array(await file.arrayBuffer())
  if (new TextDecoder().decode(bytes.subarray(0, 5)) !== '%PDF-') throw new Error('O arquivo escolhido não é um PDF.')
  return bytes
}

export type EntryFile = { name: string; file: File; named: boolean }

// PDFs da pasta das entradas: primeiro os que trazem o número da NF no nome, depois os mais recentes (90 dias).
export async function entryCandidates(folder: Destination, number: number, signal: AbortSignal, most = 12) {
  const found: EntryFile[] = []
  const since = Date.now() - 90 * 86400000
  for await (const entry of entries(folder)) {
    signal.throwIfAborted()
    if (entry.kind !== 'file' || /^[.~]/.test(entry.name) || !/\.pdf$/i.test(entry.name)) continue
    const file = await (entry as FileSystemFileHandle).getFile()
    const named = containsInvoiceNumber(entry.name, number)
    if (file.size > 0 && file.size <= limit && (named || file.lastModified >= since)) found.push({ name: entry.name, file, named })
  }
  return found.sort((a, b) => Number(b.named) - Number(a.named) || b.file.lastModified - a.file.lastModified).slice(0, most)
}
