import { useEffect, useRef, useState, type ChangeEvent } from 'react'
import { FileUp, FolderSearch, Send } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { Skeleton } from '@/components/ui/skeleton'
import { Spinner } from '@/components/ui/spinner'
import { analyzeEntry, findEntry, saveEntry, type EntryAnalysis, type InvoiceEntry, type SupportingBox } from '@/api/supporting'
import type { Receipt } from '@/api/autentique'
import { destination, permitted, type Destination } from '../destination'
import type { Result } from '../workflow'
import { SignatureArea } from './SignatureArea'
import { answered, blankEntry, EntryFields, fromReceipt, fromStored, toInput, type EntryForm } from './EntryRecord'
import { confirmDelivery, deliver, ReceiptLine, usePdf, useRun, type Delivery, type Sending } from './shared'
import { entryCandidates, readPdf, saveToFolder, supportingName } from './files'
import type { SectionState } from './QuotationSection'

type Entry = { name: string; data: Uint8Array<ArrayBuffer>; analysis: EntryAnalysis }
type Props = {
  result: Result
  username: string
  sending?: Omit<Sending, 'title'>
  unavailable?: string
  registered?: Receipt
  report: (state: SectionState) => void
  folder: () => Promise<Destination | undefined>
}

const matches = (a: EntryAnalysis) => a.numberMatches && a.cnpjMatches

// Sem leitura do PDF, a assinatura fica centralizada perto do rodapé da última página.
function fallbackBox(analysis: EntryAnalysis, width: number, height: number): SupportingBox {
  return analysis.placement ?? { page: analysis.pages, pageWidth: width, pageHeight: height,
    x: Math.max(0, (width - 200) / 2), y: Math.max(0, height - 120), width: 200, height: 60 }
}

