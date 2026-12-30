import { attach, completeFromXml, folders, signedVersion, type CardFolder } from '@/api/documents'
import { replaceAttachments } from '@/api/tracking'
import { supportingVersion, type SupportingKind } from '@/api/supporting'
import { plural } from '@/lib/format'
import type { Result } from './workflow'
import { invoiceFiles, supplierName, download } from './documents'
import { archiveFolder, rememberedFolder } from './resume'
import { containsInvoiceNumber, write, entries } from './storage'

const normalize = (s: string) => s.normalize('NFC').toUpperCase()
const folderName = (card: CardFolder) => supplierName(card.supplier) + ' ' + card.number
const configure = 'Autorize a pasta padrão em Configurações → Integrações documentais.'

type Keyed = CardFolder & { key: string }
type Handle = FileSystemFileHandle | File
// Versão assinada e os nomes-base que ela substitui (sem assinatura e assinaturas anteriores).
type Signed = { file: Handle; bases: string[] }
const signedSuffix = / - ASSINADA [0-9A-F]{16}\.PDF$/

export async function digest(pdf: Uint8Array<ArrayBuffer>) {
  const hash = new Uint8Array(await crypto.subtle.digest('SHA-256', pdf))
  return Array.from(hash.slice(0,8), b => b.toString(16).padStart(2, '0')).join('')
}

// Nome-base de um PDF: "X.pdf" e "X - ASSINADA <hash>.pdf" pertencem ao mesmo documento X.
const baseOf = (name: string) => normalize(name).replace(signedSuffix, '').replace(/\.PDF$/, '')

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
  let xml = ''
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
      xml = entry.name.slice(0, -4)
    }
    if (!/ - ASSINADA [0-9a-f]{16}\.pdf$/i.test(entry.name)) docs.push(handle)
  }
  if (requireXml && !verified) throw new Error('Confira o XML na pasta selecionada antes de sincronizar.')
  return { docs, xml }
}

// Cotação e entrada salvas pela captura: "<fornecedor> <NF> - COTAÇÃO.pdf" e "... - ENTRADA.pdf".
async function supportingDocs(directory: FileSystemDirectoryHandle, card: CardFolder) {
  const found: { kind: SupportingKind; base: string }[] = []
  for await (const entry of entries(directory)) {
    if (entry.kind !== 'file') continue
    const match = /^(.+ - (COTAÇÃO|ENTRADA))\.pdf$/i.exec(entry.name.normalize('NFC'))
    if (match && containsInvoiceNumber(match[1], Number(card.number)))
      found.push({ kind: match[2].toUpperCase() === 'ENTRADA' ? 'entrada' : 'cotacao', base: match[1] })
  }
  return found
}

// Com um só signatário, a primeira versão assinada já é a definitiva.
async function supportingCopy(directory: FileSystemDirectoryHandle, card: Keyed, doc: { kind: SupportingKind; base: string },
  signal: AbortSignal): Promise<Signed | undefined> {
  const pdf = await supportingVersion(doc.kind, card.key, signal)
  if (!pdf) return
  const name = doc.base + ' - ASSINADA ' + await digest(pdf) + '.pdf'
  if (!await write(directory, name, pdf, signal)) throw new Error('Confira a versão assinada de ' + doc.base + ' na pasta.')
  return { file: await directory.getFileHandle(name), bases: [doc.base] }
}

// A pasta da NF fica só com a versão mais recente. As anteriores vão para "Substituídos", sem exclusão.
export async function supersede(directory: FileSystemDirectoryHandle, bases: string[], keep: string, signal: AbortSignal) {
  const wanted = new Set(bases.map(normalize))
  const names: string[] = []
  for await (const entry of entries(directory))
    if (entry.kind === 'file' && entry.name !== keep && /\.pdf$/i.test(entry.name) && wanted.has(baseOf(entry.name))) names.push(entry.name)
  if (!names.length) return 0
  const archive = await directory.getDirectoryHandle(archiveFolder, { create: true })
  let moved = 0
  for (const name of names) {
    signal.throwIfAborted()
    const data = new Uint8Array(await (await (await directory.getFileHandle(name)).getFile()).arrayBuffer())
    if (!await write(archive, name, data, signal)) continue
    await directory.removeEntry(name)
    moved++
  }
  return moved
}

async function version(directory: FileSystemDirectoryHandle | undefined, card: Keyed, signal: AbortSignal) {
  const pdf = await signedVersion(card.key, signal)
  if (!pdf) return
  // Só chega aqui a nota assinada por todos. O nome próprio, pelo resumo do conteúdo, separa versões antigas.
  const name = folderName(card) + ' - ASSINADA ' + await digest(pdf) + '.pdf'
  if (!directory) {
    const file = new File([pdf], name, { type: 'application/pdf' })
    if (!card.attachments.some(a => a.isUpload && normalize(a.name) === normalize(name) && a.bytes === file.size))
      download(file, name)
    return file
  }
  if (!await write(directory, name, pdf, signal)) throw new Error('Confira o PDF assinado na pasta.')
  return directory.getFileHandle(name)
}

/**
 * Copia para o cartão os documentos da pasta da nota, com a versão assinada no lugar da original. `signedOnly` deixa fora a NF, a cotação
 * e a entrada que ainda não têm todas as assinaturas: é a regra do segundo cartão de uma nota.
 */
