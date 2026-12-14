import type { DecodeHintType as Hint } from '@zxing/library'

// Leitura da chave de acesso no código de barras (Code 128) do DANFE pela câmera.
// As imagens ficam no navegador: nenhum quadro é enviado ou guardado.

// Mesma regra de PortalDanfeService.ValidateKey; o backend continua decidindo.
export function validKey(key: string) {
  if (!/^\d{44}$/.test(key) || key.slice(20, 22) !== '55' || key.slice(25, 34) === '000000000') return false
  const month = Number(key.slice(4, 6))
  if (month < 1 || month > 12) return false
  let sum = 0
  for (let i = 42; i >= 0; i--) sum += Number(key[i]) * (2 + (42 - i) % 8)
  const remainder = sum % 11
  return Number(key[43]) === (remainder < 2 ? 0 : 11 - remainder)
}

export const cameraAvailable = () => typeof navigator !== 'undefined' && !!navigator.mediaDevices?.getUserMedia

export async function hasCamera() {
  if (!cameraAvailable()) return false
  try {
    const devices = await navigator.mediaDevices.enumerateDevices()
    return devices.some(device => device.kind === 'videoinput')
  } catch {
    return false
  }
}

type Decode = (canvas: HTMLCanvasElement) => Promise<string | undefined>

type NativeDetector = { detect(source: CanvasImageSource): Promise<{ rawValue: string }[]> }
type NativeDetectorClass = {
  new (options: { formats: string[] }): NativeDetector
  getSupportedFormats(): Promise<string[]>
}

// Chrome no Android lê Code 128 nativamente; Safari e os demais usam o ZXing, carregado sob demanda.
async function decoder(): Promise<Decode> {
  const Native = (globalThis as { BarcodeDetector?: NativeDetectorClass }).BarcodeDetector
  if (Native && (await Native.getSupportedFormats().catch(() => [] as string[])).includes('code_128')) {
    const detector = new Native({ formats: ['code_128'] })
    return async canvas => (await detector.detect(canvas)).map(code => code.rawValue).find(validKey)
  }
  const { BinaryBitmap, Code128Reader, DecodeHintType, HybridBinarizer, RGBLuminanceSource } = await import('@zxing/library')
  const reader = new Code128Reader()
  const hints = new Map<Hint, unknown>([[DecodeHintType.TRY_HARDER, true]])
  return async canvas => {
    const { width, height } = canvas
    const pixels = canvas.getContext('2d', { willReadFrequently: true })!.getImageData(0, 0, width, height).data
    const luminance = new Uint8ClampedArray(width * height)
    for (let i = 0, j = 0; i < luminance.length; i++, j += 4)
      luminance[i] = (pixels[j] * 77 + pixels[j + 1] * 150 + pixels[j + 2] * 29) >> 8
    try {
      const text = reader.decode(new BinaryBitmap(new HybridBinarizer(new RGBLuminanceSource(luminance, width, height))), hints).getText()
      return validKey(text) ? text : undefined
    } catch {
      return undefined
    } finally {
      reader.reset()
    }
  }
}

export class CameraError extends Error {
  constructor(readonly reason: 'denied' | 'missing' | 'busy' | 'unsupported' | 'failed') { super(reason) }
}

function cameraError(e: unknown) {
  const name = e instanceof DOMException ? e.name : ''
  return new CameraError(
    name === 'NotAllowedError' || name === 'SecurityError' ? 'denied' :
    name === 'NotFoundError' || name === 'OverconstrainedError' ? 'missing' :
    name === 'NotReadableError' || name === 'AbortError' ? 'busy' :
    name === 'NotSupportedError' ? 'unsupported' : 'failed')
}

export type Scanner = { stream: MediaStream; torch: boolean; setTorch(on: boolean): Promise<void> }