export function EntrySection({ result, username, sending, unavailable, registered, report, folder: nfFolder }: Props) {
  const { busy, setBusy, problem, setProblem, run } = useRun()
  const [folder, setFolder] = useState<Destination | null>()
  const [access, setAccess] = useState<PermissionState>()
  const [candidates, setCandidates] = useState<Entry[]>()
  const [entry, setEntry] = useState<Entry>()
  const [box, setBox] = useState<SupportingBox>()
  const [delivery, setDelivery] = useState<Delivery>({ receipt: registered })
  const [saved, setSaved] = useState(false)
  // Entrada já gravada desta NF; indefinida enquanto a consulta não responde.
  const [stored, setStored] = useState<InvoiceEntry | null>()
  const [form, setForm] = useState<EntryForm>(blankEntry)
  const [invalid, setInvalid] = useState(false)
  const [editing, setEditing] = useState(false)
  const upload = useRef<HTMLInputElement>(null)
  const { doc, error: previewError } = usePdf(entry?.data)
  const receipt = delivery.receipt?.status === 'sent' ? delivery.receipt : registered?.status === 'sent' ? registered : undefined
  const number = result.invoice.numero

  useEffect(() => { if (registered && !delivery.receipt) setDelivery({ receipt: registered }) }, [registered])
  useEffect(() => { report({ saved, sent: !!receipt, busy: !!busy }) }, [saved, receipt, busy])

  useEffect(() => {
    const controller = new AbortController()
    findEntry(result.key, controller.signal).then(found => { setStored(found ?? null); if (found) setForm(fromStored(found)) })
      .catch(() => { if (!controller.signal.aborted) setStored(null) })
    return () => controller.abort()
  }, [result.key])

  useEffect(() => {
    let active = true
    destination(username, undefined, 'entradas').then(async handle => {
      if (!active) return
      setFolder(handle ?? null)
      if (!handle) return
      const state = await handle.queryPermission({ mode: 'readwrite' })
      if (!active) return
      setAccess(state)
      if (state === 'granted' && !registered) void scan(handle)
    }).catch(() => { if (active) setFolder(null) })
    return () => { active = false }
  }, [username])

  // O tamanho da página só é conhecido depois que o PDF abre. A sugestão do servidor já traz as medidas.
  useEffect(() => {
    if (!doc || !entry || box) return
    let active = true
    void doc.getPage(entry.analysis.pages).then(page => {
      const { width, height } = page.getViewport({ scale: 1 })
      if (active) setBox(fallbackBox(entry.analysis, width, height))
    }).catch(() => undefined)
    return () => { active = false }
  }, [doc, entry, box])

  function select(item: Entry) {
    setEntry(item)
    setBox(item.analysis.placement ?? undefined)
    // O que já foi gravado, conferido por alguém, vale mais que a leitura do PDF.
    if (!stored) setForm(fromReceipt(item.analysis))
  }

  /** Sem a SC, ou a escolha de entrada sem solicitação, nada é salvo. */
  function ready() {
    if (answered(form)) return true
    setInvalid(true)
    document.getElementById('sd-entry-sc')?.focus()
    return false
  }

  async function record(signal: AbortSignal) {
    const saved = await saveEntry(toInput(result.key, form), signal)
    setStored(saved)
    setForm(fromStored(saved))
    setInvalid(false)
  }

  async function saveRecord() {
    if (ready() && await run('Salvando os dados da entrada…', record, 60, 'Os dados da entrada não foram salvos. Tente de novo.')) setEditing(false)
  }

  async function scan(handle: Destination) {
    await run('Procurando o comprovante da NF ' + number + '…', async signal => {
      const files = await entryCandidates(handle, number, signal)
      const analyzed: Entry[] = []
      for (const file of files) {
        setBusy('Lendo ' + file.name + '…')
        const data = await readPdf(file.file).catch(() => undefined)
        if (!data) continue
        const analysis = await analyzeEntry(data, { number: String(number), cnpj: result.invoice.cnpj }, signal).catch(() => undefined)
        if (!analysis) continue
        const item = { name: file.name, data, analysis }
        analyzed.push(item)
        if (matches(analysis)) { select(item); break }
      }
      setCandidates(analyzed)
    }, 120, 'Não foi possível ler a pasta das entradas.')
  }

  async function authorize() {
    if (!folder) return
    try {
      if (!await permitted(folder)) { setProblem('O navegador não liberou a leitura da pasta das entradas.'); return }
      setAccess('granted')
      await scan(folder)
    } catch { setProblem('O navegador não liberou a leitura da pasta das entradas.') }
  }

  async function local(event: ChangeEvent<HTMLInputElement>) {
    const file = event.target.files?.[0]
    event.target.value = ''
    if (!file) return
    await run('Lendo o comprovante…', async signal => {
      const data = await readPdf(file)
      const analysis = await analyzeEntry(data, { number: String(number), cnpj: result.invoice.cnpj }, signal)
      select({ name: file.name, data, analysis })
    })
  }

  async function submit(send: boolean) {
    if (!entry || !box || !ready()) return
    await run('Salvando os dados da entrada…', async signal => {
      await record(signal)
      setBusy('Salvando o comprovante na pasta da NF…')
      await saveToFolder(await nfFolder(), supportingName(result, 'entrada'), entry.data, signal)
      setSaved(true)
      if (!send || !sending) return
      setBusy('Enviando o comprovante ao Autentique…')
      const title = ('Entrada · NF ' + number + ' · ' + result.invoice.fornecedor).slice(0, 150)
      const outcome = await deliver('entrada', entry.data, { ...sending, title }, box, signal)
      setDelivery(outcome)
      if (outcome.error) setProblem(outcome.error)
    }, 120, 'O comprovante não foi salvo. Confira a pasta da NF e tente novamente.')
  }

  async function check() {
    if (!sending) return
    await run('Conferindo o envio no Autentique…', async signal => {
      const outcome = await confirmDelivery('entrada', sending.key, sending.sandbox, signal)
      setDelivery(outcome)
      if (outcome.error) setProblem(outcome.error)
    })
  }

  const analysis = entry?.analysis
  return <section className="sd-section" aria-labelledby="sd-entry" aria-busy={!!busy}>
    <h3 id="sd-entry">Comprovante de entrada<small data-state={receipt ? 'done' : undefined}>{receipt ? 'Enviado' : saved ? 'Salvo na pasta' : 'Pendente'}</small></h3>
    {receipt ? <>
      <ReceiptLine receipt={receipt} />
      {stored === undefined ? <Skeleton className="h-5 w-72" aria-label="Consultando a entrada" /> : stored && !editing ? <div className="flex flex-wrap items-center gap-2">
        <p className="sd-caption">{stored.withoutSolicitation ? 'Entrada sem solicitação de compras' : (stored.solicitations.length > 1 ? 'SCs ' : 'SC ') + stored.solicitations.join(', ')}
          {stored.entryCode && ' · entrada ' + stored.entryCode}{stored.registeredBy && ' · registrada por ' + stored.registeredBy}</p>
        <Button type="button" variant="ghost" size="sm" onClick={() => setEditing(true)}>Corrigir</Button></div>
        : <><EntryFields form={form} change={setForm} invalid={invalid} disabled={!!busy} />
          {(busy || problem) && <p role={problem ? 'alert' : 'status'} className={'sd-caption' + (problem ? ' sd-warning' : '')}>{busy || problem}</p>}
          <div className="flex justify-end"><Button type="button" variant="outline" disabled={!!busy} onClick={() => void saveRecord()}>Salvar dados da entrada</Button></div></>}
    </> : <>
      {folder === undefined ? <Skeleton className="h-5 w-72" aria-label="Verificando a pasta das entradas" />
        : folder === null ? <p className="sd-caption">Configure a pasta onde o navegador salva os comprovantes em Configurações → Integrações documentais, ou escolha o PDF do computador.</p>
        : access !== 'granted' && <p className="sd-caption">O navegador pede autorização para ler a pasta {folder.name}.</p>}
      <div className="flex flex-wrap gap-2">
        {folder && access !== 'granted' && <Button type="button" variant="outline" disabled={!!busy} onClick={() => void authorize()}>
          <FolderSearch />Autorizar e procurar</Button>}
        {folder && access === 'granted' && <Button type="button" variant="outline" disabled={!!busy} onClick={() => void scan(folder)}>
          <FolderSearch />Procurar de novo</Button>}
        <Button type="button" variant="ghost" disabled={!!busy} onClick={() => upload.current?.click()}><FileUp />Escolher PDF do computador</Button>
        <input ref={upload} type="file" accept="application/pdf,.pdf" className="sr-only" tabIndex={-1} aria-hidden onChange={e => void local(e)} />
      </div>

      {candidates && !entry && (candidates.length ? <fieldset className="m-0 grid min-w-0 gap-2 border-0 p-0">
        <legend className="mb-1 text-sm font-semibold">Nenhum comprovante confere com a NF {number}. Escolha um destes ou outro PDF.</legend>
        <ul className="sd-list">{candidates.map(c => <li key={c.name}>
          <label className="sd-option"><input type="radio" name="sd-entry" disabled={!!busy} onChange={() => select(c)} />
            <span><strong>{c.name}</strong><small>Documento {c.analysis.number ?? 'não identificado'} · {c.analysis.supplier ?? 'fornecedor não identificado'}</small></span>
          </label></li>)}</ul>
      </fieldset> : <p className="sd-caption">Nenhum PDF recente na pasta das entradas. Salve o comprovante nela ou escolha o PDF do computador.</p>)}

      {entry && analysis && <div className="grid min-w-0 gap-3">
        <span className={matches(analysis) ? 'sd-caption' : 'sd-caption sd-warning'}>
          {matches(analysis) ? 'Comprovante confere com o número e o CNPJ da NF.' :
            !analysis.numberMatches && !analysis.cnpjMatches ? 'O número e o CNPJ do comprovante não conferem com a NF. Confira antes de enviar.' :
            !analysis.numberMatches ? 'O número do documento não confere com a NF. Confira antes de enviar.' : 'O CNPJ não confere com a NF. Confira antes de enviar.'}
          {analysis.warning && ' ' + analysis.warning}</span>
        <div className="sd-workspace">
          {doc && box ? <SignatureArea pdf={doc} box={box} change={setBox} label={'Página ' + box.page + ' do comprovante'} />
            : previewError ? <p role="alert" className="sd-caption sd-warning">{previewError}</p>
            : <Skeleton className="h-72 w-full" aria-label="Abrindo a página" />}
          <div>
            <dl className="sd-facts">
              <div><dt>Arquivo</dt><dd>{entry.name}</dd></div>
              <div><dt>Documento</dt><dd>{analysis.number ?? 'Não identificado'}</dd></div>
              <div><dt>Fornecedor</dt><dd>{analysis.supplier ?? 'Não identificado'}</dd></div>
              <div><dt>CNPJ</dt><dd>{analysis.cnpj ?? 'Não identificado'}</dd></div>
              {analysis.total && <div><dt>Total</dt><dd>R$ {analysis.total}</dd></div>}
              <div><dt>Salvo como</dt><dd>{supportingName(result, 'entrada')}</dd></div>
            </dl>
            <p className="sd-caption">A assinatura vai na última página, acima de “Responsável pela entrada”. Arraste ou use as setas para corrigir.</p>
          </div>
        </div>
        <EntryFields form={form} change={setForm} invalid={invalid} disabled={!!busy} />
      </div>}

      {(busy || problem || delivery.error || unavailable) && <p role={problem || delivery.error ? 'alert' : 'status'}
        className={'m-0 flex items-center gap-2 text-sm wrap-anywhere ' + (problem || delivery.error ? 'text-destructive' : 'text-muted-foreground')}>
        {busy && <Spinner />}{busy || problem || delivery.error || unavailable}</p>}
      {entry && <div className="flex flex-wrap justify-end gap-2">
        {delivery.uncertain && <Button type="button" variant="outline" disabled={!!busy || !sending} onClick={() => void check()}>Conferir envio</Button>}
        {!delivery.uncertain && <Button type="button" variant={sending && !unavailable ? 'outline' : 'default'} disabled={!!busy || !box}
          onClick={() => void submit(false)}>Só salvar na pasta</Button>}
        {!delivery.uncertain && sending && !unavailable && <Button type="button" disabled={!!busy || !box} onClick={() => void submit(true)}>
          <Send />Salvar e enviar para assinatura</Button>}
      </div>}
    </>}
  </section>
}
