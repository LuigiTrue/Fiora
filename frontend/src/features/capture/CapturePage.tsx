import { useEffect, useRef, useState, type FormEvent } from 'react'
import { Camera, CircleAlert, FolderOpen, ScanBarcode, Search } from 'lucide-react'
import { check, registered } from '@/api/autentique'
import { register, saveReference } from '@/api/tracking'
import { capture } from '@/api/capture'
import { ApiError } from '@/api/client'
import { Alert, AlertTitle } from '@/components/ui/alert'
import { Button } from '@/components/ui/button'
import { Card, CardContent, CardFooter } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { Spinner } from '@/components/ui/spinner'
import { Switch } from '@/components/ui/switch'
import { CaptureSkeleton } from './CaptureSkeleton'
import { CameraScanner } from './CameraScanner'
import { hasCamera } from './barcode'
import { TrelloCardDialog } from './TrelloCardDialog'
import { SigningDialog } from './signing/SigningDialog'
import { SupportingDialog } from './supporting/SupportingDialog'
import { CaptureResult, usePdfUrl } from './CaptureResult'
import { Processing, Steps } from './Processing'
import { start, useWorkflow, type Result } from './workflow'
import { canChoose, chooseDirectory, destination, permitted, type Destination } from './destination'
import { decode, supplierName } from './documents'
import { findSavedInvoice, resumeFolder } from './resume'
import { matchingFolders } from './storage'

const permissionError = 'Autorize a leitura e a gravação na pasta ou selecione outro destino.'

