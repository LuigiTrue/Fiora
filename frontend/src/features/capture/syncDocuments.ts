import { attach, completeFromXml, folders, signedVersion, type CardFolder } from '@/api/documents'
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

type Keyed = CardFolder & { key: string }

// Procura na pasta o XML com o número da NF do cartão. Outros XMLs da pasta são ignorados.
async function cardXml(directory: FileSystemDirectoryHandle, card: CardFolder) {
  const found: File[] = []
  for await (const entry of entries(directory)) {
    if (entry.kind !== 'file' || /^[.~]/.test(entry.name) || !/\.xml$/i.test(entry.name)) continue
    const file = await (entry as FileSystemFileHandle).getFile()
    if (file.size > 8388608) throw new Error('Confira o tamanho do XML.')
    const doc = new DOMParser().parseFromString(await file.text(), 'application/xml')
    const number = doc.getElementsByTagNameNS('*', 'nNF')[0]?.textContent?.trim()
    if (doc.getElementsByTagNameNS('*', 'infNFe').length === 1 && number && Number(number) === Number(card.number))
      found.push(file)
  }
  if (found.length > 1) throw new Error('Há mais de um XML desta NF na pasta. Deixe apenas o da nota.')
  return found[0]
}

async function verifyXml(directory: FileSystemDirectoryHandle, card: Keyed, requireXml: boolean) {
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

async function version(directory: FileSystemDirectoryHandle | undefined, card: Keyed, signal: AbortSignal) {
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
  let uploaded = 0, failed = 0, missing = 0, waiting = 0, created = 0, completed = 0, pending = 0
  let reason = ''
  function fail(error: unknown, fallback: string) {
    signal.throwIfAborted()
    failed++
    reason ||= error instanceof Error && !(error instanceof DOMException || error instanceof TypeError) ? error.message : fallback
  }
  for (const listed of cards) {
    signal.throwIfAborted()
    const name = folderName(listed)
    if (counts.get(name) !== 1 || (capture && listed.key !== capture.key)) {
      fail(null, 'Há um vínculo ambíguo. Confira a nota e o cartão.')
      continue
    }
    try {
      const selected = username && listed.key ? await rememberedFolder(username, listed.key).catch(() => undefined) : undefined
      let dir = capture ? root : undefined
      if (!capture && root) {
        try { dir = await root.getDirectoryHandle(selected ?? name) }
        catch (error) {
          // A pasta escolhida na captura precisa existir. A pasta padrão do cartão é criada quando falta.
          if (selected || !(error instanceof DOMException && error.name === 'NotFoundError')) throw error
          dir = await root.getDirectoryHandle(name, { create: true })
          created++
        }
      }
      let card: Keyed
      if (listed.key) card = { ...listed, key: listed.key }
      else {
        // Ficha criada pelo cartão: o XML da pasta traz chave, CNPJ, valor, parcelas e dizeres.
        const xml = dir && await cardXml(dir, listed)
        if (!xml) { pending++; continue }
        await completeFromXml(listed.cardId, xml, signal)
        const fresh = (await folders({ cardId: listed.cardId }, signal))[0]
        if (!fresh?.key) throw new Error('Confira o vínculo do cartão depois de importar o XML.')
        card = { ...fresh, key: fresh.key }
        completed++
      }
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
  return [created ? created + ' pasta(s) criada(s).' : '',
    completed ? completed + ' nota(s) completada(s) pelo XML da pasta.' : '',
    pending ? pending + ' pasta(s) aguardando o XML da NF.' : '',
    uploaded ? uploaded + ' anexo(s) enviado(s).' : failed || missing || pending ? '' : 'Anexos em dia.',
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
