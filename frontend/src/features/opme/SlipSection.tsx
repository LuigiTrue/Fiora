import { useRef, useState } from 'react'
import { FolderSearch, Save } from 'lucide-react'
import { linkSlips, readSlips, saveSupplier, batches, type OpmeSlip } from '@/api/opme'
import { SegmentedChoice } from '@/components/shared/SegmentedChoice'
import { Button } from '@/components/ui/button'
import { Skeleton } from '@/components/ui/skeleton'
import { containsInvoiceNumber } from '@/features/capture/storage'
import { readPdf } from '@/features/capture/supporting/files'
import { usePdf, useRun } from '@/features/capture/supporting/shared'
import { date, money } from '@/lib/format'
import { DocumentSection, PickPdf } from './StepParts'
import { PdfPage } from './PdfPage'
import { pdfsIn, subfolder } from './folders'
import { slipsFolder } from './names'
import { compareSlip } from './slips'
import type { ProcessState } from './useProcess'

type Item = { file: File; slip: OpmeSlip; data: Uint8Array<ArrayBuffer>; from: 'pasta' | 'mes' | 'computador' }
const maxPayment = 600

export function SlipSection({ flow }: { flow: ProcessState }) {
  const { busy, setBusy, problem, setProblem, run } = useRun()
  const { process, invoice, company, opened } = flow
  const registered = process?.documents.some(d => d.kind === 'boleto' && d.name)
  const [open, setOpen] = useState(false)
  const [mode, setMode] = useState<'boleto' | 'dados'>(process?.payment && !registered ? 'dados' : 'boleto')
  const [item, setItem] = useState<Item>()
  const [found, setFound] = useState<{ file: File; slip: OpmeSlip; suggested: boolean }[]>()
  // Marca a opção no clique; a leitura do PDF vem depois.
  const [picked, setPicked] = useState<File>()
  const [typed, setTyped] = useState<string>()
  const [remember, setRemember] = useState(true)
  const { doc, error } = usePdf(item?.data)
  const field = useRef<HTMLTextAreaElement>(null)
  const payment = typed ?? process?.payment ?? company?.payment ?? invoice?.payment ?? ''
  const check = item && compareSlip(item.slip, invoice, flow.number)

  async function choose(file: File, from: Item['from'], known?: OpmeSlip) {
    setPicked(file)
    await run('Lendo o boleto…', async signal => {
      const data = await readPdf(file)
      setItem({ file, data, from, slip: known ?? (await readSlips([file], signal))[0] })
      if (from === 'pasta') setOpen(true)
    })
  }

  async function search() {
    const month = opened?.month
    if (!month) return
    await run('Procurando nos boletos sem nota…', async signal => {
      const dir = await subfolder(month.dir, slipsFolder)
      const files = dir ? await pdfsIn(dir) : []
      const slips: OpmeSlip[] = []
      for (const lot of batches(files)) slips.push(...await readSlips(lot, signal))
      const links = invoice && slips.length ? await linkSlips([invoice], slips, signal) : []
      const list = files.map((file, i) => ({ file, slip: slips[i], suggested: links.some(l => l.slip === i) || containsInvoiceNumber(file.name, Number(flow.number)) }))
      setFound(list.sort((a, b) => Number(b.suggested) - Number(a.suggested)))
    }, 180, 'A pasta dos boletos não foi lida. Tente de novo.')
  }

  async function save() {
    if (!item) return
    const done = await run('Gravando na pasta do paciente…', async signal => {
      const name = item.from === 'pasta' ? item.file.name : flow.nameOf('boleto')
      // O boleto substitui os dados para pagamento que estavam na descrição do cartão.
      await flow.store('boleto', name, item.from === 'pasta' ? undefined : item.data, { ...(item.slip.due ? { due: item.slip.due } : {}), ...(process?.payment ? { payment: '' } : {}) }, signal, setBusy)
      const loose = item.from === 'mes' && opened?.month && await subfolder(opened.month.dir, slipsFolder)
      if (loose) await loose.removeEntry(item.file.name).catch(() => undefined)
    }, 180, 'O boleto não foi salvo. Confira a pasta e tente de novo.')
    if (done) { setItem(undefined); setFound(undefined); setOpen(false) }
  }

  async function savePayment() {
    if (!payment.trim()) { setProblem('Informe os dados para pagamento.'); field.current?.focus(); return }
    const done = await run('Registrando os dados para pagamento…', async signal => {
      await flow.save({ payment: payment.trim() }, signal)
      if (remember && flow.cnpj && payment.trim() !== company?.payment) {
        const supplier = await saveSupplier({ cnpj: flow.cnpj, name: flow.supplier, payment: payment.trim() }, signal)
        flow.setKnown(old => [...old.filter(s => s.cnpj !== supplier.cnpj), supplier])
      }
      setTyped(undefined)
    }, 60, 'Os dados para pagamento não foram salvos. Tente de novo.')
    if (done) setOpen(false)
  }

  const paid = !!process?.payment && !registered
  return <DocumentSection kind="boleto" flow={flow} busy={busy} problem={problem} open={open} setOpen={value => { setOpen(value); if (!value) setItem(undefined) }}
    adopt={file => void choose(file, 'pasta')}
    done={paid && <div className="opme-done"><span><strong>Sem boleto</strong><small>Os dados para pagamento vão na descrição do cartão.</small></span>
      <Button type="button" size="sm" variant="ghost" disabled={!!busy} aria-expanded={open} onClick={() => setOpen(!open)}>{open ? 'Manter dados' : 'Alterar pagamento'}</Button></div>}>
    <SegmentedChoice legend="Forma de pagamento" hideLegend size="sm" value={mode} disabled={!!busy} onChange={setMode} options={[{ value: 'boleto', label: 'Boleto' }, { value: 'dados', label: 'Sem boleto' }]} />
    {mode === 'dados' ? <>
      <label className="opme-field">Dados para pagamento<textarea autoComplete="off" spellCheck={false} ref={field} rows={6} maxLength={maxPayment} value={payment} disabled={!!busy} onChange={e => setTyped(e.target.value)}
        placeholder={'Favorecido\nCNPJ\nBanco, agência e conta\nChave Pix'} />
        <small>{payment.length} de {maxPayment} caracteres. Entram no fim da descrição do cartão.</small></label>
      {flow.cnpj && <label className="opme-check"><input type="checkbox" checked={remember} disabled={!!busy} onChange={e => setRemember(e.target.checked)} /><span>Guardar para as próximas notas deste fornecedor</span></label>}
      <div className="opme-actions"><Button type="button" disabled={!!busy || !flow.key} onClick={() => void savePayment()}><Save aria-hidden="true" />Salvar dados</Button></div>
    </> : <>
      <div className="opme-actions" data-align="start">
        <Button type="button" variant="outline" size="sm" disabled={!!busy || !opened?.month} onClick={() => void search()}><FolderSearch aria-hidden="true" />Procurar nos boletos</Button>
        <PickPdf pick={file => void choose(file, 'computador')} disabled={!!busy} label="boleto" /></div>
      {found && (found.length ? <div className="opme-others" role="group" aria-label="Boletos sem nota neste mês"><p className="sd-caption">Boletos sem nota neste mês</p><ul className="sd-list">{found.map(f => <li key={f.file.name}><label className="sd-option">
        <input type="radio" name="opme-boleto-opcao" checked={picked === f.file} disabled={!!busy && picked !== f.file} onChange={() => void choose(f.file, 'mes', f.slip)} />
        <span><strong>{f.file.name}{f.suggested && ' · sugerido'}</strong><small>{[money(f.slip.amount, 'Valor não lido'), f.slip.due && 'vence ' + date(f.slip.due), f.slip.document].filter(Boolean).join(' · ')}</small></span></label></li>)}</ul></div>
        : <p className="sd-caption">Nenhum boleto sem nota na pasta BOLETOS deste mês.</p>)}
      {item && check && <>
        <p className={check.ok ? 'sd-caption' : 'sd-caption sd-warning'}>{check.text}{item.slip.warning && ' ' + item.slip.warning}</p>
        <div className="sd-workspace">
          {doc ? <div className="sd-stage"><PdfPage pdf={doc} page={1} label="Boleto" /></div> : error ? <p role="alert" className="sd-caption sd-warning">{error}</p> : <Skeleton className="opme-sk-page" />}
          <div><dl className="sd-facts">
            <div><dt>Valor</dt><dd>{money(item.slip.amount, 'Não identificado')}</dd></div>
            <div><dt>Vencimento</dt><dd>{item.slip.due ? date(item.slip.due) : 'Não identificado'}</dd></div>
            <div><dt>Número do documento</dt><dd>{item.slip.document ?? 'Não identificado'}{item.slip.origin === 'PV' && ' (pedido)'}</dd></div>
            <div><dt>Beneficiário</dt><dd>{item.slip.beneficiary ?? 'Não identificado'}</dd></div>
            <div><dt>Arquivo</dt><dd>{item.file.name}</dd></div>
          </dl></div>
        </div>
        <div className="opme-actions"><Button type="button" disabled={!!busy || !flow.key || !opened?.dir} onClick={() => void save()}><Save aria-hidden="true" />Confirmar boleto</Button></div>
      </>}
    </>}
  </DocumentSection>
}
