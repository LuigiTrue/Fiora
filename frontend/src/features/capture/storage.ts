import type { Documents } from './documents'

export const formats = ['pdf', 'xml'] as const

export type Saved = { folder: string; pdf: boolean; xml: boolean }
export const complete = (saved: Saved) => saved.pdf && saved.xml

async function find<T>(open: () => Promise<T>) {
  try { return await open() }
  catch (error) {
    if (error instanceof DOMException && error.name === 'NotFoundError') return undefined
    throw error
  }
}

async function matches(handle: FileSystemFileHandle, data: Uint8Array) {
  const file = await handle.getFile()
  if (file.size !== data.byteLength) return false
  const saved = new Uint8Array(await file.arrayBuffer())
  if (saved.length !== data.length) return false
  for (let i = 0; i < saved.length; i++) if (saved[i] !== data[i]) return false
  return true
}

export async function write(directory: FileSystemDirectoryHandle, filename: string, data: Uint8Array<ArrayBuffer>, signal: AbortSignal) {
  const existing = await find(() => directory.getFileHandle(filename))
  if (existing) {
    if (await matches(existing, data)) return true
    if (!window.confirm('Já existe um arquivo diferente ou incompleto. Substituir “' + filename + '”?')) return false
  }
  signal.throwIfAborted()
  const handle = existing ?? await directory.getFileHandle(filename, { create: true })
  const stream = await handle.createWritable()
  try {
    // Outra aplicação pode ter criado o arquivo entre a consulta e a abertura.
    if (!existing && (await handle.getFile()).size !== 0) {
      await stream.abort()
      return false
    }
    signal.throwIfAborted()
    await stream.write(data)
    signal.throwIfAborted()
    await stream.close()
  } catch (error) {
    await stream.abort().catch(() => undefined)
    throw error
  }
  return matches(handle, data)
}

export function containsInvoiceNumber(name: string, number: number) {
  return name.match(/[0-9]+/g)?.some(token => Number(token) === number) ?? false
}

export async function matchingFolders(root: FileSystemDirectoryHandle, number: number, signal: AbortSignal) {
  const names: string[] = []
  for await (const entry of entries(root)) {
    signal.throwIfAborted()
    if (entry.kind === 'directory' && containsInvoiceNumber(entry.name, number)) names.push(entry.name)
  }
  return names.sort((a,b) => a.localeCompare(b, 'pt-BR', { numeric: true }))
}

export function entries(directory: FileSystemDirectoryHandle) {
  return (directory as FileSystemDirectoryHandle & { values(): AsyncIterable<FileSystemHandle> }).values()
}

export async function saveAttestation(directory: FileSystemDirectoryHandle, name: string, key: string,
  files: Documents, signal: AbortSignal) {
  const save = async () => {
    // A sincronização compartilha a pasta inteira. Não misture chaves diferentes.
    for await (const entry of entries(directory)) {
      signal.throwIfAborted()
      if (entry.kind !== 'file' || !/\.xml$/i.test(entry.name)) continue
      const handle = entry as FileSystemFileHandle
      if (await matches(handle, files.xml)) continue
      const file = await handle.getFile()
      if (file.size > 8388608) throw new Error('Confira o tamanho do XML existente.')
      const doc = new DOMParser().parseFromString(await file.text(), 'application/xml')
      const notes = doc.getElementsByTagNameNS('*', 'infNFe')
      if (notes.length !== 1 || notes[0].getAttribute('Id') !== 'NFe' + key)
        throw new Error('A pasta contém outro XML. Cancele e escolha a pasta desta nota.')
    }
    for (const format of ['xml', 'pdf'] as const) {
      if (!await write(directory, name + '.' + format, files[format], signal))
        throw new Error('O arquivo ' + format.toUpperCase() + ' não foi gravado. Confira o destino.')
    }
  }
  return navigator.locks ? navigator.locks.request('fiora-captura', { signal }, save) : save()
}
