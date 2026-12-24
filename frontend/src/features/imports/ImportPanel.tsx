import { useEffect, useRef, useState } from 'react'
import { ApiError } from '@/api/client'
import { confirmFile, discardFile, importMirror, previewFile, type Issue, type Kind, type Preview, type Registration } from '@/api/imports'
import { Button } from '@/components/ui/button'
import { History, type ImportTarget } from './History'
import { Dialog, DialogClose, DialogContent, DialogDescription, DialogHeader, DialogTitle } from '@/components/ui/dialog'
import { Alert, AlertTitle, AlertDescription } from '@/components/ui/alert'
import { TriangleAlert } from 'lucide-react'
import { period } from '@/features/stock/presentation'
import { plural, quantity, unitPrice } from '@/lib/format'
import { ImportIssues, ImportTrace, type Phase } from './ImportTrace'
import { fileProblem, instructions, tabs, type Receipt } from './model'


export function ImportPanel({ kind, allowed, today, records, receipts, loading, historyError, refresh, onReceipt }: {
  kind: Kind; allowed: boolean; today: string; records: Registration[]; receipts: Receipt[]; loading: boolean; historyError: string
  refresh: () => void; onReceipt: (receipt: Receipt) => void
}) {
  const [target, setTarget] = useState<ImportTarget | null>(null)
  const saving = useRef(false)
  const trigger = useRef<HTMLButtonElement | null>(null)
  return <Dialog open={!!target} onOpenChange={open => { if (!open && !saving.current) setTarget(null) }}>
    <History kind={kind} today={today} records={records} receipts={receipts} loading={loading} error={historyError}
      refresh={refresh} allowed={allowed} onSelect={next => { trigger.current = next.trigger; setTarget(next) }} />
    {target && <ImportDialog kind={kind} target={target} saving={saving} refresh={refresh} onReceipt={onReceipt}
      restoreFocus={() => {
        if (trigger.current?.isConnected) trigger.current.focus()
        else document.querySelector<HTMLElement>('[role="tab"][aria-selected="true"]')?.focus()
      }} />}
  </Dialog>
}

