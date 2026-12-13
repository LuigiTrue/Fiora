import { getDocument, GlobalWorkerOptions, type PDFDocumentProxy } from 'pdfjs-dist'
import worker from 'pdfjs-dist/build/pdf.worker.min.mjs?url'
import stamp from './assets/atesto.jpg'
import receipt from './assets/recebimento.jpg'
import type { PrintJob } from './print'
import { coordinates, validate, type Layout, type Page } from './layout'

GlobalWorkerOptions.workerSrc = worker
export const images = { ATESTO: stamp, RECEBIMENTO: receipt }

export async function openPdf(bytes: Uint8Array, signal: AbortSignal) {
  signal.throwIfAborted()
  // O worker recebe uma cópia transferível. O PDF da captura permanece intacto.
  const task = getDocument({ data: bytes.slice(), stopAtErrors: true })
  const close = () => { if (!task.destroyed) void task.destroy() }
  signal.addEventListener('abort', close, { once: true })
  try {
    const pdf = await task.promise
    const pages: Page[] = []
    for (let n = 1; n <= pdf.numPages; n++) {
      signal.throwIfAborted()
      const { width, height, rotation } = (await pdf.getPage(n)).getViewport({ scale: 1 })
      pages.push({ width, height, rotation })
    }
    signal.throwIfAborted()
    return { pdf, pages }
  } catch {
    close()
    throw new Error('Não foi possível abrir o DANFE. Confira o PDF original e tente novamente.')
  } finally { signal.removeEventListener('abort', close) }
}

export function visiblePages(original: Page[], extra: boolean) {
  return extra ? [...original, { ...original[original.length - 1], rotation: 0 }] : original
}

export async function generate(bytes: Uint8Array, source: PDFDocumentProxy, original: Page[], layout: Layout, signal: AbortSignal) {
  const pages = visiblePages(original, layout.extra)
  if (validate(layout.fields, pages).size) throw new Error('Confira os três campos antes de confirmar.')
  const regions = layout.fields.map(f => coordinates(f, pages[f.page - 1]))
  const placements: PrintJob['placements'] = []
  for (const field of regions) {
    signal.throwIfAborted()
    const viewport = field.page <= source.numPages
      ? (await source.getPage(field.page)).getViewport({ scale: 1 }) : null
    // A âncora de drawImage é o canto inferior esquerdo da imagem. A inversa
    // do viewport inclui CropBox, UserUnit, rotação e a inversão do eixo Y.
    const [x, y] = viewport?.convertToPdfPoint(field.x, field.y + field.height)
      ?? [field.x, field.pageHeight - field.y - field.height]
    const unit = viewport?.userUnit ?? 1
    placements.push({ page: field.page, type: field.type, x, y, rotation: field.rotation,
      width: field.width / unit, height: field.height / unit })
  }
  const pdf = await print({ fields: layout.fields, bytes, extra: layout.extra ? pages.at(-1) : undefined, placements, images }, signal)
  return { pageCount: pages.length, pdf, regions }
}

async function print(job: PrintJob, signal: AbortSignal) {
  signal.throwIfAborted()
  let printer: Worker
  try {
    printer = new Worker(new URL('./print.worker.ts', import.meta.url), { type: 'module' })
  } catch {
    return (await import('./print')).writePdf(job, signal)
  }
  let abort: (() => void) | undefined
  try {
    return await new Promise<Uint8Array<ArrayBuffer>>((resolve, reject) => {
      abort = () => reject(signal.reason)
      signal.addEventListener('abort', abort, { once: true })
      printer.onmessage = ({ data }: MessageEvent<Uint8Array<ArrayBuffer> | string>) => {
        if (typeof data === 'string') reject(new Error(data))
        else resolve(data)
      }
      printer.onerror = () => reject(new Error('Não foi possível gerar o PDF. Tente novamente.'))
      // A clonagem preserva os originais para a conferência. O resultado volta por transferência.
      printer.postMessage(job)
    })
  } finally {
    if (abort) signal.removeEventListener('abort', abort)
    printer.terminate()
  }
}