// Abre a câmera traseira, exibe no vídeo e procura a chave na faixa central até achar ou o sinal abortar.
export async function scan(video: HTMLVideoElement, signal: AbortSignal, found: (key: string) => void): Promise<Scanner> {
  if (!cameraAvailable()) throw new CameraError('unsupported')
  const base: MediaTrackConstraints = { facingMode: { ideal: 'environment' }, width: { ideal: 1920 }, height: { ideal: 1080 } }
  let stream: MediaStream
  try {
    stream = await navigator.mediaDevices.getUserMedia({ audio: false, video: base })
  } catch (e) {
    throw cameraError(e)
  }
  const stop = () => stream.getTracks().forEach(track => track.stop())
  if (signal.aborted) { stop(); signal.throwIfAborted() }
  signal.addEventListener('abort', stop, { once: true })
  try {
    video.srcObject = stream
    video.muted = true
    video.playsInline = true
    await video.play()
    const read = await decoder()
    signal.throwIfAborted()
    loop(video, read, signal, found)
  } catch (e) {
    stop()
    throw signal.aborted ? signal.reason : e instanceof CameraError ? e : cameraError(e)
  }
  const [track] = stream.getVideoTracks()
  const capabilities = (track?.getCapabilities?.() ?? {}) as Capabilities
  const tuning = await tune(track, base, capabilities)
  return {
    stream,
    torch: !!capabilities.torch,
    // applyConstraints substitui todas as restrições da faixa: sem repetir resolução, foco e zoom,
    // alguns Android voltam para 640×480 ao ligar a lanterna.
    setTorch: on => track.applyConstraints({ ...base, advanced: [{ ...tuning, torch: on } as MediaTrackConstraintSet] }),
  }
}

type Range = { min: number; max: number }
type Capabilities = { torch?: boolean; focusMode?: string[]; zoom?: Range }

// Zoom de leitura: com 2×, o código do DANFE ocupa a faixa a uns 20 cm, distância em que a câmera
// principal ainda foca. Sem zoom, o usuário aproxima o celular abaixo do foco mínimo e a imagem borra.
const scanZoom = 2

// Pede foco contínuo e um pouco de zoom quando a câmera oferece. Falhas aqui não impedem a leitura.
async function tune(track: MediaStreamTrack | undefined, base: MediaTrackConstraints, capabilities: Capabilities) {
  const tuning: Record<string, unknown> = {}
  if (!track) return tuning
  if (capabilities.focusMode?.includes('continuous')) tuning.focusMode = 'continuous'
  if (capabilities.zoom && capabilities.zoom.max > capabilities.zoom.min)
    tuning.zoom = Math.min(Math.max(scanZoom, capabilities.zoom.min), capabilities.zoom.max)
  if (!Object.keys(tuning).length) return tuning
  try {
    await track.applyConstraints({ ...base, advanced: [tuning as MediaTrackConstraintSet] })
  } catch {
    try {
      // Algumas câmeras recusam o conjunto inteiro; o foco sozinho ainda ajuda.
      delete tuning.zoom
      if (tuning.focusMode) await track.applyConstraints({ ...base, advanced: [tuning as MediaTrackConstraintSet] })
    } catch {
      delete tuning.focusMode
    }
  }
  return tuning
}

// Recorta a faixa central (onde o usuário alinha o código) para reduzir o custo de cada leitura.
function loop(video: HTMLVideoElement, read: Decode, signal: AbortSignal, found: (key: string) => void) {
  const canvas = document.createElement('canvas')
  const context = canvas.getContext('2d', { willReadFrequently: true })
  if (!context) throw new CameraError('failed')
  const tick = async () => {
    if (signal.aborted) return
    const width = video.videoWidth
    const height = video.videoHeight
    if (width && height) {
      const band = Math.round(height * 0.4)
      canvas.width = width
      canvas.height = band
      context.drawImage(video, 0, Math.round((height - band) / 2), width, band, 0, 0, width, band)
      const key = await read(canvas).catch(() => undefined)
      if (signal.aborted) return
      if (key) { found(key); return }
    }
    setTimeout(() => void tick(), 120)
  }
  void tick()
}
