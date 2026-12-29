import { useEffect, useState } from 'react'
import { ChevronLeft, ChevronRight, Save, SquareCheck, SquarePlus } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { Skeleton } from '@/components/ui/skeleton'
import { usePdf, useRun } from '@/features/capture/supporting/shared'
import { plural } from '@/lib/format'
import { DocumentSection, PickPdf } from './StepParts'
import { PdfPage } from './PdfPage'
import { bytesOf, pdfsIn } from './folders'
import { folderId } from './names'
import { extractPages, rememberPages, usedPages } from './reports'
import type { ProcessState } from './useProcess'

type Sheet = { file: File; data: Uint8Array<ArrayBuffer>; used: Record<number, string> }

/** O PDF com todos os checklists é digitalizado, sem texto: a pessoa vê página por página e marca as deste paciente. */
export function ChecklistSection({ flow }: { flow: ProcessState }) {
  const { busy, setBusy, problem, run } = useRun()
  const [open, setOpen] = useState(false)
  const [files, setFiles] = useState<File[]>()
  const [sheet, setSheet] = useState<Sheet>()
  const [page, setPage] = useState(1)
  const [chosen, setChosen] = useState<number[]>([])
  const { doc, error } = usePdf(sheet?.data)
  const month = flow.opened?.month
  const mine = folderId(flow.opened?.dir?.name ?? flow.patient)
  const total = doc?.numPages ?? 0

  // Os PDFs soltos na pasta do mês são os candidatos: é lá que o "Novo processo" guarda os checklists.
  useEffect(() => {
    if (!month) return
    let active = true
    pdfsIn(month.dir).then(list => { if (active) setFiles(list) }).catch(() => { if (active) setFiles([]) })
    return () => { active = false }
  }, [month])

  async function load(file: File) {
    await run('Abrindo os checklists…', async () => {
      const used = await usedPages(file)
      const data = await bytesOf(file)
      const pages = Object.entries(used).filter(([, owner]) => owner === mine).map(([n]) => Number(n))
      setSheet({ file, data, used })
      setChosen(pages)
      // Começa na primeira página que ninguém usou: as anteriores já foram para outras pastas.
      let first = 1
      while (used[first] && used[first] !== mine) first++
      setPage(pages[0] ?? first)
    }, 120, 'O PDF não abriu. Confira o arquivo e tente de novo.')
  }

  const current = Math.min(page, total || 1)
  const move = (to: number) => { if (to >= 1 && to <= total) setPage(to) }
  const toggle = () => setChosen(old => old.includes(current) ? old.filter(n => n !== current) : [...old, current].sort((a, b) => a - b))
  const marked = chosen.includes(current)
  const elsewhere = sheet?.used[current] && sheet.used[current] !== mine

  async function save() {
    if (!sheet || !chosen.length) return
    const done = await run('Separando as páginas…', async signal => {
      const data = await extractPages(sheet.data, chosen)
      await flow.store('checklist', flow.nameOf('checklist'), data, {}, signal, setBusy)
      await rememberPages(sheet.file, chosen, mine)
    }, 180, 'O checklist não foi salvo. Confira a pasta e tente de novo.')
    if (done) { setSheet(undefined); setOpen(false) }
  }

  return <DocumentSection kind="checklist" flow={flow} busy={busy} problem={problem} open={open} setOpen={setOpen} change="Trocar páginas"
    adopt={file => void run('Registrando o checklist…', signal => flow.store('checklist', file.name, undefined, {}, signal, setBusy))}>
    {!sheet && <>
      <p className="sd-caption">Veja o PDF digitalizado página por página e marque as deste paciente.</p>
      {files === undefined && month ? <Skeleton className="opme-sk-field" /> : !!files?.length && <ul className="opme-files" aria-label="PDFs da pasta do mês">{files.map(file => <li key={file.name}><span>{file.name}</span>
        <Button type="button" size="sm" variant="outline" disabled={!!busy} onClick={() => void load(file)} aria-label={'Ver páginas de ' + file.name}>Ver páginas</Button></li>)}</ul>}
      <div className="opme-actions" data-align="start"><PickPdf pick={file => void load(file)} disabled={!!busy} label="checklists">{files?.length ? 'Escolher outro PDF' : 'Escolher PDF'}</PickPdf></div>
    </>}
    {sheet && (doc ? <>
      <div className="sd-workspace">
        <div className="opme-viewer" role="group" aria-label="Páginas do checklist" tabIndex={0} onKeyDown={e => {
          if (e.target !== e.currentTarget) return
          if (e.key === 'ArrowRight') { e.preventDefault(); move(current + 1) }
          if (e.key === 'ArrowLeft') { e.preventDefault(); move(current - 1) }
          if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); toggle() }
        }}>
          <div className="opme-pager">
            <Button type="button" variant="ghost" size="icon" aria-label="Página anterior" disabled={current <= 1} onClick={() => move(current - 1)}><ChevronLeft aria-hidden="true" /></Button>
            <span role="status">Página {current} de {total}{marked ? ' · selecionada' : elsewhere ? ' · já usada em outra pasta' : ''}</span>
            <Button type="button" variant="ghost" size="icon" aria-label="Próxima página" disabled={current >= total} onClick={() => move(current + 1)}><ChevronRight aria-hidden="true" /></Button>
          </div>
          <div className="sd-stage" data-marked={marked || undefined}><PdfPage pdf={doc} page={current} label={'Página ' + current + ' do checklist digitalizado'} /></div>
        </div>
        <div>
          <Button type="button" variant={marked ? 'secondary' : 'outline'} aria-pressed={marked} disabled={!!busy} onClick={toggle}>
            {marked ? <SquareCheck aria-hidden="true" /> : <SquarePlus aria-hidden="true" />}{marked ? 'Página selecionada' : 'Selecionar página'}</Button>
          {elsewhere && !marked && <p className="sd-caption">Esta página já foi para outra pasta neste computador.</p>}
          <strong>{chosen.length ? plural(chosen.length, 'página selecionada', 'páginas selecionadas') : 'Nenhuma página selecionada'}</strong>
          {chosen.length > 0 && <div className="sd-pages" role="group" aria-label="Ir para uma página selecionada">{chosen.map(n =>
            <Button key={n} type="button" size="sm" variant={n === current ? 'secondary' : 'outline'} onClick={() => setPage(n)}>{n}</Button>)}</div>}
          <dl className="sd-facts"><div><dt>Arquivo</dt><dd>{sheet.file.name}</dd></div><div><dt>Será salvo como</dt><dd>{flow.nameOf('checklist')}</dd></div></dl>
        </div>
      </div>
      <div className="opme-actions"><Button type="button" variant="outline" disabled={!!busy} onClick={() => setSheet(undefined)}>Escolher outro PDF</Button>
        <Button type="button" disabled={!!busy || !chosen.length || !flow.key || !flow.opened?.dir} onClick={() => void save()}><Save aria-hidden="true" />Salvar checklist</Button></div>
    </> : error ? <><p role="alert" className="sd-caption sd-warning">{error}</p><div><Button type="button" size="sm" variant="outline" onClick={() => setSheet(undefined)}>Escolher outro PDF</Button></div></>
      : <Skeleton className="opme-sk-page" />)}
  </DocumentSection>
}
