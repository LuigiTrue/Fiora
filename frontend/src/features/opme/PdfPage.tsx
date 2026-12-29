import { useEffect, useRef, useState } from 'react'
import type { PDFDocumentProxy, RenderTask } from 'pdfjs-dist'
import { Button } from '@/components/ui/button'
import { Skeleton } from '@/components/ui/skeleton'
import '@/features/capture/supporting/supporting.css'

/** Uma página de PDF, na largura disponível. */
export function PdfPage({ pdf, page, label }: { pdf: PDFDocumentProxy; page: number; label: string }) {
  const canvas = useRef<HTMLCanvasElement>(null)
  const [state, setState] = useState<'loading' | 'done' | 'error'>('loading')
  const [ratio, setRatio] = useState(1 / Math.SQRT2)
  const [attempt, setAttempt] = useState(0)
  useEffect(() => {
    let active = true
    let task: RenderTask | undefined
    setState('loading')
    async function render() {
      const sheet = await pdf.getPage(page)
      const node = canvas.current
      if (!active || !node) return
      const size = sheet.getViewport({ scale: 1 })
      setRatio(size.width / size.height)
      const viewport = sheet.getViewport({ scale: Math.min(2.5, 1800 / Math.max(size.width, size.height)) })
      node.width = Math.ceil(viewport.width)
      node.height = Math.ceil(viewport.height)
      task = sheet.render({ canvas: node, viewport })
      await task.promise
      if (active) setState('done')
    }
    void render().catch(() => { if (active) setState('error') })
    return () => { active = false; task?.cancel() }
  }, [pdf, page, attempt])
  return <div className="sd-paper" style={{ aspectRatio: ratio }}>
    <canvas ref={canvas} role="img" aria-label={label} />
    {state === 'loading' && <div className="sd-render" role="status"><Skeleton /><Skeleton className="opme-sk-block" />Abrindo a página…</div>}
    {state === 'error' && <div className="sd-render" role="alert">A página não abriu.
      <Button type="button" variant="outline" size="sm" className="justify-self-start" onClick={() => setAttempt(attempt + 1)}>Tentar de novo</Button></div>}
  </div>
}
