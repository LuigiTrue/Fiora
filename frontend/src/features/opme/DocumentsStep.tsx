import { useEffect, useRef, useState } from 'react'
import { FolderOpen, FolderSearch, LockKeyholeOpen, Save } from 'lucide-react'
import { readReports, type OpmeKind, type OpmeReportQuery } from '@/api/opme'
import type { SupportingBox } from '@/api/supporting'
import { SectionPanel } from '@/components/fiora/shared'
import { Button } from '@/components/ui/button'
import { Skeleton } from '@/components/ui/skeleton'
import { SignatureArea } from '@/features/capture/supporting/SignatureArea'
import { readPdf } from '@/features/capture/supporting/files'
import { usePdf, useRun } from '@/features/capture/supporting/shared'
import { ChecklistSection } from './ChecklistSection'
import { PdfPage } from './PdfPage'
import { SlipSection } from './SlipSection'
import { bytesOf } from './folders'
import { Progress } from './parts'
import { DocumentSection, NextStep, PickPdf, type StepProps } from './StepParts'
import { findReports, type Found } from './reports'
import { useFolder, type FolderState } from './useFolder'
import type { ProcessState } from './useProcess'

/** Etapa 2: entrada, saída, checklist e boleto. Cada documento anda sozinho, em qualquer ordem. */
export function DocumentsStep({ flow, username, next }: StepProps) {
  const reports = useFolder(username, 'opme-relatorios')
  const has = (kind: OpmeKind) => !!flow.process?.documents.some(d => d.kind === kind && d.name)
  const complete = has('entrada') && has('saida') && has('checklist') && (has('boleto') || !!flow.process?.payment)
  return <SectionPanel title="Agrupar os documentos" description="O que for salvo aqui vai para a pasta do paciente e, com o cartão criado, também para o Trello.">
    <div className="opme-body">
      {!flow.key && <Progress problem="Informe a chave de acesso na etapa Nota fiscal para salvar os documentos." />}
      <ReportSection key="entrada" kind="entrada" flow={flow} reports={reports} />
      <ReportSection key="saida" kind="saida" flow={flow} reports={reports} />
      <ChecklistSection flow={flow} />
      <SlipSection flow={flow} />
      <div className="opme-actions"><NextStep next={next} primary={complete}>Ir para o cartão</NextStep></div>
    </div>
  </SectionPanel>
}

type Item = Found & { data: Uint8Array<ArrayBuffer> }
const fallback = (pages: number, width: number, height: number): SupportingBox =>
  ({ page: pages, pageWidth: width, pageHeight: height, x: Math.max(0, (width - 200) / 2), y: Math.max(0, height - 120), width: 200, height: 60 })

