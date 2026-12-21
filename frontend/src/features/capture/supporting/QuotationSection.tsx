import { useEffect, useRef, useState, type ChangeEvent } from 'react'
import { ExternalLink, FileUp, Search, Send } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { Skeleton } from '@/components/ui/skeleton'
import { Spinner } from '@/components/ui/spinner'
import { driveFile, findQuotation, linkQuotation, quotationFiles, type DriveFile, type DriveFolder, type DriveQuotation, type DriveStatus } from '@/api/drive'
import { analyzeQuotation, extractPages, type QuotationAnalysis, type SupportingBox } from '@/api/supporting'
import type { Receipt } from '@/api/autentique'
import type { Destination } from '../destination'
import type { Result } from '../workflow'
import { SignatureArea } from './SignatureArea'
import { confirmDelivery, deliver, pageList, ReceiptLine, usePdf, useRun, type Delivery, type Sending } from './shared'
import { readPdf, safeName, saveToFolder, supportingName } from './files'

type Folder = Pick<DriveFolder, 'id' | 'name' | 'path' | 'url'> & { linked?: boolean }
type Report = { name: string; data: Uint8Array<ArrayBuffer>; fileId?: string; analysis: QuotationAnalysis }
export type SectionState = { saved: boolean; sent: boolean; busy: boolean; quotation?: string }

type Props = {
  result: Result
  drive?: DriveStatus | null
  sending?: Omit<Sending, 'title'>
  unavailable?: string
  registered?: Receipt
  quotation: string
  setQuotation: (value: string) => void
  report: (state: SectionState) => void
  folder: () => Promise<Destination | undefined>
}

const matchLabels: Record<string, string> = {
  CNPJ: 'Página localizada pelo CNPJ do fornecedor.',
  Nome: 'Página localizada pelo nome do fornecedor. Confira antes de enviar.',
}

