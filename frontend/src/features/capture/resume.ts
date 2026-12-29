import type { Destination } from './destination'
import type { Result } from './workflow'
import { containsInvoiceNumber, entries } from './storage'
import { coordinates, validate, type Field } from './attestation/layout'

// Subpasta da NF que recebe as versões substituídas pelas assinadas (sem exclusão de arquivos).
export const archiveFolder = 'Substituídos'

async function archived(directory: Destination) {
  try { return await directory.getDirectoryHandle(archiveFolder) }
  catch { return undefined }
}

// Os campos de atesto ficam gravados no próprio PDF: dá para enviar depois sem posicionar de novo. Sem a marca, devolve vazio.
export async function attested(pdf: Uint8Array<ArrayBuffer>): Promise<Result['processed']> {
  const { PDFDocument, PDFName, PDFHexString } = await import('pdf-lib')
  const doc = await PDFDocument.load(pdf, { updateMetadata: false })
  const marker = doc.catalog.get(PDFName.of('FioraAtestos'))
  if (!(marker instanceof PDFHexString)) return
  const fields: Field[] = JSON.parse(marker.decodeText())
  const { openPdf } = await import('./attestation/pdf')
  const opened = await openPdf(pdf, AbortSignal.timeout(30000))
  const pages = opened.pages
  await opened.pdf.destroy()
  if (!Array.isArray(fields) || validate(fields, pages).size) throw new Error('Confira os campos de atesto do PDF.')
  return { pdf, pageCount: pages.length, regions: fields.map(f => coordinates(f, pages[f.page - 1])) }
}

// Retomada explícita após fechar a tela. Não mantém XML, chave ou PDF no IndexedDB.
export async function resumeFolder(directory: Destination): Promise<Result> {
  const { start } = await import('./workflow')
  const names = new Set<string>()
  for await (const entry of entries(directory)) if (entry.kind === 'file') names.add(entry.name)
  // Depois da assinatura, o PDF sem assinatura fica em "Substituídos". O par continua válido.
  const archive = await archived(directory)
  const moved = new Set<string>()
  if (archive) for await (const entry of entries(archive)) if (entry.kind === 'file') moved.add(entry.name)
  const pairs = [...names].filter(name => name.endsWith('.xml') && (names.has(name.slice(0,-4) + '.pdf') || moved.has(name.slice(0,-4) + '.pdf')))
  if (pairs.length !== 1) throw new Error('Selecione uma pasta com um único par de PDF e XML de mesmo nome.')
  const name = pairs[0].slice(0,-4)
  const invalid = new Error('Selecione a subpasta da nota com o PDF e o XML de mesmo nome.')
  async function read(extension: string) {
    const folder = extension === '.pdf' && !names.has(name + extension) && archive ? archive : directory
    const file = await (await folder.getFileHandle(name + extension)).getFile()
    if (!file.size || file.size > 20 * 1024 * 1024) throw invalid
    return new Uint8Array(await file.arrayBuffer())
  }
  const [pdf, xml] = await Promise.all([read('.pdf'), read('.xml')]).catch(() => { throw invalid })
  const document = new DOMParser().parseFromString(new TextDecoder().decode(xml), 'application/xml')
  const info = document.querySelector('NFe > infNFe')
  const key = info?.getAttribute('Id')?.replace(/^NFe/, '') ?? ''
  const value = (path: string) => info?.querySelector(path)?.textContent?.trim() ?? ''
  const fornecedor = value('emit > xFant') || value('emit > xNome')
  const numero = Number(value('ide > nNF'))
  const serie = Number(value('ide > serie'))
  const cnpj = value('emit > CNPJ')
  const emissao = (value('ide > dhEmi') || value('ide > dEmi')).slice(0, 10)
  const total = value('total > ICMSTot > vNF')
  if (!/^\d{44}$/.test(key) || key.slice(20,22) !== '55' || cnpj !== key.slice(6,20) ||
    !numero || numero !== Number(key.slice(25,34)) || serie !== Number(key.slice(22,25)) ||
    !fornecedor || !emissao || !total || !Number.isFinite(Number(total)) ||
    !new TextDecoder().decode(pdf.subarray(0,5)).startsWith('%PDF-')) throw invalid
  const code = document.querySelector('protNFe > infProt > cStat')?.textContent
  const situacao = code && ['101','151','155'].includes(code) ? 'Cancelada' : 'Sem nova consulta'
  const item = start(key, { fornecedor, numero, serie, cnpj, emissao, valorTotal: Number(total),
    situacao, irregular: true, originalFiscalVerificado: false }, { pdf, xml }, name)
  const documentTitle = name.split(' - ' + cnpj + ' S' + serie)[0]
  item.processed = await attested(pdf).catch(() => { throw invalid })
  return { ...item, documentTitle, saved: { folder: directory.name, pdf: true, xml: true }, destination: directory, fromFolder: true }
}

// Guardamos apenas a referência pelo resumo da chave, sem enumerar a pasta anual.
async function index(username: string, key: string) {
  const hash = await crypto.subtle.digest('SHA-256', new TextEncoder().encode(username + ':' + key))
  return 'fiora:nf:' + btoa(String.fromCharCode(...new Uint8Array(hash)))
}

export async function rememberFolder(username: string, key: string, folder: string) {
  localStorage.setItem(await index(username, key), folder)
}

export async function rememberedFolder(username: string, key: string) {
  const name = localStorage.getItem(await index(username, key))
  return name && containsInvoiceNumber(name, Number(key.slice(25,34))) ? name : undefined
}

export async function findSavedInvoice(root: Destination, username: string, key: string, signal: AbortSignal) {
  const name = await rememberedFolder(username, key)
  if (!name) return
  signal.throwIfAborted()
  const directory = await root.getDirectoryHandle(name)
  const item = await resumeFolder(directory as Destination)
  if (item.key === key) return item
}
