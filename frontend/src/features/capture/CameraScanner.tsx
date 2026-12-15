import { useEffect, useRef, useState } from 'react'
import { CameraOff, Flashlight, FlashlightOff, ScanBarcode } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogTitle } from '@/components/ui/dialog'
import { Spinner } from '@/components/ui/spinner'
import { CameraError, scan, type Scanner } from './barcode'

const problems: Record<CameraError['reason'], string> = {
  denied: 'O acesso à câmera foi negado. Libere a câmera para o Fiora nas permissões do navegador e tente novamente.',
  missing: 'Nenhuma câmera neste aparelho. Digita ou cola a chave, à moda antiga.',
  busy: 'A câmera está em uso por outro aplicativo. Feche-o e tente novamente.',
  unsupported: 'Este navegador não permite usar a câmera. Digite ou cole a chave.',
  failed: 'Não foi possível abrir a câmera. Tente novamente ou digite a chave.',
}

// Depois desse tempo sem leitura, sugerimos ajustes ou a digitação.
const hintDelay = 12000

export function CameraScanner({ close, found }: { close: () => void; found: (key: string) => void }) {
  const [video, setVideo] = useState<HTMLVideoElement | null>(null)
  const [scanner, setScanner] = useState<Scanner>()
  const [problem, setProblem] = useState<CameraError['reason']>()
  const [hint, setHint] = useState(false)
  const [torch, setTorch] = useState(false)
  const [attempt, setAttempt] = useState(0)
  const onFound = useRef(found)
  useEffect(() => { onFound.current = found })

  useEffect(() => {
    if (!video) return
    const controller = new AbortController()
    let timer: ReturnType<typeof setTimeout> | undefined
    setProblem(undefined)
    setScanner(undefined)
    setHint(false)
    setTorch(false)
    scan(video, controller.signal, key => {
      controller.abort()
      navigator.vibrate?.(80)
      onFound.current(key)
    }).then(value => {
      if (controller.signal.aborted) return
      setScanner(value)
      timer = setTimeout(() => setHint(true), hintDelay)
    }).catch(e => {
      if (!controller.signal.aborted) setProblem(e instanceof CameraError ? e.reason : 'failed')
    })
    return () => { controller.abort(); clearTimeout(timer) }
  }, [video, attempt])

  async function toggleTorch() {
    if (!scanner) return
    const next = !torch
    try {
      await scanner.setTorch(next)
      setTorch(next)
    } catch {
      setTorch(false)
    }
  }

  return <Dialog open onOpenChange={open => { if (!open) close() }}>
    <DialogContent className="max-h-[94dvh] grid-cols-[minmax(0,1fr)] gap-0 overflow-hidden p-0 sm:max-w-lg" showCloseButton={false}>
      <header className="flex items-center gap-3 border-b border-border px-5 py-4">
        <ScanBarcode className="shrink-0 text-(--action-ink)" aria-hidden />
        <div className="min-w-0">
          <DialogTitle className="wrap-anywhere">Ler código de barras</DialogTitle>
          <DialogDescription className="m-0 mt-1">Alinhe o código de barras do DANFE dentro da faixa.</DialogDescription>
        </div>
      </header>
      <div className="relative aspect-[3/4] max-h-[60dvh] w-full overflow-hidden bg-foreground sm:aspect-video">
        <video ref={setVideo} aria-hidden muted playsInline className="size-full object-cover" />
        {scanner && !problem && <div aria-hidden className="pointer-events-none absolute inset-x-4 top-[30%] bottom-[30%] rounded-[2px] border-2 border-accent shadow-[0_0_0_100vmax] shadow-foreground/55">
          <span className="absolute inset-x-3 top-1/2 h-0.5 -translate-y-1/2 bg-accent/80" />
        </div>}
        {!scanner && !problem && <div className="absolute inset-0 grid place-content-center justify-items-center gap-3 text-card" role="status">
          <Spinner className="size-6" />
          <span>Abrindo a câmera…</span>
        </div>}
        {problem && <div className="absolute inset-0 grid place-content-center justify-items-center gap-3 bg-card px-6 text-center" role="alert">
          <CameraOff className="size-8 text-destructive" aria-hidden />
          <p className="m-0 max-w-sm wrap-anywhere">{problems[problem]}</p>
        </div>}
      </div>
      <p className="m-0 min-h-16 px-5 py-3 text-sm text-muted-foreground" role="status" aria-live="polite">
        {problem ? '' : hint ? 'Ajuste a distância até o código ficar nítido e ocupar a faixa, melhore a iluminação ou digite a chave.'
          : scanner ? 'Procurando a chave de acesso…' : ''}
      </p>
      <footer className="flex flex-wrap justify-end gap-2 border-t border-border px-5 py-3 [&>*]:max-w-full [&>*]:whitespace-normal">
        {scanner?.torch && <Button type="button" variant="outline" aria-pressed={torch} onClick={() => void toggleTorch()}>
          {torch ? <FlashlightOff /> : <Flashlight />}{torch ? 'Desligar lanterna' : 'Ligar lanterna'}
        </Button>}
        {problem && problem !== 'missing' && problem !== 'unsupported' &&
          <Button type="button" variant="outline" onClick={() => setAttempt(n => n + 1)}>Tentar novamente</Button>}
        <Button type="button" onClick={close}>{problem ? 'Digitar a chave' : 'Cancelar'}</Button>
      </footer>
    </DialogContent>
  </Dialog>
}
