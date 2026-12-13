import { PDFDocument, PDFHexString, PDFName, degrees } from 'pdf-lib'
import type { Box, Field, Page } from './layout'

type Kind = 'ATESTO' | 'RECEBIMENTO'
export type PrintJob = {
  fields: Field[]
  bytes: Uint8Array
  extra?: Page
  placements: (Box & { page: number; type: Kind; rotation: number })[]
  images: Record<Kind, string>
}

export async function writePdf({ fields, bytes, extra, placements, images }: PrintJob, signal?: AbortSignal) {
  signal?.throwIfAborted()
  const doc = await PDFDocument.load(bytes, { updateMetadata: false })
  // A retomada recupera a geometria sem carimbar o mesmo PDF duas vezes.
  doc.catalog.set(PDFName.of('FioraAtestos'), PDFHexString.fromText(JSON.stringify(fields)))
  if (extra) doc.addPage([extra.width, extra.height])
  async function embed(url: string) {
    const response = await fetch(url, { signal })
    if (!response.ok) throw new Error('Modelo de carimbo indisponível.')
    return doc.embedJpg(await response.arrayBuffer())
  }
  const [ATESTO, RECEBIMENTO] = await Promise.all([embed(images.ATESTO), embed(images.RECEBIMENTO)])
  for (const { page, type, rotation, ...box } of placements) {
    signal?.throwIfAborted()
    doc.getPage(page - 1).drawImage(type === 'ATESTO' ? ATESTO : RECEBIMENTO, { ...box, rotate: degrees(rotation) })
  }
  // O pdf-lib devolve um Uint8Array criado em memória local.
  return await doc.save({ updateFieldAppearances: false }) as Uint8Array<ArrayBuffer>
}