function ImportDialog({ kind, target, saving, refresh, onReceipt, restoreFocus }: {
  kind: Kind; target: ImportTarget; saving: React.RefObject<boolean>; refresh: () => void
  onReceipt: (receipt: Receipt) => void; restoreFocus: () => void
}) {
  const { month, previousFile } = target
  const [file, setFile] = useState<File | null>(null)
  const [phase, setPhase] = useState<Phase>('empty')
  const [preview, setPreview] = useState<Preview | null>(null)
  const [resultIssues, setResultIssues] = useState<Issue[]>([])
  const [message, setMessage] = useState('')
  const [showProducts, setShowProducts] = useState(false)
  const [productLimit, setProductLimit] = useState(25)
  const ticket = useRef<string | null>(null)
  const mounted = useRef(false)
  const lock = useRef(false)
  const csv = kind !== 'PDF'
  const busy = phase === 'validating' || phase === 'saving'
  function discard() {
    const previous = ticket.current
    ticket.current = null
    if (previous && kind !== 'PDF') void discardFile(kind, previous).catch(() => { /* O servidor também expira prévias abandonadas. */ })
  }
  useEffect(() => {
    mounted.current = true
    return () => { mounted.current = false; discard() }
  }, [kind])

  useEffect(() => {
    if (phase !== 'review' || !preview?.report?.expiresAt) return
    const timer = window.setTimeout(() => {
      discard()
      setPhase('selected')
      setPreview(null)
      setMessage('A prévia expirou. Valide o arquivo novamente.')
    }, Math.max(0, Date.parse(preview.report.expiresAt) - Date.now()))
    return () => window.clearTimeout(timer)
  }, [phase, preview])

  function select(next: File | null) {
    discard()
    setPreview(null)
    setResultIssues([])
    setShowProducts(false)
    setProductLimit(25)
    setFile(next)
    const problem = next ? fileProblem(kind, next) : ''
    setPhase(!next ? 'empty' : problem ? 'badFile' : 'selected')
    setMessage(problem)
  }

  async function run(exporting: boolean) {
    if (!file || lock.current || fileProblem(kind, file) || (exporting && phase !== 'review')) return
    const validating = !exporting
    saving.current = exporting
    lock.current = true
    setMessage('')
    setResultIssues([])
    setPhase(validating ? 'validating' : 'saving')
    try {
      if (kind === 'PDF' && validating) {
        const pdf = file.name.toLowerCase().endsWith('.pdf')
        const signature = await file.slice(0, pdf ? 5 : 7).text()
        if (!mounted.current) return
        // O CSV do espelho começa pelo título da coluna Produto; o PDF, pela assinatura %PDF-.
        const valid = pdf ? signature === '%PDF-' : signature.replace(/^\uFEFF/, '').startsWith('Produto')
        setPhase(valid ? 'review' : 'invalid')
        setMessage(valid ? 'Arquivo conferido. O servidor validará os produtos e lotes ao exportar.'
          : pdf ? 'Assinatura PDF inválida. Selecione o espelho original.' : 'O CSV não começa pelo cabeçalho do R_CONF_LOTE. Selecione o espelho original.')
      } else if (kind === 'PDF') {
        const result = await importMirror(file)
        if (typeof result.items !== 'number') throw new Error('Resposta sem quantidade confirmada.')
        const name = result.fileName || file.name
        onReceipt({ name, items: result.items, at: new Date().toISOString() })
        // Produtos em que o Soul MV informou estoque atual um pouco acima da soma dos lotes: gravada a soma dos lotes.
        const differences = (result.differences ?? []).map((d): Issue => ({
          itemCode: d.code, severity: 1, code: 'ESTOQUE_ATUAL_DIFERENTE',
          message: `${d.name}: estoque atual ${quantity(d.informed)}, soma dos lotes ${quantity(d.batches)}. Gravada a soma dos lotes.`,
        }))
        if (mounted.current) {
          setResultIssues(differences)
          setPhase('done')
          setMessage(name + ' importado. Produtos registrados: ' + result.items + '.' +
            (differences.length ? ' Confira os avisos de estoque atual diferente da soma dos lotes.' : ''))
        }
      } else if (validating) {
        discard()
        setPreview(null)
        const response = await previewFile(kind, file, month)
        if (!mounted.current) {
          if (response.ticket) void discardFile(kind, response.ticket).catch(() => {})
          return
        }
        if (!response.report) throw new Error('Prévia indisponível.')
        setPreview(response)
        ticket.current = response.ticket ?? null
        const valid = !!response.ticket && response.report.canConfirm
        setPhase(valid ? 'review' : 'invalid')
        setMessage(valid ? 'Prévia disponível. Confira os produtos e as ocorrências antes de gravar.' : 'O relatório não passou na validação. Confira as ocorrências.')
      } else {
        const current = ticket.current
        if (!current) throw new Error('Valide o arquivo novamente.')
        ticket.current = null
        const result = await confirmFile(kind, current)
        if (result.status !== 2) throw new ApiError(422, 'Gravação não concluída.', result.issues)
        if (mounted.current) {
          setResultIssues(result.issues ?? [])
          setPhase('done')
          setMessage('Importação confirmada pelo servidor.')
          refresh()
        }
      }
    } catch (error) {
      if (!mounted.current) return
      const uncertain = !validating && (!(error instanceof ApiError) || error.status >= 500)
      setPhase(validating ? 'invalid' : uncertain ? 'unknown' : 'failed')
      setResultIssues(error instanceof ApiError ? error.issues : [])
      setMessage(uncertain ? 'Não foi possível verificar a gravação. Confira os registros antes de reenviar.' :
        error instanceof ApiError ? error.message : kind === 'PDF' ? 'Não foi possível ler o espelho. Selecione o arquivo novamente.' : 'Aiiiim luiginho… a prévia não veio. Confere a conexão e tenta de novo.')
      if (csv && !validating) refresh()
    } finally { lock.current = false; saving.current = false }
  }
  const label = tabs.find(tab => tab.id === kind)!.label
  const competence = period(month + '-01')
  const warning = kind === 'PDF' ? 'Exportar este espelho substitui todos os saldos da posição de estoque vigente, em todos os locais.' :
    kind === 'Entradas' ? 'Exportar este arquivo substitui todos os movimentos de entrada de ' + competence + '.' :
    kind === 'Consumo' ? 'Exportar este arquivo substitui todos os dados de consumo diário dos produtos enviados para ' + competence + '.' :
    'Exportar este arquivo substitui todos os preços mensais de ' + competence + ' consolidados a partir do consumo por estoque e atualiza os consumos mensais vinculados.'
  return <DialogContent className="imp-dialog" showCloseButton={phase !== 'saving'}
    onCloseAutoFocus={event => { event.preventDefault(); restoreFocus() }}>
    <DialogHeader><DialogTitle>{label}{csv && ' · ' + competence}</DialogTitle>
      <DialogDescription>{instructions[kind]}</DialogDescription></DialogHeader>
    {(previousFile || !csv) && <Alert className="imp-warning"><TriangleAlert aria-hidden="true" />
      <AlertTitle>Substituição de dados</AlertTitle><AlertDescription>
        {previousFile && <p>Arquivo anterior: <strong>{previousFile}</strong></p>}{warning}</AlertDescription></Alert>}
    <div className="imp-fields"><label>Arquivo {csv ? 'CSV' : 'CSV ou PDF'}<input type="file" accept={csv ? '.csv' : '.csv,.pdf'}
      disabled={busy || phase === 'done' || phase === 'unknown'} onChange={event => select(event.currentTarget.files?.[0] ?? null)} />
      <small>Até 10 MiB por arquivo</small></label></div>
      {kind === 'Entradas' && preview?.report?.entryCount != null && <p>{preview.report.entryCount} {preview.report.entryCount === 1 ? 'movimento' : 'movimentos'} na prévia.</p>}
      {preview?.report && <details className="imp-review" open={showProducts} onToggle={event => setShowProducts(event.currentTarget.open)}><summary>Produtos na prévia ({preview.report.products?.length ?? 0})</summary>
        <ul>{showProducts && preview.report.products?.slice(0, productLimit).map((product, i) => <li key={i}><strong>{product.productCode} · {product.description}</strong>
          {kind !== 'Financeiro' ? ' · Quantidade: ' + quantity(product.totalQuantity, undefined, '—') : ' · Preço unitário: ' +
            unitPrice(product.unitPurchasePrice, 'Indeterminado')}</li>)}</ul>
        {showProducts && productLimit < (preview.report.products?.length ?? 0) && <Button variant="outline" onClick={() => setProductLimit(productLimit + 25)}>Mostrar mais produtos</Button>}
      </details>}
    {(preview?.report?.hiddenProducts ?? 0) > 0 && <p className="cat-note">O arquivo tem mais {plural(preview!.report!.hiddenProducts, 'produto', 'produtos')} fora do seu acesso. A gravação inclui todos.</p>}
    {phase === 'validating' && <ImportTrace kind={kind} />}
    <ImportIssues stage="Validação" issues={preview?.report?.issues ?? []} expanded={phase === 'invalid'} />
    <ImportIssues stage={phase === 'invalid' ? 'Validação' : 'Gravação'} issues={resultIssues} expanded={phase === 'invalid' || phase === 'failed'} />
    <p role="status" className="imp-message"><span key={phase} className="imp-reveal">{phase === 'saving' ? 'Aguardando a gravação pelo servidor.' : message}</span></p>
    <div className="imp-footer"><DialogClose asChild><Button variant="outline" disabled={phase === 'saving'}>
      {phase === 'done' || phase === 'unknown' ? 'Fechar' : 'Cancelar'}</Button></DialogClose>
      {phase !== 'done' && phase !== 'unknown' && <>
        {phase !== 'review' && phase !== 'saving' && <Button variant="secondary" disabled={!file || phase === 'badFile' || busy}
          onClick={() => void run(false)}>{phase === 'validating' ? 'Fazendo a mágica…' : 'Processar arquivo'}</Button>}
        <Button disabled={phase !== 'review'} onClick={() => void run(true)}>{phase === 'saving' ? 'Exportando…' : 'Exportar'}</Button>
      </>}</div>
  </DialogContent>
}
