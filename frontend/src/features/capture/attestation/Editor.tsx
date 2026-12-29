import { useState } from 'react'
import { ChevronLeft, ChevronRight, FilePlus2, FileMinus2, Minus, Plus, Redo2, RotateCcw, Stamp, Undo2, Check, TriangleAlert } from 'lucide-react'
import type { PDFDocumentProxy } from 'pdfjs-dist'
import { Dialog, DialogContent, DialogTitle, DialogDescription } from '@/components/ui/dialog'
import { Button } from '@/components/ui/button'
import { Working } from '../Processing'
import type { Result } from '../workflow'
import { fit, labels, preset, recall, validate, type Field, type FieldId, type Layout, type Page, type Preset } from './layout'
import { visiblePages } from './pdf'
import { PageView } from './PageView'
import './editor.css'

type Props = {
  pdf: PDFDocumentProxy; pages: Page[]; username: string
  result: Pick<Result, 'draft'> & { invoice: Pick<Result['invoice'], 'numero' | 'fornecedor' | 'serie'> }
  /** Posição do editor no fluxo de quem o abriu. */
  step?: string
  operation: string; problem: string
  cancel: (layout: Layout) => void; confirm: (layout: Layout) => void
}

export default function Editor({ pdf, pages: original, result, username, step = 'Etapa 2 de 5', operation, problem, cancel, confirm }: Props) {
  const last = original.length
  const initial = (): Layout => ({ extra: false, fields: preset('pair', last, original[last - 1]) })
  const [layout, setLayout] = useState(() => result.draft ?? initial())
  const [previous] = useState(() => recall(username, original))
  const [past, setPast] = useState<Layout[]>([])
  const [future, setFuture] = useState<Layout[]>([])
  const [selected, select] = useState<FieldId>('ATESTO_1')
  const [page, setPage] = useState(layout.fields[0].page)
  const [zoom, setZoom] = useState(1)
  const [ready, setReady] = useState(false)
  const pages = visiblePages(original, layout.extra)
  const issues = validate(layout.fields, pages)
  const focus = layout.fields.find(f => f.id === selected)!
  const issue = issues.entries().next().value
  const emptySheet = layout.extra && !layout.fields.some(f => f.page > last)
  const warning = issue ? labels[issue[0]] + ' · ' + issue[1] :
    emptySheet ? 'Remova a folha de atesto vazia ou mova um campo para ela.' : problem
  const busy = !!operation

  function navigate(n: number) {
    if (page !== n) setReady(false)
    setPage(n)
  }
  function commit(next: Layout) {
    setPast([...past.slice(-79), layout])
    setFuture([])
    setLayout(next)
  }
  function restore(next: Layout, undo: boolean) {
    setPast(undo ? past.slice(0,-1) : [...past, layout])
    setFuture(undo ? [layout, ...future] : future.slice(1))
    setLayout(next)
    navigate(next.fields.find(f => f.id === selected)!.page)
  }
  function change(field: Field) {
    commit({ ...layout, fields: layout.fields.map(f => f.id === field.id ? field : f) })
  }
  function transfer(f: Field, n: number) {
    const from = pages[f.page - 1], to = pages[n - 1]
    return fit({ ...f, page: n, x: f.x / from.width * to.width, y: f.y / from.height * to.height }, to)
  }
  function sheet() {
    if (layout.extra) {
      commit({ extra: false, fields: layout.fields.map(f => f.page > last ? transfer(f, last) : f) })
      navigate(last)
    } else {
      commit({ extra: true, fields: preset('pair', last + 1, original[last - 1]) })
      navigate(last + 1)
    }
  }
  function scale(delta: number) {
    setZoom(Math.round((zoom + delta) * 100) / 100)
  }

  return <Dialog open onOpenChange={open => { if (!open && !busy) cancel(layout) }}>
    <DialogContent className="nf-editor" showCloseButton={false} onInteractOutside={e => e.preventDefault()}
      onEscapeKeyDown={e => { if (busy) e.preventDefault() }}
      onKeyDown={e => {
        if (busy || !(e.ctrlKey || e.metaKey)) return
        const key = e.key.toLowerCase()
        if (!['z','y'].includes(key)) return
        e.preventDefault()
        const undo = key === 'z' && !e.shiftKey
        const next = undo ? past.at(-1) : future[0]
        if (next) restore(next, undo)
      }}>
      <header className="nf-heading">
        <Stamp aria-hidden size={22} />
        <div><DialogTitle>Atestos da NF-e {result.invoice.numero}</DialogTitle>
          <DialogDescription>{result.invoice.fornecedor} · Série {result.invoice.serie}</DialogDescription></div>
        <span>{step}</span>
      </header>
      {busy ? <Working title={operation} /> : <>
        <div className="nf-workspace">
          <div className="nf-document">
            <div className="nf-toolbar">
              <div>
                <Button variant="ghost" size="icon" aria-label="Página anterior" disabled={page === 1} onClick={() => navigate(page - 1)}><ChevronLeft /></Button>
                <span>Página {page} de {pages.length}</span>
                <Button variant="ghost" size="icon" aria-label="Próxima página" disabled={page === pages.length} onClick={() => navigate(page + 1)}><ChevronRight /></Button>
              </div>
              <div>
                <Button variant="ghost" size="icon" aria-label="Reduzir zoom" disabled={zoom <= .4} onClick={() => scale(-.2)}><Minus /></Button>
                <button type="button" title="Ajustar à largura" onClick={() => setZoom(1)}>{Math.round(zoom * 100)}%</button>
                <Button variant="ghost" size="icon" aria-label="Ampliar zoom" disabled={zoom >= 2.4} onClick={() => scale(.2)}><Plus /></Button>
              </div>
              <div>
                <Button variant="ghost" size="icon" aria-label="Desfazer" disabled={!past.length} onClick={() => restore(past[past.length-1], true)}><Undo2 /></Button>
                <Button variant="ghost" size="icon" aria-label="Refazer" disabled={!future.length} onClick={() => restore(future[0], false)}><Redo2 /></Button>
              </div>
            </div>
            <PageView key={page} pdf={pdf} page={page} size={pages[page-1]} fields={layout.fields} selected={selected}
              issues={issues} select={select} change={change} ready={setReady} zoom={zoom} />
          </div>
          <aside className="nf-side">
            <h3>Campos obrigatórios</h3>
            <p>Arraste cada campo e ajuste o tamanho pelos cantos. Use as setas para mover com precisão.</p>
            {layout.fields.map(f => <div className="nf-field" key={f.id} data-selected={selected === f.id} data-invalid={issues.has(f.id)}>
              <button aria-pressed={selected === f.id} onClick={() => { select(f.id); navigate(f.page) }}>
                {issues.has(f.id) ? <TriangleAlert size={16} /> : <Stamp size={16} />}{labels[f.id]}
              </button>
              <select aria-label={'Página de ' + labels[f.id]} value={f.page}
                onChange={e => { const n = Number(e.target.value); select(f.id); change(transfer(f,n)); navigate(n) }}>
                {pages.map((_,i) => <option key={i} value={i+1}>Pág. {i+1}</option>)}
              </select>
            </div>)}
            <label className="nf-width">Largura de {labels[selected].toLowerCase()}
              <input type="range" min={48} max={Math.floor(pages[focus.page-1].width)} value={Math.round(focus.width)}
                onChange={e => { navigate(focus.page); change(fit({ ...focus, width: Number(e.target.value) }, pages[focus.page-1])) }} />
            </label>
            <h3>Disposição na página {page}</h3>
            <div className="nf-presets">
              {(['pair', 'stack', 'row'] as Preset[]).map((type,i) =>
                <button key={type} onClick={() => commit({ ...layout, fields: preset(type, page, pages[page-1]) })}>
                  <span data-layout={type} aria-hidden><i/><i/><i/></span>{['Em par','Pilha','Em linha'][i]}
                </button>)}
            </div>
            {previous && <Button variant="outline" onClick={() => { commit({ extra: false, fields: previous }); navigate(previous[0].page) }}>Usar última disposição</Button>}
            <Button variant="ghost" onClick={() => { commit(initial()); navigate(last) }}><RotateCcw />Restaurar posicionamento</Button>
            <Button variant="outline" onClick={sheet}>{layout.extra ? <><FileMinus2 />Remover folha de atesto</> : <><FilePlus2 />Adicionar folha de atesto</>}</Button>
            <p>Use uma folha adicional somente se faltar espaço no DANFE.</p>
          </aside>
        </div>
      </>}
      <footer className="nf-footer">
        {!busy && <>
          {warning ? <span role="alert">{warning}</span>
            : <span>Confira se os campos deixam todos os dados fiscais visíveis.</span>}
          <Button variant="outline" onClick={() => cancel(layout)}>Cancelar</Button>
          <Button disabled={!!issue || emptySheet || !ready} onClick={() => confirm(layout)}><Check />Confirmar e gerar atestos</Button>
        </>}
      </footer>
    </DialogContent>
  </Dialog>
}
