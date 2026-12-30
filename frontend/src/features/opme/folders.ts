import type { Destination } from '@/features/capture/destination'
import { archiveFolder } from '@/features/capture/resume'
import { entries, write } from '@/features/capture/storage'
import { digest } from '@/features/capture/syncDocuments'
import type { OpmeKind } from '@/api/opme'
import { isPatientFolder, kindOf, monthFolderName, monthOf, patientOf, plain, yearOf } from './names'

type Dir = FileSystemDirectoryHandle
export type MonthDir = { month: number; name: string; dir: Dir; folders: string[] }
export type LocalFile = { name: string; kind: OpmeKind; file: File }

async function children(dir: Dir, kind: 'directory' | 'file') {
  const found: FileSystemHandle[] = []
  for await (const entry of entries(dir)) if (entry.kind === kind && !/^[.~]/.test(entry.name)) found.push(entry)
  return found
}
const directories = async (dir: Dir) => await children(dir, 'directory') as Dir[]

/** Pasta do ano: a própria raiz, quando ela já é a do ano, ou a subpasta com o ano no nome. */
export async function yearDirectory(root: Dir, year: number): Promise<Dir | undefined> {
  const inside = await directories(root)
  const match = inside.find(d => yearOf(d.name) === year && !monthOf(d.name))
  if (match) return match
  if (yearOf(root.name) === year) return root
  // Raiz com os meses direto, sem pasta de ano: vale para o ano escrito no nome do mês.
  return inside.some(d => monthOf(d.name) && yearOf(d.name) === year) ? root : undefined
}

export async function monthsOf(root: Dir, year: number, signal?: AbortSignal): Promise<MonthDir[]> {
  const base = await yearDirectory(root, year)
  if (!base) return []
  const found: MonthDir[] = []
  for (const dir of await directories(base)) {
    signal?.throwIfAborted()
    const month = monthOf(dir.name), named = yearOf(dir.name)
    if (!month || (named && named !== year) || found.some(m => m.month === month)) continue
    const folders = (await directories(dir)).map(d => d.name).filter(isPatientFolder)
    found.push({ month, name: dir.name, dir, folders: folders.sort((a, b) => a.localeCompare(b, 'pt-BR', { numeric: true })) })
  }
  return found.sort((a, b) => a.month - b.month)
}

/** Abre a pasta do mês e cria o que faltar, no padrão de nomes das pastas que já existem. */
export async function openMonth(root: Dir, year: number, month: number): Promise<MonthDir> {
  const known = (await monthsOf(root, year)).find(m => m.month === month)
  if (known) return known
  const base = await yearDirectory(root, year) ?? await root.getDirectoryHandle(String(year), { create: true })
  const name = monthFolderName(month, (await directories(base)).map(d => d.name))
  return { month, name, dir: await base.getDirectoryHandle(name, { create: true }), folders: [] }
}

export async function pdfsIn(dir: Dir): Promise<File[]> {
  const files: File[] = []
  for (const entry of await children(dir, 'file')) if (/\.pdf$/i.test(entry.name)) files.push(await (entry as FileSystemFileHandle).getFile())
  return files.sort((a, b) => a.name.localeCompare(b.name, 'pt-BR', { numeric: true }))
}

/** PDFs da pasta do paciente, separados pelo documento que o nome indica. */
export async function patientFiles(dir: Dir): Promise<LocalFile[]> {
  const { patient } = patientOf(dir.name)
  return (await pdfsIn(dir)).filter(file => file.size > 0).map(file => ({ name: file.name, file, kind: kindOf(file.name, patient)! }))
}

export async function subfolder(dir: Dir, name: string): Promise<Dir | undefined> {
  return (await directories(dir)).find(d => plain(d.name) === plain(name))
}

export async function bytesOf(file: Blob) {
  return new Uint8Array(await file.arrayBuffer())
}

/** A pasta já tem um PDF com este conteúdo, com qualquer nome? */
export async function holds(dir: Dir, data: Uint8Array<ArrayBuffer>) {
  const same = (await pdfsIn(dir)).filter(file => file.size === data.byteLength)
  if (!same.length) return false
  const wanted = await digest(data)
  for (const file of same) if (await digest(await bytesOf(file)) === wanted) return true
  return false
}

/** Tira um arquivo da pasta sem apagar: ele vai para "Substituídos", com o resumo do conteúdo quando o nome já existe lá. */
export async function archiveFile(dir: Dir, name: string, signal: AbortSignal) {
  const data = await bytesOf(await (await dir.getFileHandle(name)).getFile())
  const archive = await dir.getDirectoryHandle(archiveFolder, { create: true })
  const taken = (await children(archive, 'file')).some(f => plain(f.name) === plain(name))
  const target = taken ? name.replace(/(\.[^.]+)?$/, ' ' + await digest(data) + '$1') : name
  if (!await write(archive, target, data, signal)) throw new Error('O arquivo “' + name + '” não foi guardado em ' + archiveFolder + '.')
  await dir.removeEntry(name)
}

/** Guarda em "Substituídos" as outras versões de um documento, assinadas ou não. Nenhuma versão já guardada é sobrescrita. */
export async function retire(dir: Dir, base: string, keep: string, signal: AbortSignal) {
  for (const { name } of await pdfsIn(dir)) {
    signal.throwIfAborted()
    if (plain(name) !== plain(keep) && plain(name.replace(/( - ASSINADA( [0-9a-f]{16})?)?\.pdf$/i, '')) === plain(base)) await archiveFile(dir, name, signal)
  }
}

/** Grava o documento na pasta. Um arquivo diferente com o mesmo nome vai antes para "Substituídos". */
export async function saveDocument(dir: Dir, name: string, data: Uint8Array<ArrayBuffer>, signal: AbortSignal) {
  const current = (await children(dir, 'file')).find(f => f.name === name) as FileSystemFileHandle | undefined
  if (current) {
    const saved = await current.getFile()
    if (saved.size === data.byteLength && await digest(await bytesOf(saved)) === await digest(data)) return
    await archiveFile(dir, name, signal)
  }
  if (!await write(dir, name, data, signal)) throw new Error('O arquivo “' + name + '” não foi gravado na pasta do paciente.')
}

/** Mesma pasta no disco, ou nada se ela foi renomeada ou movida. */
export async function patientDirectory(root: Destination, year: number, month: number, folder: string) {
  const parent = (await monthsOf(root, year)).find(m => m.month === month)
  const dir = parent && (await directories(parent.dir)).find(d => plain(d.name) === plain(folder))
  return parent && dir ? { month: parent, dir } : undefined
}
