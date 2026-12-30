import type { Invoice } from '@/api/capture'

export type Format = 'pdf' | 'xml'
/** O XML falta quando a nota veio de um PDF escolhido pela pessoa. */
export type Documents = { pdf: Uint8Array<ArrayBuffer>; xml?: Uint8Array<ArrayBuffer> }

function bytes(value: string) {
  // O alvo ES2022 também inclui navegadores sem Uint8Array.fromBase64.
  const arrays = Uint8Array as Uint8ArrayConstructor & { fromBase64?: (s: string) => Uint8Array<ArrayBuffer> }
  if (arrays.fromBase64) return arrays.fromBase64(value)
  const raw = atob(value)
  const result = new Uint8Array(raw.length)
  for (let i = 0; i < raw.length; i++) result[i] = raw.charCodeAt(i)
  return result
}

export function decode(invoice: Pick<Invoice, 'pdf' | 'xml'>): Required<Documents> {
  return { pdf: bytes(invoice.pdf), xml: bytes(invoice.xml) }
}

export function supplierName(value: string) {
  const name = value.normalize('NFC').toUpperCase()
    .replace(/[<>:"/\\|?*\u0000-\u001f\u007f\u202a-\u202e\u2066-\u2069]/g, ' ')
    .replace(/\s+/g, ' ').trim()
  const safe = name.replace(/^(CON|PRN|AUX|NUL|COM[1-9¹²³]|LPT[1-9¹²³]) *(?=\.|$)/, '_$1')
  return Array.from(safe).slice(0, 60).join('').replace(/[. ]+$/, '')
}

export function download(blob: Blob, filename: string) {
  const link = document.createElement('a')
  link.href = URL.createObjectURL(blob)
  link.download = filename
  link.click()
  setTimeout(() => URL.revokeObjectURL(link.href), 60_000)
}

export function invoiceFiles(name: string, files: Documents, processed?: Documents['pdf']) {
  return [
    new File([processed ?? files.pdf], name + '.pdf', { type: 'application/pdf' }),
    ...files.xml ? [new File([files.xml], name + '.xml', { type: 'application/xml' })] : [],
  ]
}