export async function syncDocuments(root: FileSystemDirectoryHandle | undefined, target: { cardId?: string; id?: number },
  signal: AbortSignal, capture?: Result, username?: string, signedOnly = false) {
  const cards = await folders(target, signal)
  if (!cards.length) return target.cardId ? 'Confira o vínculo, a lista e a descrição do cartão antes de sincronizar.' : ''
  const counts = new Map<string, number>()
  for (const card of cards) counts.set(folderName(card), (counts.get(folderName(card)) ?? 0) + 1)
  let uploaded = 0, failed = 0, missing = 0, waiting = 0, created = 0, completed = 0, pending = 0, removed = 0, kept = 0, archived = 0, held = 0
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
      // Na captura a chave já é conhecida, e a nota aberta por PDF não tem XML. Um XML de outra nota continua barrando a pasta.
      const local = dir ? await verifyXml(dir, card, !capture && (!!selected || normalize(dir.name) !== name)) : undefined
      const docs: Handle[] = local ? local.docs : capture?.downloads ? invoiceFiles(capture.name, capture.files, capture.processed?.pdf) : []
      if (!dir && !docs.length) throw new Error(configure)
      const signed: Signed[] = []
      if (card.canReadSigned) {
        try {
          const current = await version(dir, card, signal)
          if (current) signed.push({ file: current, bases: [...new Set([name, local?.xml || capture?.name || name])] })
          else waiting++
        } catch (error) { fail(error, 'Confira a versão do Autentique.') }
      }
      const supporting = dir ? await supportingDocs(dir, card) : []
      if (dir) for (const doc of supporting) {
        try {
          const current = await supportingCopy(dir, card, doc, signal)
          if (current) signed.push(current)
        } catch (error) { fail(error, 'Confira a versão assinada da cotação ou da entrada.') }
      }
      // A versão sem assinatura não sobe quando já existe uma assinada: ela seria removida em seguida.
      const replaced = new Set(signed.flatMap(s => s.bases.map(normalize)))
      const attached = new Set(card.attachments.filter(a => a.isUpload).map(a => normalize(a.name)))
      const unsigned = new Set(signedOnly ? [name, local?.xml || capture?.name || name, ...supporting.map(d => d.base)].map(normalize).filter(base => !replaced.has(base)) : [])
      const pdf = (d: Handle, bases: Set<string>) => /\.pdf$/i.test(d.name) && bases.has(baseOf(d.name))
      held += docs.filter(d => pdf(d, unsigned)).length
      const queue = [...signed.map(s => s.file), ...docs.filter(d => !pdf(d, replaced) && !pdf(d, unsigned))]
      for (const handle of queue) {
        signal.throwIfAborted()
        try {
          const file = handle instanceof File ? handle : await handle.getFile()
          if (!file.size || file.size > 20971520) throw new Error('Arquivo vazio ou acima de 20 MiB.')
          const prior = card.attachments.find(a => a.isUpload && normalize(a.name) === normalize(file.name))
          if (prior && prior.bytes !== file.size) throw new Error('Um anexo tem o mesmo nome e outro tamanho. Confira a versão.')
          if (!prior && await attach(card, file, signal)) { uploaded++; attached.add(normalize(file.name)) }
        } catch (error) { fail(error, 'Não foi possível anexar um documento. Sincronize novamente.') }
      }
      for (const item of signed) {
        const current = item.file.name
        const bases = new Set(item.bases.map(normalize))
        const older = card.attachments.some(a => a.isUpload && normalize(a.name) !== normalize(current) && bases.has(baseOf(a.name)))
        if (older && attached.has(normalize(current))) {
          try {
            const outcome = await replaceAttachments(card.cardId, card.key, current, signal)
            removed += outcome.removed.length
            kept += outcome.kept.length
          } catch (error) { fail(error, 'Não foi possível substituir os anexos antigos do cartão.') }
        }
        if (dir) {
          try { archived += await supersede(dir, item.bases, current, signal) }
          catch (error) { fail(error, 'Não foi possível mover as versões antigas da pasta.') }
        }
      }
    } catch (error) {
      if (error instanceof DOMException && error.name === 'NotFoundError') missing++
      else fail(error, 'Confira a permissão da pasta padrão.')
    }
  }
  return [created ? plural(created, 'pasta criada', 'pastas criadas') + '.' : '',
    completed ? plural(completed, 'nota completada', 'notas completadas') + ' pelo XML da pasta.' : '',
    pending ? plural(pending, 'pasta aguardando', 'pastas aguardando') + ' o XML da NF.' : '',
    uploaded ? plural(uploaded, 'anexo enviado', 'anexos enviados') + '.' : failed || missing || pending ? '' : 'Anexos em dia.',
    removed ? plural(removed, 'anexo substituído retirado', 'anexos substituídos retirados') + ' do cartão.' : '',
    kept ? plural(kept, 'anexo antigo mantido', 'anexos antigos mantidos') + ': o Trello não permitiu excluir.' : '',
    archived ? plural(archived, 'arquivo antigo movido', 'arquivos antigos movidos') + ' para a subpasta ' + archiveFolder + '.' : '',
    held ? plural(held, 'documento fora do cartão até todos assinarem.', 'documentos fora do cartão até todos assinarem.') : '',
    waiting && !held ? plural(waiting, 'nota aguardando', 'notas aguardando') + ' todas as assinaturas.' : '',
    missing ? plural(missing, 'pasta não localizada', 'pastas não localizadas') + '.' : '', failed ? plural(failed, 'falha', 'falhas') + '. ' + reason : ''].filter(Boolean).join(' ')
}
