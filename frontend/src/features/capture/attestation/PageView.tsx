import { memo, useEffect, useRef, useState, type PointerEvent } from 'react'
import type { PDFDocumentProxy, PDFPageProxy, RenderTask } from 'pdfjs-dist'
import { Skeleton } from '@/components/ui/skeleton'
import { fit, kind, labels, position, type Field, type FieldId, type Page } from './layout'
import { images } from './pdf'

type Props = {
  pdf: PDFDocumentProxy; page: number; size: Page; zoom: number
  fields: Field[]; selected: FieldId; issues: Map<FieldId, string>
  select: (id: FieldId) => void; change: (f: Field) => void
  ready: (ready: boolean) => void
}

type RenderState = 'loading' | 'error' | 'done'
type CanvasProps = Pick<Props, 'pdf' | 'page' | 'ready'> & {
  scale: number; attempt: number; setState: (state: RenderState) => void
}

const PdfCanvas = memo(function PdfCanvas({ pdf, page, ready, scale, attempt, setState }: CanvasProps) {
  const canvas = useRef<HTMLCanvasElement>(null)
  const current = useRef<PDFPageProxy | null>(null)
  // Reutilize a lista de operadores no zoom e libere-a ao sair da página.
  useEffect(() => () => {
    current.current?.cleanup()
    current.current = null
  }, [pdf, page])

  useEffect(() => {
    const node = canvas.current
    let task: RenderTask | undefined
    let active = true
    ready(false)
    setState('loading')
    function failed() {
      if (!active) return
      clearTimeout(timer)
      active = false
      task?.cancel()
      setState('error')
    }
    const timer = setTimeout(failed, 30000)
    async function render() {
      if (node) {
        const source = await pdf.getPage(page)
        if (!active) return
        current.current = source
        const viewport = source.getViewport({ scale })
        node.width = Math.ceil(viewport.width)
        node.height = Math.ceil(viewport.height)
        task = source.render({ canvas: node, viewport })
        await task.promise
      }
      if (active) {
        clearTimeout(timer)
        setState('done')
        ready(true)
      }
    }
    void render().catch(failed)
    return () => {
      active = false
      clearTimeout(timer)
      task?.cancel()
      if (node) node.width = node.height = 0
    }
  }, [pdf, page, scale, attempt, ready, setState])

  return page <= pdf.numPages ? <canvas ref={canvas} aria-label={'Página ' + page + ' do DANFE'} /> : null
})

type Drag = {
  field: Field; edge: string; x: number; y: number; scale: number; pointer: number
  node: HTMLButtonElement; frame?: number; dx: number; dy: number
}

function geometry(f: Field, size: Page) {
  return { left: 100 * f.x / size.width + '%', top: 100 * f.y / size.height + '%',
    width: 100 * f.width / size.width + '%', height: 100 * f.height / size.height + '%' }
}

