import { useEffect, useRef, useState } from 'react'
import { ChevronLeft, ChevronRight, Save, SquareMinus, SquarePlus, X } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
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
  // Número em digitação; vazio, o campo mostra a página aberta.
  const [typed, setTyped] = useState<string>()
  const mark = useRef<HTMLButtonElement>(null)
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
      setTyped(undefined)
    }, 120, 'O PDF não abriu. Confira o arquivo e tente de novo.')
  }

  const current = Math.min(page, total || 1)
  const inside = (n: number) => Number.isInteger(n) && n >= 1 && n <= total
  const move = (to: number) => { if (inside(to)) { setPage(to); setTyped(undefined) } }
  const wrong = !!typed && !inside(Number(typed))
  // Sair do campo com um número que não existe volta para a página aberta.
  const go = () => { if (typed && !wrong) move(Number(typed)); else setTyped(undefined) }
  const toggle = () => setChosen(old => old.includes(current) ? old.filter(n => n !== current) : [...old, current].sort((a, b) => a - b))
  // O botão retirado some da lista: o foco vai para o de selecionar, que continua na tela.
  const drop = (n: number) => { setChosen(old => old.filter(p => p !== n)); mark.current?.focus() }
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
            <div className="opme-page">
              <label>Página <Input inputMode="numeric" autoComplete="off" maxLength={4} aria-label="Ir para a página" aria-invalid={wrong || undefined} aria-describedby={wrong ? 'opme-pagina-erro' : undefined}
                value={typed ?? current} onFocus={e => e.target.select()} onChange={e => setTyped(e.target.value.replace(/[^0-9]/g, ''))} onBlur={go}
                onKeyDown={e => { if (e.key === 'Enter') { e.preventDefault(); if (!wrong) go() } if (e.key === 'Escape' && typed !== undefined) { e.stopPropagation(); setTyped(undefined) } }} /> de {total}</label>
              {wrong ? <small id="opme-pagina-erro" role="alert">Digite de 1 a {total}</small> : (marked || elsewhere) && <small>{marked ? 'Selecionada' : 'Já usada em outra pasta'}</small>}
              <span role="status" className="sr-only">Página {current} de {total}{marked ? ' · selecionada' : elsewhere ? ' · já usada em outra pasta' : ''}</span>
            </div>
            <Button type="button" variant="ghost" size="icon" aria-label="Próxima página" disabled={current >= total} onClick={() => move(current + 1)}><ChevronRight aria-hidden="true" /></Button>
          </div>
          <div className="sd-stage" data-marked={marked || undefined}><PdfPage pdf={doc} page={current} label={'Página ' + current + ' do checklist digitalizado'} /></div>
        </div>
        <div>
          <Button ref={mark} type="button" variant="outline" disabled={!!busy} onClick={toggle}>
            {marked ? <SquareMinus aria-hidden="true" /> : <SquarePlus aria-hidden="true" />}{marked ? 'Retirar página ' + current : 'Selecionar página ' + current}</Button>
          {elsewhere && !marked && <p className="sd-caption">Esta página já foi para outra pasta neste computador.</p>}
          <strong>{chosen.length ? plural(chosen.length, 'página selecionada', 'páginas selecionadas') : 'Nenhuma página selecionada'}</strong>
          {chosen.length > 0 && <ul className="opme-chosen" aria-label="Páginas selecionadas">{chosen.map(n => <li key={n}>
            <Button type="button" size="sm" variant={n === current ? 'secondary' : 'outline'} aria-label={'Ver página ' + n} aria-current={n === current ? 'page' : undefined} onClick={() => move(n)}>{n}</Button>
            <Button type="button" size="sm" variant="outline" aria-label={'Retirar página ' + n + ' da seleção'} title="Retirar da seleção" disabled={!!busy} onClick={() => drop(n)}><X aria-hidden="true" /></Button></li>)}</ul>}
          <dl className="sd-facts"><div><dt>Arquivo</dt><dd>{sheet.file.name}</dd></div><div><dt>Será salvo como</dt><dd>{flow.nameOf('checklist')}</dd></div></dl>
        </div>
      </div>
      <div className="opme-actions"><Button type="button" variant="outline" disabled={!!busy} onClick={() => setSheet(undefined)}>Escolher outro PDF</Button>
        <Button type="button" disabled={!!busy || !chosen.length || !flow.key || !flow.opened?.dir} onClick={() => void save()}><Save aria-hidden="true" />Salvar checklist</Button></div>
    </> : error ? <><p role="alert" className="sd-caption sd-warning">{error}</p><div><Button type="button" size="sm" variant="outline" onClick={() => setSheet(undefined)}>Escolher outro PDF</Button></div></>
      : <Skeleton className="opme-sk-page" />)}
  </DocumentSection>
}
