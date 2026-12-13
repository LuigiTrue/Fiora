import { writePdf, type PrintJob } from './print'

self.onmessage = async ({ data }: MessageEvent<PrintJob>) => {
  try {
    const pdf = await writePdf(data)
    self.postMessage(pdf, { transfer: [pdf.buffer] })
  } catch (error) {
    self.postMessage(error instanceof Error ? error.message : 'Não foi possível gerar o PDF.')
  }
}
