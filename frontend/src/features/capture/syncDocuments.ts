import { attach, folders, signedVersion, type CardFolder } from '@/api/documents'
import { ApiError } from '@/api/client'
import { sync } from '@/api/tracking'
import { canChoose, destination, permitted } from './destination'
import type { Result } from './workflow'
import { invoiceFiles, supplierName, download } from './documents'
import { rememberedFolder } from './resume'
import { write, entries } from './storage'

const normalize = (s: string) => s.normalize('NFC').toUpperCase()
const folderName = (card: CardFolder) => supplierName(card.supplier) + ' ' + card.number
const configure = 'Autorize a pasta padrão em Configurações → Integrações documentais.'

async function verifyXml(directory: FileSystemDirectoryHandle, card: CardFolder, requireXml: boolean) {
  let verified = false
  const docs: FileSystemFileHandle[] = []
  for await (const entry of entries(directory)) {
    if (entry.kind !== 'file' || /^[.~]/.test(entry.name) ||
      !/\.(pdf|xml|png|jpe?g|docx?|xlsx?|odt|ods|txt)$/i.test(entry.name)) continue
    const handle = entry as FileSystemFileHandle
    if (/\.xml$/i.test(entry.name)) {
      const file = await handle.getFile()
      if (file.size > 8388608) throw new Error('Confira o tamanho do XML.')
      const doc = new DOMParser().parseFromString(await file.text(), 'application/xml')
      const invoice = doc.getElementsByTagNameNS('*', 'infNFe')
      if (invoice.length !== 1 || invoice[0].getAttribute('Id') !== 'NFe' + card.key)
        throw new Error('O XML não corresponde à nota. Nenhum arquivo desta pasta foi enviado.')
      verified = true
    }
    if (!/ - ASSINADA [0-9a-f]{16}\.pdf$/i.test(entry.name)) docs.push(handle)
  }
  if (requireXml && !verified) throw new Error('Confira o XML na pasta selecionada antes de sincronizar.')
  return docs
}

async function version(directory: FileSystemDirectoryHandle | undefined, card: CardFolder, signal: AbortSignal) {
  const pdf = await signedVersion(card.key, signal)
  if (!pdf) return
  // Uma versão parcial pode adquirir novas assinaturas. Nunca substituir uma cópia já conferida.
  const hash = new Uint8Array(await crypto.subtle.digest('SHA-256', pdf))
  const suffix = Array.from(hash.slice(0,8), b => b.toString(16).padStart(2, '0')).join('')
  const name = folderName(card) + ' - ASSINADA ' + suffix + '.pdf'
  if (!directory) {
    const file = new File([pdf], name, { type: 'application/pdf' })
    if (!card.attachments.some(a => a.isUpload && normalize(a.name) === normalize(name) && a.bytes === file.size))
      download(file, name)
    return file
  }
  if (!await write(directory, name, pdf, signal)) throw new Error('Confira o PDF assinado na pasta.')
  return directory.getFileHandle(name)
}

export async function syncDocuments(root: FileSystemDirectoryHandle | undefined, target: { cardId?: string; id?: number },
  signal: AbortSignal, capture?: Result, username?: string) {
  const cards = await folders(target, signal)
  if (!cards.length) return target.cardId ? 'Confira o vínculo, a lista e a descrição do cartão antes de sincronizar.' : ''
  const counts = new Map<string, number>()
  for (const card of cards) counts.set(folderName(card), (counts.get(folderName(card)) ?? 0) + 1)
  let uploaded = 0, failed = 0, missing = 0, waiting = 0
  let reason = ''
  function fail(error: unknown, fallback: string) {
    signal.throwIfAborted()
    failed++
    reason ||= error instanceof Error && !(error instanceof DOMException || error instanceof TypeError) ? error.message : fallback
  }
  for (const card of cards) {
    signal.throwIfAborted()
    const name = folderName(card)
    if (counts.get(name) !== 1 || (capture && card.key !== capture.key)) {
      fail(null, 'Há um vínculo ambíguo. Confira a nota e o cartão.')
      continue
    }
    try {
      const selected = username ? await rememberedFolder(username, card.key).catch(() => undefined) : undefined
      const dir = capture ? root : await root?.getDirectoryHandle(selected ?? name)
      const docs: (FileSystemFileHandle | File)[] = dir ? await verifyXml(dir, card, !!selected || normalize(dir.name) !== name)
        : capture?.downloads ? invoiceFiles(capture.name, capture.files, capture.processed?.pdf) : []
      if (!dir && !docs.length) throw new Error(configure)
      if (card.canReadSigned) {
        try {
          const current = await version(dir, card, signal)
          if (current) docs.unshift(current)
          else waiting++
        } catch (error) { fail(error, 'Confira a versão do Autentique.') }
      }
      for (const handle of docs) {
        signal.throwIfAborted()
        try {
          const file = handle instanceof File ? handle : await handle.getFile()
          if (!file.size || file.size > 20971520) throw new Error('Arquivo vazio ou acima de 20 MiB.')
          const prior = card.attachments.find(a => a.isUpload && normalize(a.name) === normalize(file.name))
          if (prior && prior.bytes !== file.size) throw new Error('Um anexo tem o mesmo nome e outro tamanho. Confira a versão.')
          if (!prior && await attach(card, file, signal)) uploaded++
        } catch (error) { fail(error, 'Não foi possível anexar um documento. Sincronize novamente.') }
      }
    } catch (error) {
      if (error instanceof DOMException && error.name === 'NotFoundError') missing++
      else fail(error, 'Confira a permissão da pasta padrão.')
    }
  }
  return [uploaded ? uploaded + ' anexo(s) enviado(s).' : failed || missing ? '' : 'Anexos em dia.',
    waiting ? 'Sem assinaturas disponíveis em ' + waiting + ' nota(s).' : '',
    missing ? missing + ' pasta(s) não localizada(s).' : '', failed ? failed + ' falha(s). ' + reason : ''].filter(Boolean).join(' ')
}

export async function syncWithFolder(username: string, id?: number) {
  const root = canChoose ? await destination(username).catch(() => undefined) : undefined
  const allowed = root && await permitted(root).catch(() => false)
  const result = await sync(id)
  const status = result.message || result.updated + ' nota(s) verificada(s).'
  if (result.failed) return status
  if (!canChoose) return status + ' Para sincronizar pastas locais, use o Chrome ou Edge em HTTPS.'
  if (!root || !allowed) return status + ' ' + configure
  const files = await syncDocuments(root, { id }, AbortSignal.timeout(180000), undefined, username)
    .catch(e => e instanceof ApiError ? e.message : 'Sincronização de anexos interrompida. Tente novamente.')
  return status + ' ' + files
}

// O agendador do servidor só consulta metadados. Arquivos exigem uma página ativa com permissão.
export async function afterBatch(username: string, signal: AbortSignal) {
  if (!canChoose) return
  const root = await destination(username)
  if (!root || await root.queryPermission({ mode: 'readwrite' }) !== 'granted') return
  return syncDocuments(root, {}, AbortSignal.any([signal, AbortSignal.timeout(180000)]), undefined, username)
}