export default function CapturePage({ username }: { username: string }) {
  const input = useRef<HTMLInputElement>(null)
  const task = useRef<AbortController | null>(null)
  const [loading, setLoading] = useState(canChoose)
  const [busy, setBusy] = useState('')
  const [key, setKey] = useState('')
  const [review, setReview] = useState(false)
  const [supplier, setSupplier] = useState('')
  const [folder, setFolder] = useState<Destination>()
  const [choices, setChoices] = useState<string[]>([])
  const [choice, setChoice] = useState<string>()
  const flow = useWorkflow(username)
  const { result, setResult, editor, operation } = flow
  const processedUrl = usePdfUrl(result?.processed?.pdf)
  const Editor = editor?.module.default
  const [error, setError] = useState('')
  const [camera, setCamera] = useState(false)
  const [scanning, setScanning] = useState(false)
  const [warning, setWarning] = useState('')
  const pending = result?.steps.capture.status === 'waiting'
  const disabled = Boolean(busy || pending || editor || operation || flow.dialog)

  useEffect(() => {
    let current = true
    if (canChoose) destination(username)
      .then(value => { if (current) setFolder(value) })
      .catch(() => { if (current) setWarning('Selecione a pasta para esta sessão. O navegador não recuperou a referência local.') })
      .finally(() => { if (current) setLoading(false) })
    return () => { current = false; task.current?.abort() }
  }, [username])

  useEffect(() => {
    if (!loading && !disabled) input.current?.focus()
  }, [loading, disabled])

  useEffect(() => {
    let current = true
    void hasCamera().then(value => { if (current) setCamera(value) })
    return () => { current = false }
  }, [])

  async function select() {
    const directory = await chooseDirectory()
    if (!await permitted(directory)) throw new Error(permissionError)
    setFolder(directory)
    setWarning('')
    try { await destination(username, directory) }
    catch { setWarning('Pasta disponível nesta sessão. O navegador não conseguiu memorizar a escolha.') }
    return directory
  }

  async function run(action: (signal: AbortSignal) => Promise<void>) {
    if (task.current) return
    const controller = new AbortController()
    task.current = controller
    setError('')
    setBusy(canChoose ? 'Verificando pasta…' : 'Verificando a nota…')
    const timer = setTimeout(() => controller.abort(new Error('Tempo esgotado. Tente novamente.')), 60000)
    try {
      await Promise.race([action(controller.signal), new Promise<never>((_, reject) =>
        controller.signal.addEventListener('abort', () => reject(controller.signal.reason), { once: true }))])
    }
    catch (e) {
      if (e instanceof DOMException && e.name === 'AbortError') {
        if (!controller.signal.aborted) setWarning('Seleção cancelada. Escolha uma pasta para salvar a nota.')
        return
      }
      setError(e instanceof ApiError ? e.message : e instanceof TypeError ? 'A consulta da nota não chegou ao servidor. Confere a conexão e consulta de novo.' :
        e instanceof DOMException ? permissionError : e instanceof Error ? e.message : 'A consulta da nota não foi concluída. Confere a chave e consulta de novo.')
    } finally {
      clearTimeout(timer)
      task.current = null
      setBusy('')
    }
  }

  function prepare(item: Result, root?: Destination, selected?: string) {
    flow.captured({ ...item, root, selected, downloads: !root, documentTitle: item.name })
    setKey('')
  }

  async function listFolders(root: Destination, number: number, signal: AbortSignal) {
    setBusy('Procurando pastas da nota…')
    const matches = await matchingFolders(root, number, signal)
    signal.throwIfAborted()
    setChoices(matches)
    setChoice(undefined)
    return matches
  }

  async function restore(item: Result, signal: AbortSignal) {
    const data = new FormData()
    data.set('Xml', new Blob([item.files.xml]), 'nota.xml')
    await register(data)
    signal.throwIfAborted()
    await saveReference(item.key, item.name + '.pdf')
    signal.throwIfAborted()
    setKey('')
    flow.captured(item)
  }

  function resume() {
    void run(async signal => {
      const directory = await chooseDirectory()
      if (!await permitted(directory)) throw new Error(permissionError)
      setBusy('Lendo os arquivos da pasta…')
      const item = await resumeFolder(directory)
      setBusy('Verificando o envio para assinatura…')
      const receipt = await registered(item.key, signal)
      signal.throwIfAborted()
      setKey('')
      await restore({ ...item, receipt }, signal)
    })
  }

  function search(event?: FormEvent, value = key) {
    event?.preventDefault()
    if (disabled) return
    if (result?.key === value && result.receipt?.status === 'sent') {
      setKey('')
      setError('')
      flow.openCard()
      return
    }
    if (value.length !== 44) {
      setError('Informe exatamente 44 dígitos.')
      return
    }
    setResult(undefined)
    setChoices([])
    setChoice(undefined)
    void run(async signal => {
      let target = folder
      if (canChoose) {
        target ??= await select()
        if (!await permitted(target)) throw new Error(permissionError)
      }
      signal.throwIfAborted()
      setBusy('Verificando o envio para assinatura…')
      const receipt = await registered(value, signal)
      if (receipt && target) {
        setBusy('Procurando a nota na pasta selecionada…')
        const saved = await findSavedInvoice(target, username, value, signal).catch(() => undefined)
        signal.throwIfAborted()
        if (saved) {
          setKey('')
          await restore({ ...saved, receipt }, signal)
          return
        }
      }
      setBusy('Consultando…')
      const response = await capture(value, signal)
      signal.throwIfAborted()
      const { pdf, xml, ...invoice } = response
      if (invoice.tracked === false) setWarning('Nota capturada. Importe o XML no Acompanhamento de Notas Fiscais para conferir o registro.')
      const label = supplierName(invoice.fornecedor)
      const item = { ...start(value, invoice, decode({ pdf, xml }), label + ' ' + invoice.numero), receipt }
      setSupplier(label)
      if (receipt) {
        // Sem pasta recuperada, mantenha o fluxo de assinatura já registrado.
        prepare(item, target)
        return
      }
      const folders = target ? await listFolders(target, invoice.numero, signal) : []
      if (review || !label || invoice.irregular || folders.length) setResult(item)
      else prepare(item, target)
    })
  }

  if (loading) return <CaptureSkeleton />
  const edited = result && pending
    ? { ...result, selected: choice, name: supplierName(supplier) + ' ' + result.invoice.numero }
    : result
  return <div className="mx-auto grid w-full max-w-4xl min-w-0 grid-cols-1 gap-4">
    {!busy && flow.dialog === 'card' && result?.receipt?.status === 'sent' &&
      <TrelloCardDialog result={result} update={flow.card} close={flow.finishSigning} viewReceipt={flow.openSigning} />}
    {!busy && flow.dialog === 'sign' && result && (result.processed || result.receipt?.status === 'sent') && <SigningDialog result={result} processedUrl={processedUrl} update={flow.signing} close={flow.finishSigning} />}
    {!busy && flow.dialog === 'quotes' && result?.receipt?.status === 'sent' && <SupportingDialog result={result} username={username}
      update={flow.quotes} close={result.card ? flow.finishSigning : flow.openCard} />}
    {editor && Editor && result
      ? <Editor username={username} result={result} pdf={editor.pdf} pages={editor.pages} operation={operation}
          problem={flow.problem} cancel={flow.cancel} confirm={flow.confirm} />
      : (busy || operation) && <Processing title={operation || busy} />}
    {scanning && <CameraScanner close={() => { setScanning(false); setTimeout(() => input.current?.focus()) }} found={value => {
      setScanning(false)
      setKey(value)
      setError('')
      search(undefined, value)
    }} />}
    <form onSubmit={search} aria-busy={!!busy}>
      <Card>
        <CardContent className="grid gap-5 sm:pt-1">
          <div className="grid gap-2">
            <div className="flex justify-between gap-2">
              <Label htmlFor="nf-key">Chave de acesso da NF-e</Label>
              <span id="nf-count" className={key.length > 44 ? 'text-destructive' : 'text-muted-foreground'}>{key.length}/44</span>
            </div>
            <div className="flex min-w-0 gap-2">
              <div className="relative min-w-0 flex-1">
                <ScanBarcode className="absolute top-3 left-3 text-muted-foreground" size={20} aria-hidden />
                <Input id="nf-key" ref={input} autoComplete="off" inputMode="numeric" value={key} disabled={disabled}
                  aria-describedby="nf-count nf-help" aria-invalid={key.length > 44} placeholder="Digite ou cole a chave"
                  className="h-11 pl-10 tabular-nums md:text-base"
                  onChange={e => { setKey(e.target.value.replace(/\D/g, '')); setError('') }} />
              </div>
              {camera && <Button type="button" variant="outline" className="h-11 shrink-0" disabled={disabled}
                aria-label="Ler o código de barras com a câmera" onClick={() => setScanning(true)}>
                <Camera /><span className="max-sm:sr-only">Câmera</span>
              </Button>}
            </div>
            <p className="m-0 text-muted-foreground" id="nf-help">{camera
              ? 'Use a câmera ou o leitor de código de barras, ou digite a chave e pressione Enter para consultar no Portal Danfe.'
              : 'Use o leitor de código de barras ou pressione Enter para consultar no Portal Danfe.'}</p>
          </div>
          <div className="grid items-end gap-4">
            <div className="grid min-w-0 grid-cols-1 gap-2">
              {canChoose && <Label htmlFor="nf-folder">Pasta padrão das notas fiscais</Label>}
              {canChoose ? <Button variant="outline" type="button" id="nf-folder"
                disabled={!!busy || !!operation || !!(result?.root && !pending && !result.saved && !result.receipt)}
                onClick={() => void run(async signal => {
                  const root = await select()
                  if (pending && result) {
                    setChoices([])
                    setChoice(undefined)
                    await listFolders(root, result.invoice.numero, signal)
                  }
                })} className="h-11 min-w-0 justify-start">
                <FolderOpen /><span className="truncate">{folder ? folder.name || 'Pasta selecionada' : 'Selecionar pasta'}</span>
                {folder && <span className="ml-auto text-(--action-ink)">Alterar</span>}
              </Button> : <p className="m-0 text-sm text-muted-foreground">
                Ao confirmar os atestos, serão baixados o PDF com atestos e o XML. Para salvar na pasta padrão, use o Chrome ou Edge em HTTPS.
              </p>}
              {canChoose && <small className="text-muted-foreground">Escolha a pasta do ano. O Fiora procura subpastas pelo número da nota e salva o PDF e o XML após a confirmação dos atestos.</small>}
            </div>
          </div>
        </CardContent>
        <CardFooter className="flex-col border-border items-stretch justify-between gap-4 sm:flex-row sm:items-center">
          <Label className="leading-5" htmlFor="nf-review">
            <Switch id="nf-review" checked={review} onCheckedChange={setReview} disabled={disabled} />
            Revisar nome antes de salvar
          </Label>
          {canChoose && <Button type="button" variant="outline" className="min-h-11 sm:ml-auto"
            title="Selecione a subpasta que contém o PDF e o XML da nota" disabled={disabled} onClick={resume}>
            <FolderOpen />Retomar da pasta
          </Button>}
          <Button type="submit" disabled={disabled} className="min-h-11 px-5">
            {busy ? <><Spinner />{busy}</> : <><Search />Buscar NF</>}
          </Button>
        </CardFooter>
      </Card>
    </form>
    {!result && <Steps capture={busy ? 'running' : error ? 'error' : 'pending'} />}
    {warning && <p role="status" className="text-sm text-muted-foreground wrap-anywhere">{warning}</p>}
    {error && <Alert variant="destructive"><CircleAlert /><AlertTitle className="wrap-anywhere">{error}</AlertTitle></Alert>}
    {busy === 'Consultando…' && <CaptureSkeleton result />}
    {edited && <CaptureResult result={edited} processedUrl={processedUrl}>
      {!pending && edited.receipt?.status === 'sent' && <div className="flex flex-wrap items-center justify-between gap-2">
        <span className="min-w-0 text-sm wrap-anywhere">{edited.card ? 'Cartão criado no Trello' : edited.steps.card.error || 'Cartão do Trello pendente'}</span>
        {edited.card ? <Button asChild variant="outline"><a href={edited.card.url} target="_blank" rel="noopener noreferrer">Abrir no Trello</a></Button>
          : <Button onClick={flow.openCard}>Retomar cartão</Button>}
      </div>}
      {!pending && edited.receipt?.status === 'sent' && <div className="flex flex-wrap items-center justify-between gap-2">
        <span className="min-w-0 text-sm wrap-anywhere">{edited.steps.quotes.status === 'done' ? 'Cotação e entrada processadas'
          : edited.steps.quotes.status === 'skipped' ? 'Cotação e entrada puladas' : 'Cotação e comprovante de entrada pendentes'}</span>
        <Button variant="outline" onClick={flow.openQuotes}>Cotação e entrada</Button>
      </div>}
      {!pending && (edited.processed || edited.receipt) && <div className="flex flex-wrap items-center justify-between gap-2">
        <span className="min-w-0 text-sm wrap-anywhere">{edited.receipt?.status === 'sent'
          ? 'Solicitações registradas · ' + edited.receipt.documentId : edited.steps.sign.error}</span>
        <Button onClick={() => {
          const receipt = edited.receipt
          if (!edited.processed && receipt && receipt.status !== 'sent') {
            void run(async signal => {
              setBusy('Conferindo o envio no Autentique…')
              const current = await check(edited.key, receipt.sandbox, signal)
              signal.throwIfAborted()
              flow.captured({ ...edited, receipt: current })
            })
          } else flow.openSigning()
        }}>{edited.receipt?.status === 'sent' ? 'Ver envio' :
          edited.uncertain ? 'Conferir envio' : 'Enviar para assinatura'}</Button>
      </div>}
      {!pending && !edited.processed && !edited.receipt && !operation && !editor && <div className="flex flex-wrap items-center gap-2">
        {flow.problem && <span className="min-w-0 text-destructive wrap-anywhere" role="alert">{flow.problem}</span>}
        {edited.root && <Button variant="outline" onClick={() => {
          setResult({ ...edited, steps: { ...edited.steps, capture: { status: 'waiting' } } })
        }}>Revisar destino</Button>}
        <Button onClick={() => flow.edit(edited)}>{flow.problem ? 'Tentar abrir novamente' : 'Retomar atestos'}</Button>
        {flow.problem && <Button variant="outline" onClick={() => flow.cancel()}>Cancelar</Button>}
      </div>}
      {pending && <form className="grid gap-3 border-t border-border pt-4" onSubmit={event => {
        event.preventDefault()
        if (supplierName(supplier)) prepare(edited, folder, choice || undefined)
      }}>
        {choices.length > 0 && <fieldset className="m-0 grid min-w-0 gap-2 border-0 p-0">
          <legend className="mb-2 text-sm font-semibold">Onde salvar a NF {edited.invoice.numero}?</legend>
          {(choices.includes(edited.name) ? choices : [...choices, '']).map(option =>
            <label key={option} className="flex min-h-11 cursor-pointer items-center gap-3 rounded-lg border border-border px-3 has-checked:border-primary">
              <input type="radio" name="destination" autoFocus={option === choices[0]} required checked={choice === option}
                onChange={() => setChoice(option)} className="accent-primary" />
              <span className="wrap-anywhere">{option || 'Criar pasta ' + edited.name}</span>
            </label>)}
          <small>Confira o fornecedor. A sincronização com o Trello inclui os documentos da pasta escolhida.</small>
        </fieldset>}
        <Label htmlFor="nf-supplier">Fornecedor no nome dos arquivos</Label>
        <Input id="nf-supplier" autoFocus={!choices.length} disabled={!!busy} value={supplier} className="h-11 uppercase"
          onChange={event => setSupplier(event.target.value)} />
        <div className="flex flex-wrap justify-end gap-2">
          <Button type="button" variant="outline" className="min-h-11" disabled={!!busy}
            onClick={() => { setResult(undefined); setError(''); setKey('') }}>Cancelar</Button>
          <Button className="min-h-11" disabled={!!busy || !supplierName(supplier) || (choices.length > 0 && (choice === undefined || (!choice && choices.includes(edited.name))))}>
            {busy && <Spinner />}
            Preparar atestos
          </Button>
        </div>
      </form>}
    </CaptureResult>}
  </div>
}
