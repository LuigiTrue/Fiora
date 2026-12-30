import { ApiError } from '@/api/client'
import { signedVersion } from '@/api/documents'
import { attachDocument, syncProcess, type OpmeKind, type OpmeProcess } from '@/api/opme'
import { supportingVersion } from '@/api/supporting'
import { write } from '@/features/capture/storage'
import { digest } from '@/features/capture/syncDocuments'
import { pdfsIn, retire } from './folders'
import { plain } from './names'

type Dir = FileSystemDirectoryHandle
export type Outcome = { process: OpmeProcess; attached: number; saved: number; problems: string[] }

const wait = (ms: number, signal: AbortSignal) => new Promise<void>((resolve, reject) => {
  const timer = setTimeout(resolve, ms)
  signal.addEventListener('abort', () => { clearTimeout(timer); reject(signal.reason) }, { once: true })
})
// O Trello aceita 100 pedidos a cada 10 segundos: espera uma vez e tenta de novo.
async function patient<T>(work: () => Promise<T>, signal: AbortSignal) {
  try { return await work() }
  catch (error) {
    if (!(error instanceof ApiError && error.status === 429)) throw error
    await wait(11000, signal)
    return work()
  }
}
const reason = (error: unknown, fallback: string) => error instanceof ApiError || error instanceof Error && error.constructor === Error ? error.message : fallback

/** Envia ao cartão os documentos do processo que estão na pasta e ainda não foram anexados, e o `rewritten` mesmo que já conste no cartão. */
export async function attachPending(process: OpmeProcess, dir: Dir, signal: AbortSignal, progress?: (name: string) => void, rewritten?: OpmeKind) {
  const files = await pdfsIn(dir)
  const problems: string[] = []
  let current = process, attached = 0
  for (const doc of process.documents) {
    if (doc.attached && doc.kind !== rewritten || !doc.name) continue
    const file = files.find(f => plain(f.name) === plain(doc.name))
    if (!file) { problems.push('“' + doc.name + '” não está na pasta do paciente.'); continue }
    progress?.(doc.name)
    try {
      current = await patient(() => attachDocument(process.key, doc.kind, file.name === doc.name ? file : new File([file], doc.name, { type: file.type }), signal), signal)
      attached++
    } catch (error) {
      signal.throwIfAborted()
      problems.push(reason(error, 'O Trello não recebeu “' + doc.name + '”. Sincronize de novo.'))
    }
  }
  return { process: current, attached, problems }
}

/**
 * Busca as versões assinadas de um processo. O servidor troca os anexos do cartão; aqui a pasta do paciente recebe a cópia
 * assinada, a versão anterior vai para "Substituídos" e o que ainda não tinha subido é anexado.
 */
export async function syncFolder(process: OpmeProcess, dir: Dir | undefined, signal: AbortSignal): Promise<Outcome> {
  const result = await patient(() => syncProcess(process.key, signal), signal)
  const problems = [...result.problems]
  let current = result.process, attached = result.attached, saved = 0
  if (!dir) return { process: current, attached, saved, problems: [...problems, 'A pasta “' + process.folder + '” não foi localizada. A cópia assinada ficou só no cartão.'] }
  const names = new Set((await pdfsIn(dir)).map(f => plain(f.name)))
  for (const file of result.files) {
    try {
      let name = file.name
      if (!names.has(plain(name))) {
        const pdf = await (file.kind === 'nota' ? signedVersion(process.key, signal) : supportingVersion('entrada', process.key, signal))
        if (!pdf) continue
        name = file.base + ' - ASSINADA ' + await digest(pdf) + '.pdf'
        if (!await write(dir, name, pdf, signal)) throw new Error('A versão assinada de “' + file.base + '” não foi gravada na pasta.')
        saved++
      }
      await retire(dir, file.base, name, signal)
    } catch (error) {
      signal.throwIfAborted()
      problems.push(reason(error, 'Confira a permissão da pasta para guardar a versão assinada.'))
    }
  }
  if (current.card && current.documents.some(d => !d.attached && d.name)) {
    const more = await attachPending(current, dir, signal)
    current = more.process
    attached += more.attached
    problems.push(...more.problems)
  }
  return { process: current, attached, saved, problems: [...new Set(problems)] }
}