function ReportSection({ kind, flow, reports }: { kind: 'entrada' | 'saida'; flow: ProcessState; reports: FolderState }) {
  const { busy, setBusy, problem, run } = useRun()
  const saved = flow.process?.documents.some(d => d.kind === kind && d.name)
  const local = flow.opened?.files.some(f => f.kind === kind)
  const [open, setOpen] = useState(false)
  const [found, setFound] = useState<Found[]>()
  const [item, setItem] = useState<Item>()
  const [box, setBox] = useState<SupportingBox>()
  const [page, setPage] = useState(1)
  // Escolher na lista não a fecha: o foco do teclado continua na opção marcada.
  const [listing, setListing] = useState(false)
  const [picked, setPicked] = useState<File>()
  const { doc, error } = usePdf(item?.data)
  const scanned = useRef(false)
  const label = kind === 'entrada' ? 'relatório de entrada' : 'relatório de saída'
  const { invoice } = flow
  const query: OpmeReportQuery = { kind, number: flow.number, cnpj: flow.cnpj, patient: invoice?.patient ?? flow.patient, notice: invoice?.notice, attendance: invoice?.attendance, lots: invoice?.lots ?? [] }

  // Com a pasta liberada, a busca começa sozinha; o resto espera a pessoa pedir.
  useEffect(() => {
    if (scanned.current || saved || local || reports.access !== 'pronta' || !reports.folder || !flow.number) return
    scanned.current = true
    void scan()
    return () => { scanned.current = false }
  }, [reports.access, reports.folder, saved, local, flow.number])

  // Sem leitura do rodapé, a assinatura da entrada começa centralizada no fim da última página.
  useEffect(() => {
    if (!doc || !item || kind !== 'entrada' || box) return
    let active = true
    void doc.getPage(doc.numPages).then(p => { const { width, height } = p.getViewport({ scale: 1 }); if (active) setBox(fallback(doc.numPages, width, height)) }).catch(() => undefined)
    return () => { active = false }
  }, [doc, item, box, kind])

  async function select(choice: Found) {
    setPicked(choice.file)
    const data = await bytesOf(choice.file)
    setItem({ ...choice, data })
    setBox(choice.report.placement ?? undefined)
    setPage(1)
  }

  async function scan() {
    const folder = reports.folder
    if (!folder) return
    setItem(undefined)
    await run('Procurando o ' + label + '…', async signal => {
      const list = await findReports(folder, query, signal, setBusy)
      setFound(list)
      if (list[0]?.report.matches) await select(list[0])
    }, 180, 'A pasta dos relatórios não foi lida. Confira a permissão e tente de novo.')
  }

  async function choose(file: File, adopt = false) {
    setPicked(file)
    await run('Lendo o ' + label + '…', async signal => {
      const data = await readPdf(file)
      const [report] = await readReports([file], query, signal)
      setItem({ file, report, data })
      setBox(report.placement ?? undefined)
      setPage(1)
      if (adopt) setOpen(true)
    })
  }

  async function save() {
    if (!item || (kind === 'entrada' && !box)) return
    const done = await run('Gravando na pasta do paciente…', async signal => {
      await flow.store(kind, flow.nameOf(kind), item.data, kind === 'entrada' ? { entryBox: box } : {}, signal, setBusy)
    }, 180, 'O relatório não foi salvo. Confira a pasta e tente de novo.')
    if (done) { setItem(undefined); setOpen(false) }
  }

  const report = item?.report
  const options = found?.slice(0, 12) ?? []
  return <DocumentSection kind={kind} flow={flow} busy={busy} problem={problem} open={open} setOpen={setOpen} adopt={file => void choose(file, true)}>
    <p className="sd-caption">{kind === 'entrada' ? 'Relatório de entrada do Soul MV, com a assinatura de quem recebeu.' : `Relatório de saída para o setor. O Fiora localiza o que traz “NF ${flow.number ?? '<número>'}” nas Observações do Soul MV.`}
      {reports.access === 'sem-pasta' && ' Escolha a pasta onde os relatórios são salvos ou aponte o PDF.'}
      {reports.access === 'bloqueada' && ` O navegador pede autorização para ler a pasta ${reports.folder?.name}.`}</p>
    <div className="opme-actions" data-align="start">
      {reports.access === 'pronta' && <Button type="button" variant="outline" size="sm" disabled={!!busy} onClick={() => void scan()}><FolderSearch aria-hidden="true" />{found ? 'Procurar de novo' : 'Procurar relatório'}</Button>}
      {reports.access === 'bloqueada' && <Button type="button" variant="outline" size="sm" onClick={() => void reports.authorize()}><LockKeyholeOpen aria-hidden="true" />Autorizar pasta</Button>}
      {reports.access === 'sem-pasta' && <Button type="button" variant="outline" size="sm" onClick={() => void reports.choose()}><FolderOpen aria-hidden="true" />Selecionar pasta</Button>}
      <PickPdf pick={file => void choose(file)} disabled={!!busy} label={label} />
    </div>
    {reports.problem && <Progress problem={reports.problem} />}
    {found && !item && !busy && <p className="sd-caption">{found.length ? (kind === 'saida' ? `Nenhum relatório de saída cita “NF ${flow.number}” nas Observações.` : 'Nenhum relatório confere com esta nota.') + ' Escolha um da lista ou outro PDF.' : 'Nenhum PDF dos últimos 90 dias na pasta dos relatórios.'}</p>}
    {item && report && <>
      <p className={report.matches ? 'sd-caption' : 'sd-caption sd-warning'}>{report.matches ? 'Confere com o processo: ' + (report.evidence.join(', ') || 'dados da nota') + '.'
        : report.kind !== kind ? 'O PDF não parece um ' + label + '. Confira antes de salvar.' : 'Os dados não conferem com esta nota. Confira antes de salvar.'}{report.warning && ' ' + report.warning}</p>
      <div className="sd-workspace">
        {!doc ? error ? <p role="alert" className="sd-caption sd-warning">{error}</p> : <Skeleton className="opme-sk-page" />
          : kind === 'entrada' && box ? <SignatureArea pdf={doc} box={box} change={setBox} label={'Página ' + box.page + ' da entrada'} />
          : <div className="sd-stage"><PdfPage pdf={doc} page={page} label={'Página ' + page + ' do ' + label} /></div>}
        <div>
          <dl className="sd-facts">
            <div><dt>Arquivo</dt><dd>{item.file.name}</dd></div>
            {report.number && <div><dt>{kind === 'saida' ? 'NF nas observações' : 'Documento'}</dt><dd>{report.number}</dd></div>}
            {report.supplier && <div><dt>Fornecedor</dt><dd>{report.supplier}</dd></div>}
            {report.total && <div><dt>Total</dt><dd>R$ {report.total}</dd></div>}
            <div><dt>Páginas</dt><dd>{report.pages || doc?.numPages || '—'}</dd></div>
            <div><dt>Será salvo como</dt><dd>{flow.nameOf(kind)}</dd></div>
          </dl>
          {kind === 'entrada' ? <p className="sd-caption">Arraste a área da assinatura ou use as setas para ajustar.</p>
            : doc && doc.numPages > 1 && <div className="sd-pages" role="group" aria-label="Página exibida">{Array.from({ length: Math.min(doc.numPages, 12) }, (_, i) => i + 1).map(n =>
              <Button key={n} type="button" size="sm" variant={n === page ? 'secondary' : 'outline'} aria-pressed={n === page} onClick={() => setPage(n)}>{n}</Button>)}</div>}
        </div>
      </div>
      <div className="opme-actions"><Button type="button" disabled={!!busy || !flow.key || !flow.opened?.dir || (kind === 'entrada' && !box)} onClick={() => void save()}><Save aria-hidden="true" />{kind === 'entrada' ? 'Salvar entrada' : 'Salvar saída'}</Button></div>
    </>}
    {(item ? options.length > 1 : options.length > 0) && <details className="opme-others" open={listing || !item} onToggle={e => { if (item) setListing(e.currentTarget.open) }}><summary>{item ? 'Outros relatórios da pasta' : 'Relatórios da pasta'}</summary>
      <ul className="sd-list">{options.map(o => <li key={o.file.name}><label className="sd-option"><input type="radio" name={'opme-' + kind + '-opcao'} checked={o.file === picked} disabled={!!busy} onChange={() => { setListing(true); void select(o) }} />
        <span><strong>{o.file.name}</strong><small>{[{ entrada: 'Entrada', saida: 'Saída', outro: 'Outro documento' }[o.report.kind as 'entrada'], o.report.number && (kind === 'saida' ? 'NF ' : 'documento ') + o.report.number, kind === 'saida' && o.report.evidence.includes('Nome do paciente') && 'mesmo paciente', o.report.supplier].filter(Boolean).join(' · ')}</small></span></label></li>)}</ul></details>}
  </DocumentSection>
}
