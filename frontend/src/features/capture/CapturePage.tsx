import { useCallback, useEffect, useRef, useState, type FormEvent } from 'react'
import { useSearchParams } from 'react-router-dom'
import { Camera, CircleAlert, FileUp, FolderOpen, ScanBarcode, Search } from 'lucide-react'
import { registered } from '@/api/autentique'
import { register, saveReference } from '@/api/tracking'
import { capture, readInvoicePdf } from '@/api/capture'
import { ApiError } from '@/api/client'
import { SectionPanel } from '@/components/fiora/shared'
import { SegmentedChoice } from '@/components/shared/SegmentedChoice'
import { Alert, AlertTitle } from '@/components/ui/alert'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { Progress } from '@/features/opme/parts'
import '@/features/capture/supporting/supporting.css'
import './capture.css'
import { CaptureSkeleton } from './CaptureSkeleton'
import { CameraScanner } from './CameraScanner'
import { hasCamera } from './barcode'
import { canChoose, chooseDirectory, destination, permitted, type Destination } from './destination'
import { decode, supplierName } from './documents'
import { NoteView } from './NoteView'
import { attested, findSavedInvoice, resumeFolder } from './resume'
import { matchingFolders } from './storage'
import { readPdf } from './supporting/files'
import { useRun } from './supporting/shared'
import { fromPdf, start, type Result } from './workflow'

const permissionError = 'Autorize a leitura e a gravação na pasta ou selecione outra.'
const cancelled = (error: unknown) => error instanceof DOMException && error.name === 'AbortError'

