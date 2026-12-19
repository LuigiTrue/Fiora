import { useEffect, useRef, useState, type KeyboardEvent, type PointerEvent } from 'react'
import type { PDFDocumentProxy, RenderTask } from 'pdfjs-dist'
import { Button } from '@/components/ui/button'
import { Skeleton } from '@/components/ui/skeleton'
import type { SupportingBox } from '@/api/supporting'

type Props = { pdf: PDFDocumentProxy; box: SupportingBox; change: (box: SupportingBox) => void; label: string }
type Drag = { x: number; y: number; start: SupportingBox; scale: number; pointer: number; dx: number; dy: number }

const clamp = (box: SupportingBox): SupportingBox => ({
  ...box,
  x: Math.round(Math.min(Math.max(0, box.x), box.pageWidth - box.width) * 100) / 100,
  y: Math.round(Math.min(Math.max(0, box.y), box.pageHeight - box.height) * 100) / 100,
})

// Página do documento com a área da assinatura do recebimento. Arraste ou use as setas para ajustar.
export function SignatureArea({ pdf, box, change, label }: Props) {
  const canvas = useRef<HTMLCanvasElement>(null)
  const stage = useRef<HTMLDivElement>(null)
  const paper = useRef<HTMLDivElement>(null)
  const drag = useRef<Drag | null>(null)
  const [state, setState] = useState<'loading' | 'done' | 'error'>('loading')
  const [attempt, setAttempt] = useState(0)
  const [moving, setMoving] = useState<SupportingBox>()

  useEffect(() => {
    const node = canvas.current
    let task: RenderTask | undefined
    let active = true
    setState('loading')
    async function render() {
      const page = await pdf.getPage(box.page)
      if (!active || !node) return
      const viewport = page.getViewport({ scale: Math.min(2.5, 1800 / Math.max(box.pageWidth, box.pageHeight)) })
      node.width = Math.ceil(viewport.width)
      node.height = Math.ceil(viewport.height)
      task = page.render({ canvas: node, viewport })
      await task.promise
      if (active) setState('done')
    }
    void render().catch(() => { if (active) setState('error') })
    return () => { active = false; task?.cancel() }
  }, [pdf, box.page, box.pageWidth, box.pageHeight, attempt])

  // Ao abrir a página, a área da assinatura fica no centro da prévia.
  useEffect(() => {
    const view = stage.current, sheet = paper.current
    if (state !== 'done' || !view || !sheet) return
    const top = sheet.offsetTop + (box.y + box.height / 2) / box.pageHeight * sheet.clientHeight
    view.scrollTo({ top: Math.max(0, top - view.clientHeight / 2) })
  }, [state, box.page])

  function begin(event: PointerEvent<HTMLButtonElement>) {
    if (drag.current || !event.isPrimary || event.button !== 0 || !paper.current) return
    event.currentTarget.setPointerCapture(event.pointerId)
    drag.current = { x: event.clientX, y: event.clientY, start: box, pointer: event.pointerId, dx: 0, dy: 0,
      scale: box.pageWidth / paper.current.getBoundingClientRect().width }
  }
  function move(event: PointerEvent<HTMLButtonElement>, commit = false) {
    const d = drag.current
    if (!d || d.pointer !== event.pointerId) return
    const next = clamp({ ...d.start, x: d.start.x + (event.clientX - d.x) * d.scale, y: d.start.y + (event.clientY - d.y) * d.scale })
    if (!commit) return setMoving(next)
    drag.current = null
    setMoving(undefined)
    if (next.x !== d.start.x || next.y !== d.start.y) change(next)
  }
  function cancel(event: PointerEvent<HTMLButtonElement>) {
    if (drag.current?.pointer === event.pointerId) { drag.current = null; setMoving(undefined) }
  }
  function key(event: KeyboardEvent<HTMLButtonElement>) {
    const step = event.shiftKey ? 10 : 2
    const offsets: Record<string, [number, number]> = { ArrowUp: [0, -step], ArrowDown: [0, step], ArrowLeft: [-step, 0], ArrowRight: [step, 0] }
    const offset = offsets[event.key]
    if (!offset) return
    event.preventDefault()
    change(clamp({ ...box, x: box.x + offset[0], y: box.y + offset[1] }))
  }

  const shown = moving ?? box
  return <div className="sd-stage" ref={stage}>
    <div className="sd-paper" ref={paper} style={{ aspectRatio: box.pageWidth / box.pageHeight }}>
      <canvas ref={canvas} aria-label={label} />
      {state === 'loading' && <div className="sd-render" role="status"><Skeleton className="h-8 w-full" /><Skeleton className="h-40 w-full" />Abrindo a página…</div>}
      {state === 'error' && <div className="sd-render" role="alert">Falha ao exibir a página.
        <Button type="button" variant="outline" size="sm" className="justify-self-start" onClick={() => setAttempt(attempt + 1)}>Tentar novamente</Button></div>}
      {state === 'done' && <button type="button" className="sd-box" aria-label={'Assinatura do recebimento na página ' + box.page + '. Use as setas para mover.'}
        style={{ left: 100 * shown.x / shown.pageWidth + '%', top: 100 * shown.y / shown.pageHeight + '%',
          width: 100 * shown.width / shown.pageWidth + '%', height: 100 * shown.height / shown.pageHeight + '%' }}
        onPointerDown={begin} onPointerMove={e => move(e)} onPointerUp={e => move(e, true)}
        onPointerCancel={cancel} onLostPointerCapture={cancel} onKeyDown={key}>Assinatura do recebimento</button>}
    </div>
  </div>
}