export function QuotationSection({ result, drive, sending, unavailable, registered, quotation, setQuotation, report, folder: nfFolder }: Props) {
  const { busy, setBusy, problem, setProblem, run } = useRun()
  const [search, setSearch] = useState<DriveQuotation>()
  const [folder, setFolder] = useState<Folder>()
  const [files, setFiles] = useState<DriveFile[]>()
  const [checked, setChecked] = useState<Set<string>>(new Set())
  const [copied, setCopied] = useState<Set<string>>(new Set())
  const [source, setSource] = useState<Report>()
  const [pages, setPages] = useState<number[]>([])
  const [box, setBox] = useState<SupportingBox>()
  const [delivery, setDelivery] = useState<Delivery>({ receipt: registered })
  const [saved, setSaved] = useState(false)
  const upload = useRef<HTMLInputElement>(null)
  const { doc, error: previewError } = usePdf(source?.data)
  const receipt = delivery.receipt?.status === 'sent' ? delivery.receipt : registered?.status === 'sent' ? registered : undefined
  const valid = /^[0-9]{7}$/.test(quotation)
  const connected = !!drive?.connected && !!drive.rootConfigured
  const analysis = source?.analysis
  const signaturePage = box?.page
  const sorted = [...pages].sort((a, b) => a - b)

  useEffect(() => { if (registered && !delivery.receipt) setDelivery({ receipt: registered }) }, [registered])
  useEffect(() => { report({ saved, sent: !!receipt, busy: !!busy, quotation: valid ? quotation : undefined }) }, [saved, receipt, quotation, busy])
  // Com o Drive conectado e o número da cotação nas informações da NF, a busca começa sozinha.
  // O adiamento evita que a montagem dupla do modo estrito cancele a primeira busca.
  useEffect(() => {
    if (!connected || !valid || receipt) return
    const timer = setTimeout(() => void find())
    return () => clearTimeout(timer)
  }, [connected])

  function placement(page: number) {
    return analysis?.details.find(d => d.page === page)?.placement
  }

  async function analyze(input: Omit<Report, 'analysis'>, signal: AbortSignal) {
    setBusy('Procurando a página do fornecedor…')
    const found = await analyzeQuotation(input.data, {
      cnpj: result.invoice.cnpj, supplier: result.invoice.fornecedor, quotation: valid ? quotation : undefined }, signal)
    setSource({ ...input, analysis: found })
    setPages(found.suggested)
    const last = found.suggested.at(-1)
    setBox(last ? found.details.find(d => d.page === last)?.placement : undefined)
  }

  async function choose(file: DriveFile, signal: AbortSignal) {
    setBusy('Baixando ' + file.name + '…')
    const { data } = await driveFile(file.id, signal)
    await analyze({ name: file.name, data, fileId: file.id }, signal)
  }

  async function open(target: Folder, signal: AbortSignal) {
    setFolder(target)
    setFiles(undefined)
    setSource(undefined)
    setBusy('Listando os documentos da pasta…')
    const list = await quotationFiles(target.id, valid ? quotation : undefined, signal)
    setFiles(list)
    // XML na pasta da NF quebraria a conferência da sincronização. Os demais seguem marcados.
    setChecked(new Set(list.filter(f => !/\.xml$/i.test(f.name)).map(f => f.id)))
    const signable = list.filter(f => f.signable)
    if (signable.length === 1) await choose(signable[0], signal)
  }

  async function find() {
    if (!valid) { setProblem('Informe os 7 dígitos da cotação.'); return }
    setSearch(undefined)
    setFolder(undefined)
    setFiles(undefined)
    setSource(undefined)
    await run('Procurando a cotação no Google Drive…', async signal => {
      const found = await findQuotation(quotation, signal)
      setSearch(found)
      const linked = found.linked
      const strong = found.folders.filter(f => f.strong)
      const target: Folder | undefined = linked
        ? { id: linked.folderId, name: linked.folderName, path: linked.folderPath, url: linked.folderUrl, linked: true }
        : strong.length === 1 ? strong[0] : found.folders.length === 1 ? found.folders[0] : undefined
      if (target) await open(target, signal)
    })
  }

  function toggle(page: number) {
    const next = pages.includes(page) ? pages.filter(p => p !== page) : [...pages, page]
    setPages(next)
    if (!next.includes(signaturePage ?? 0)) {
      const last = [...next].sort((a, b) => a - b).at(-1)
      setBox(last ? placement(last) : undefined)
    }
  }

  async function local(event: ChangeEvent<HTMLInputElement>) {
    const file = event.target.files?.[0]
    event.target.value = ''
    if (!file) return
    await run('Lendo o PDF da cotação…', async signal => {
      const data = await readPdf(file)
      await analyze({ name: file.name, data }, signal)
    })
  }

  async function submit(send: boolean) {
    if (!source || !box || !pages.length) return
    await run('Salvando os documentos da cotação…', async signal => {
      const target = await nfFolder()
      const done = new Set(copied)
      for (const file of files?.filter(f => checked.has(f.id) && !done.has(f.id)) ?? []) {
        setBusy('Copiando ' + file.name + '…')
        const fetched = file.id === source.fileId ? { name: file.name, data: source.data } : await driveFile(file.id, signal)
        await saveToFolder(target, safeName(fetched.name || file.name), fetched.data, signal)
        done.add(file.id)
        setCopied(new Set(done))
      }
      setBusy('Separando a página do fornecedor…')
      const pdf = await extractPages(source.data, sorted, signal)
      await saveToFolder(target, supportingName(result, 'cotacao'), pdf, signal)
      setSaved(true)
      if (folder && !folder.linked && valid) {
        setBusy('Vinculando a pasta à cotação…')
        await linkQuotation(quotation, folder.id, signal)
        setFolder({ ...folder, linked: true })
      }
      if (!send || !sending) return
      setBusy('Enviando a página ao Autentique…')
      const title = ('Cotação ' + (valid ? quotation + ' · ' : '') + 'NF ' + result.invoice.numero + ' · ' + result.invoice.fornecedor).slice(0, 150)
      const outcome = await deliver('cotacao', pdf, { ...sending, title }, { ...box, page: sorted.indexOf(box.page) + 1 }, signal)
      setDelivery(outcome)
      if (outcome.error) setProblem(outcome.error)
    }, 240, 'Os documentos não foram salvos. Confira a pasta da NF e tente novamente.')
  }

  async function check() {
    if (!sending) return
    await run('Conferindo o envio no Autentique…', async signal => {
      const outcome = await confirmDelivery('cotacao', sending.key, sending.sandbox, signal)
      setDelivery(outcome)
      if (outcome.error) setProblem(outcome.error)
    })
  }

  const detail = signaturePage ? analysis?.details.find(d => d.page === signaturePage) : undefined
  const ready = !!source && !!box && pages.length > 0 && pages.includes(box.page)
  return <section className="sd-section" aria-labelledby="sd-quotation" aria-busy={!!busy}>
    <h3 id="sd-quotation">Cotação{valid && ' ' + quotation}<small data-state={receipt ? 'done' : undefined}>{receipt ? 'Enviada' : saved ? 'Salva na pasta' : 'Pendente'}</small></h3>
    {receipt ? <ReceiptLine receipt={receipt} /> : <>
      <form className="flex flex-wrap items-end gap-2" onSubmit={e => { e.preventDefault(); void find() }}>
        <label className="grid min-w-0 gap-1 text-sm font-medium" htmlFor="sd-quote-number">Número da cotação
          <Input id="sd-quote-number" inputMode="numeric" autoComplete="off" maxLength={7} className="h-10 w-36 tabular-nums"
            value={quotation} aria-invalid={!!quotation && !valid} disabled={!!busy}
            onChange={e => { setQuotation(e.target.value.replace(/\D/g, '')); setProblem('') }} /></label>
        <Button type="submit" variant="outline" disabled={!!busy || !valid || !connected}><Search />Buscar no Drive</Button>
        <Button type="button" variant="ghost" disabled={!!busy} onClick={() => upload.current?.click()}><FileUp />Usar PDF do computador</Button>
        <input ref={upload} type="file" accept="application/pdf,.pdf" className="sr-only" tabIndex={-1} aria-hidden onChange={e => void local(e)} />
      </form>
      {drive === undefined ? <Skeleton className="h-5 w-64" aria-label="Verificando o Google Drive" />
        : !connected && <p className="sd-caption">{drive === null ? 'Não foi possível consultar o Google Drive.' :
          !drive.clientConfigured || !drive.rootConfigured ? 'O Google Drive ainda não foi configurado no servidor.' :
          'O Google Drive está desconectado. Um administrador pode conectá-lo em Configurações → Google Drive.'} Use o PDF do computador, se precisar.</p>}

      {search && !folder && (search.folders.length ? <fieldset className="m-0 grid min-w-0 gap-2 border-0 p-0">
        <legend className="mb-1 text-sm font-semibold">Qual pasta é a da cotação {quotation}?</legend>
        <ul className="sd-list">{search.folders.map(f => <li key={f.id}>
          <label className="sd-option"><input type="radio" name="sd-folder" disabled={!!busy}
            onChange={() => void run('Abrindo a pasta…', signal => open(f, signal))} />
            <span><strong>{f.name}</strong><small>{f.path}</small></span></label></li>)}</ul>
      </fieldset> : <p className="sd-caption">Nenhuma pasta com a cotação {quotation} no índice do Drive. Confira o número, atualize o índice em Configurações → Google Drive ou use o PDF do computador.</p>)}

      {folder && <div className="flex flex-wrap items-center justify-between gap-2 text-sm">
        <span className="min-w-0 wrap-anywhere"><strong>{folder.name}</strong>{folder.linked && <span className="text-muted-foreground"> · vínculo salvo</span>}
          <br /><span className="text-muted-foreground">{folder.path}</span></span>
        <span className="flex gap-2">
          {search && search.folders.length > 1 && <Button type="button" variant="ghost" size="sm" disabled={!!busy}
            onClick={() => { setFolder(undefined); setFiles(undefined); setSource(undefined) }}>Trocar pasta</Button>}
          <Button type="button" variant="ghost" size="sm" asChild><a href={folder.url} target="_blank" rel="noopener noreferrer"><ExternalLink />Abrir no Drive</a></Button>
        </span>
      </div>}

      {folder && !files && busy && <Skeleton className="h-24 w-full" aria-label="Carregando os documentos da pasta" />}
      {files && <fieldset className="m-0 grid min-w-0 gap-2 border-0 p-0">
        <legend className="mb-1 text-sm font-semibold">Documentos para a pasta da NF e o cartão</legend>
        {files.length ? <ul className="sd-list">{files.map(f => {
          const xml = /\.xml$/i.test(f.name)
          return <li key={f.id} className="grid gap-1">
            <label className="sd-option"><input type="checkbox" checked={checked.has(f.id)} disabled={!!busy || xml}
              onChange={() => setChecked(current => { const next = new Set(current); if (next.has(f.id)) next.delete(f.id); else next.add(f.id); return next })} />
              <span><strong>{f.name}</strong><small>{f.kind}{copied.has(f.id) ? ' · copiado' : ''}{xml ? ' · XML fica fora da pasta da NF' : ''}</small></span></label>
            {/\.pdf$/i.test(f.name) && f.id !== source?.fileId && (f.signable || !files.some(x => x.signable)) &&
              <Button type="button" variant="ghost" size="sm" className="justify-self-start" disabled={!!busy}
                onClick={() => void run('Abrindo o documento…', signal => choose(f, signal))}>Usar este PDF na assinatura</Button>}
          </li>
        })}</ul> : <p className="sd-caption">A pasta está vazia.</p>}
      </fieldset>}

      {analysis && <div className="grid min-w-0 gap-3">
        <div className="grid gap-1">
          <strong className="text-sm wrap-anywhere">Página do fornecedor em {source?.name}</strong>
          <span className={analysis.match === 'Nenhuma' ? 'sd-caption sd-warning' : 'sd-caption'}>
            {matchLabels[analysis.match] ?? 'O fornecedor não foi encontrado no relatório. Marque a página manualmente.'}
            {!analysis.quotationMatches && analysis.quotation && ' O relatório indica a cotação ' + analysis.quotation + '.'}
            {analysis.warning && ' ' + analysis.warning}</span>
        </div>
        <div className="sd-pages" role="group" aria-label="Páginas enviadas para assinatura">
          {pageList(analysis.pages).map(n => {
            const on = pages.includes(n)
            const page = analysis.details.find(d => d.page === n)
            return <Button key={n} type="button" size="sm" variant={on ? 'default' : 'outline'} aria-pressed={on} disabled={!!busy}
              title={page?.supplier ?? undefined} onClick={() => toggle(n)}>
              {n}{analysis.suggested.includes(n) ? ' · sugerida' : ''}</Button>
          })}
        </div>
        {pages.length > 1 && <label className="grid max-w-xs gap-1 text-sm">Página da assinatura
          <select className="h-10 rounded-lg border border-input bg-card px-2" value={signaturePage ?? ''} disabled={!!busy}
            onChange={e => setBox(placement(Number(e.target.value)))}>
            {sorted.map(n => <option key={n} value={n}>Página {n}</option>)}
          </select></label>}
        {box && pages.includes(box.page) && <div className="sd-workspace">
          {doc ? <SignatureArea pdf={doc} box={box} change={setBox} label={'Página ' + box.page + ' da cotação'} />
            : previewError ? <p role="alert" className="sd-caption sd-warning">{previewError}</p>
            : <Skeleton className="h-72 w-full" aria-label="Abrindo a página" />}
          <div>
            <dl className="sd-facts">
              <div><dt>Fornecedor na página</dt><dd>{detail?.supplier ?? 'Não identificado'}</dd></div>
              <div><dt>CNPJ</dt><dd>{detail?.cnpj ?? 'Não identificado'}</dd></div>
              {detail?.order && <div><dt>Pedido na cotação</dt><dd>{detail.order}</dd></div>}
              <div><dt>Arquivo salvo como</dt><dd>{supportingName(result, 'cotacao')}</dd></div>
            </dl>
            <p className="sd-caption">Arraste a área ou use as setas (Shift acelera) até o espaço livre abaixo do subtotal.</p>
          </div>
        </div>}
        {!pages.length && <p className="sd-caption sd-warning">Marque ao menos uma página.</p>}
      </div>}

      {(busy || problem || delivery.error || unavailable) && <p role={problem || delivery.error ? 'alert' : 'status'}
        className={'m-0 flex items-center gap-2 text-sm wrap-anywhere ' + (problem || delivery.error ? 'text-destructive' : 'text-muted-foreground')}>
        {busy && <Spinner />}{busy || problem || delivery.error || unavailable}</p>}
      {source && <div className="flex flex-wrap justify-end gap-2">
        {delivery.uncertain && <Button type="button" variant="outline" disabled={!!busy || !sending} onClick={() => void check()}>Conferir envio</Button>}
        {!delivery.uncertain && <Button type="button" variant={sending && !unavailable ? 'outline' : 'default'} disabled={!!busy || !ready}
          onClick={() => void submit(false)}>Só salvar na pasta</Button>}
        {!delivery.uncertain && sending && !unavailable && <Button type="button" disabled={!!busy || !ready} onClick={() => void submit(true)}>
          <Send />Salvar e enviar para assinatura</Button>}
      </div>}
    </>}
  </section>
}