export default function CapturePage({ username }: { username: string }) {
  const input = useRef<HTMLInputElement>(null)
  const picker = useRef<HTMLInputElement>(null)
  const [, setParams] = useSearchParams()
  const [loading, setLoading] = useState(canChoose)
  const [folder, setFolder] = useState<Destination>()
  const [note, setNote] = useState<Result>()
  const [source, setSource] = useState<'portal' | 'arquivo'>('portal')
  const [key, setKey] = useState('')
  const [file, setFile] = useState<File>()
  const [warning, setWarning] = useState('')
  const [camera, setCamera] = useState(false)
  const [scanning, setScanning] = useState(false)
  const { busy, setBusy, problem, setProblem, run } = useRun()
  const patch = useCallback((change: Partial<Result>) => setNote(old => old && { ...old, ...change }), [])

  useEffect(() => {
    let current = true
    if (canChoose) destination(username)
      .then(value => { if (current) setFolder(value) })
      .catch(() => { if (current) setWarning('Selecione a pasta para esta sessão. O navegador não recuperou a escolha anterior.') })
      .finally(() => { if (current) setLoading(false) })
    void hasCamera().then(value => { if (current) setCamera(value) })
    return () => { current = false }
  }, [username])

  useEffect(() => { if (!loading && !note && !busy) input.current?.focus() }, [loading, note, busy])

  async function select() {
    const directory = await chooseDirectory()
    if (!await permitted(directory)) throw new Error(permissionError)
    setFolder(directory)
    setWarning('')
    try { await destination(username, directory) }
    catch { setWarning('Pasta disponível nesta sessão. O navegador não conseguiu memorizar a escolha.') }
    return directory
  }
  /** Troca a pasta padrão. Desistir da escolha não é erro. Com uma nota aberta, procura nela as subpastas do número. */
  async function chooseRoot(item?: Result) {
    try {
      const root = await select()
      if (item) patch({ root, selected: undefined, downloads: false, choices: await matchingFolders(root, item.invoice.numero, AbortSignal.timeout(30000)) })
    } catch (error) {
      if (!cancelled(error)) return error instanceof Error && error.constructor === Error ? error.message : permissionError
    }
  }

  function show(item: Result) {
    // A etapa do endereço era da nota anterior.
    setParams(old => { const next = new URLSearchParams(old); next.delete('etapa'); return next }, { replace: true })
    setKey('')
    setFile(undefined)
    setNote(item)
  }

  async function restore(item: Result, signal: AbortSignal) {
    const data = new FormData()
    data.set('Xml', new Blob([item.files.xml!]), 'nota.xml')
    await register(data)
    signal.throwIfAborted()
    await saveReference(item.key, item.name + '.pdf')
    signal.throwIfAborted()
    show(item)
  }

  /** Abre a nota nas etapas, com o envio já registrado e as pastas que têm o número dela. */
  async function place(item: Result, root: Destination | undefined, receipt: Result['receipt'], signal: AbortSignal) {
    if (root) setBusy('Procurando pastas da nota…')
    const choices = root ? await matchingFolders(root, item.invoice.numero, signal) : []
    signal.throwIfAborted()
    show({ ...item, receipt, uncertain: !!receipt && receipt.status !== 'sent', root, choices, downloads: !root })
  }

  async function allowed() {
    if (folder && !await permitted(folder)) throw new Error(permissionError)
    return folder
  }

  const byKey = (value: string) => run('Verificando a nota…', async signal => {
    const root = await allowed()
    const receipt = await registered(value, signal)
    if (root) {
      setBusy('Procurando a nota na pasta selecionada…')
      const saved = await findSavedInvoice(root, username, value, signal).catch(() => undefined)
      signal.throwIfAborted()
      if (saved) return restore({ ...saved, receipt, uncertain: !!receipt && receipt.status !== 'sent', root }, signal)
    }
    setBusy('Buscando a nota no Portal Danfe…')
    let found
    try { found = await capture(value, signal) }
    catch (error) {
      signal.throwIfAborted()
      throw new Error((error instanceof ApiError ? error.message : 'A consulta não chegou ao Portal Danfe.') + ' Para seguir sem o portal, escolha Usar um arquivo PDF.')
    }
    const { pdf, xml, ...invoice } = found
    const item = start(value, invoice, decode({ pdf, xml }), supplierName(invoice.fornecedor) + ' ' + invoice.numero, 'portal')
    await place({ ...item, warning: invoice.tracked === false ? 'A nota não foi registrada no acompanhamento. Importe o XML dela em Configurações para completar o registro.' : undefined }, root, receipt, signal)
  }, 60, 'A consulta da nota não foi concluída. Confira a chave e tente de novo.')

  const byFile = (chosen: File) => run('Lendo o PDF…', async signal => {
    const root = await allowed()
    const bytes = await readPdf(chosen)
    const read = await readInvoicePdf(chosen, key || undefined, signal)
    if (!read.chave) {
      setTimeout(() => input.current?.focus())
      throw new Error('O PDF não tem a chave de acesso legível. Digite a chave impressa na nota e abra de novo.')
    }
    const item = fromPdf({ ...read, chave: read.chave }, bytes, chosen.name)
    const [receipt, processed] = await Promise.all([registered(item.key, signal), attested(bytes).catch(() => undefined)])
    await place({ ...item, processed, warning: read.tracked ? undefined : 'O PDF não trouxe todos os dados da nota. O XML completa o registro no acompanhamento.' }, root, receipt, signal)
  }, 60, 'O PDF não foi lido. Confira o arquivo e tente de novo.')

  const resume = () => run('Lendo os arquivos da pasta…', async signal => {
    let directory: Destination
    try { directory = await chooseDirectory() } catch (error) { if (cancelled(error)) return; throw error }
    if (!await permitted(directory)) throw new Error(permissionError)
    const item = await resumeFolder(directory)
    setBusy('Verificando o envio para assinatura…')
    const receipt = await registered(item.key, signal)
    await restore({ ...item, receipt, uncertain: !!receipt && receipt.status !== 'sent' }, signal)
  }, 300, 'A pasta não abriu. Confira a permissão e tente de novo.')

  function submit(event?: FormEvent, value = key) {
    event?.preventDefault()
    if (busy) return
    if (source === 'arquivo' ? key && value.length !== 44 : value.length !== 44) return setProblem('A chave de acesso tem 44 números.')
    if (source === 'portal') return void byKey(value)
    if (!file) return setProblem('Escolha o PDF da nota.')
    void byFile(file)
  }

  if (loading) return <CaptureSkeleton />
  if (note) return <NoteView key={note.key} result={note} patch={patch} username={username} leave={() => setNote(undefined)} chooseRoot={() => chooseRoot(note)} />
  const portal = source === 'portal'
  return <div className="hd-page">
    {scanning && <CameraScanner close={() => { setScanning(false); setTimeout(() => input.current?.focus()) }} found={value => {
      setScanning(false)
      setKey(value)
      if (portal) submit(undefined, value)
    }} />}
    <SectionPanel title="Abrir uma nota" description="A nota abre em quatro etapas, e você passa de uma para outra quando quiser.">
      <form className="opme-body" aria-busy={!!busy} onSubmit={submit}>
        <SegmentedChoice legend="PDF da nota" value={source} disabled={!!busy} onChange={value => { setSource(value); setProblem('') }}
          options={[{ value: 'portal', label: 'Gerar no Portal Danfe' }, { value: 'arquivo', label: 'Usar um arquivo PDF' }]} />
        {!portal && <div className="opme-done"><span><strong>{file?.name ?? 'Nenhum arquivo escolhido'}</strong><small>O Fiora lê os dados do PDF, sem consultar o Portal Danfe.</small></span>
          <Button type="button" variant="outline" disabled={!!busy} onClick={() => picker.current?.click()}><FileUp aria-hidden="true" />{file ? 'Trocar PDF' : 'Escolher PDF'}</Button>
          <input ref={picker} type="file" accept="application/pdf,.pdf" className="sr-only" tabIndex={-1} aria-hidden="true"
            onChange={e => { const chosen = e.target.files?.[0]; e.target.value = ''; if (chosen) { setFile(chosen); setProblem('') } }} /></div>}
        <div className="opme-field">
          <label htmlFor="nf-key">{portal ? 'Chave de acesso da NF-e' : 'Chave de acesso, se o PDF não tiver texto legível'}<span id="nf-count" className="nf-count" data-over={key.length > 44 || undefined}>{key.length}/44</span></label>
          <div className="nf-key">
            <ScanBarcode size={18} aria-hidden="true" />
            <Input id="nf-key" ref={input} autoComplete="off" spellCheck={false} inputMode="numeric" value={key} disabled={!!busy} aria-describedby="nf-count nf-help" aria-invalid={key.length > 44}
              placeholder="44 números…" onChange={e => { setKey(e.target.value.replace(/[^0-9]/g, '')); setProblem('') }} />
            {camera && <Button type="button" variant="outline" disabled={!!busy} aria-label="Ler o código de barras com a câmera" onClick={() => setScanning(true)}><Camera aria-hidden="true" /><span className="max-sm:sr-only">Câmera</span></Button>}
          </div>
          <small id="nf-help">{portal ? 'Use o leitor de código de barras' + (camera ? ', a câmera' : '') + ' ou cole a chave e pressione Enter.' : 'Deixe em branco para o Fiora ler a chave do PDF.'}</small>
        </div>
        <div className="opme-field">
          {canChoose ? <><label htmlFor="nf-folder">Pasta padrão das notas fiscais</label>
            <Button variant="outline" type="button" id="nf-folder" disabled={!!busy} className="nf-folder" onClick={() => void chooseRoot().then(text => setProblem(text ?? ''))}>
              <FolderOpen aria-hidden="true" /><span>{folder ? folder.name || 'Pasta selecionada' : 'Selecionar pasta'}</span>{folder && <em>Alterar</em>}</Button>
            <small>{folder ? 'O Fiora procura nela as subpastas com o número da nota.' : 'Escolha a pasta do ano. Sem ela, os arquivos são baixados pelo navegador.'}</small></>
            : <p className="sd-caption">Este navegador não grava em pastas: os arquivos são baixados. Para salvar na pasta padrão, use o Chrome ou o Edge.</p>}
        </div>
        <Progress busy={busy} note={warning} />
        {problem && !busy && <Alert variant="destructive"><CircleAlert aria-hidden="true" /><AlertTitle className="wrap-anywhere">{problem}</AlertTitle></Alert>}
        <div className="opme-actions">
          {canChoose && <Button type="button" variant="outline" title="Escolha a subpasta que tem o PDF e o XML da nota" disabled={!!busy} onClick={() => void resume()}><FolderOpen aria-hidden="true" />Retomar da pasta</Button>}
          <Button type="submit" disabled={!!busy}>{portal ? <Search aria-hidden="true" /> : <FileUp aria-hidden="true" />}{portal ? 'Buscar NF' : 'Abrir nota'}</Button>
        </div>
      </form>
    </SectionPanel>
  </div>
}