export function PageView({ pdf, page, size, zoom, fields, selected, issues, select, change, ready }: Props) {
  const paper = useRef<HTMLDivElement>(null)
  const drag = useRef<Drag | null>(null)
  const [state, setState] = useState<RenderState>('loading')
  const [attempt, retry] = useState(0)
  const scale = Math.min(Math.max(1.5, zoom * devicePixelRatio * 1.5), 4096 / Math.max(size.width, size.height))

  useEffect(() => () => {
    if (drag.current?.frame != null) cancelAnimationFrame(drag.current.frame)
    drag.current = null
  }, [])

  // Centraliza o conjunto ao abrir a página e mantém o campo selecionado visível no zoom.
  useEffect(() => {
    const sheet = paper.current
    const stage = sheet?.parentElement
    if (!stage || !sheet || state !== 'done') return
    const marked = sheet.querySelector<HTMLElement>('[aria-pressed=true]')
    const y = marked ? marked.offsetTop + marked.offsetHeight / 2 : sheet.clientHeight / 2
    const x = marked ? marked.offsetLeft + marked.offsetWidth / 2 : sheet.clientWidth / 2
    stage.scrollTop = y - stage.clientHeight / 2
    stage.scrollLeft = x - stage.clientWidth / 2
  }, [state, zoom])

  function begin(event: PointerEvent<HTMLButtonElement>, field: Field) {
    if (drag.current || !event.isPrimary || event.button !== 0 || state !== 'done') return
    event.currentTarget.setPointerCapture(event.pointerId)
    select(field.id)
    drag.current = { field, node: event.currentTarget, dx: 0, dy: 0, pointer: event.pointerId, edge: (event.target as HTMLElement).dataset.edge ?? '',
      x: event.clientX, y: event.clientY, scale: size.width / paper.current!.getBoundingClientRect().width }
  }

  function clearPreview(d: Drag) {
    drag.current = null
    if (d.frame != null) cancelAnimationFrame(d.frame)
    if (d.edge) Object.assign(d.node.style, geometry(d.field, size))
    else d.node.style.transform = ''
  }

  function move(event: PointerEvent<HTMLButtonElement>, commit = false) {
    const d = drag.current
    if (!d || event.pointerId !== d.pointer) return
    d.dx = (event.clientX - d.x) * d.scale
    d.dy = (event.clientY - d.y) * d.scale
    if (commit) {
      // O último evento pode chegar antes do próximo quadro. Use os pontos originais, sem arredondar.
      clearPreview(d)
      if (d.dx || d.dy) change(position(d.field, d.edge, d.dx, d.dy, size))
      return
    }
    if (d.frame != null) return
    d.frame = requestAnimationFrame(() => {
      d.frame = undefined
      const next = position(d.field, d.edge, d.dx, d.dy, size)
      // Redimensionar pela geometria mantém as alças com o mesmo tamanho.
      if (d.edge) Object.assign(d.node.style, geometry(next, size))
      else d.node.style.transform = `translate(${(next.x - d.field.x) / d.scale}px, ${(next.y - d.field.y) / d.scale}px)`
    })
  }

  function cancel(event: PointerEvent<HTMLButtonElement>) {
    const d = drag.current
    if (d && d.pointer === event.pointerId) clearPreview(d)
  }

  return <div className="nf-stage">
    <div className="nf-paper" ref={paper} style={{ width: 'min(' + zoom * 100 + '%, ' + zoom * 840 + 'px)', aspectRatio: size.width / size.height }}>
      <PdfCanvas pdf={pdf} page={page} scale={scale} attempt={attempt} ready={ready} setState={setState} />
      {state === 'loading' && <div className="nf-render" role="status"><Skeleton className="h-10 w-full" />Carregando página…</div>}
      {state === 'error' && <div className="nf-render" role="alert">Falha ao exibir a página.
        <button type="button" onClick={() => retry(attempt + 1)}>Tentar novamente</button></div>}
      {state === 'done' && fields.filter(f => f.page === page).map(f => {
        const active = f.id === selected
        return <button type="button" key={f.id} className="nf-stamp" data-field={f.id} aria-pressed={active}
          aria-label={labels[f.id] + ' na página ' + page} aria-invalid={issues.has(f.id)}
          style={geometry(f, size)}
          onFocus={() => select(f.id)} onPointerDown={e => begin(e, f)} onPointerMove={e => move(e)}
          onPointerUp={e => move(e, true)} onPointerCancel={cancel} onLostPointerCapture={cancel}
          onKeyDown={event => {
            const step = event.shiftKey ? 10 : 1
            const offsets: Record<string, number[]> = { ArrowUp: [0,-step], ArrowDown: [0,step], ArrowLeft: [-step,0], ArrowRight: [step,0] }
            if (!offsets[event.key]) return
            event.preventDefault()
            const [x,y] = offsets[event.key]
            change(fit({ ...f, x: f.x + x, y: f.y + y }, size))
          }}>
          <img src={images[kind(f.id)]} alt="" draggable={false} />
          {active && ['nw','ne','sw','se'].map(edge => <i key={edge} data-edge={edge} />)}
        </button>
      })}
    </div>
  </div>
}
