import { useEffect, useRef, useState, type FormEvent } from 'react'
import { ListRestart } from 'lucide-react'
import { readPanel, type CriticalProduct, type HomePanel } from '@/api/dashboard'
import { dismissCritical, readAwaitingEntry, restoreCritical } from '@/api/stockAlerts'
import { useSession } from '@/auth/SessionProvider'
import { SectionPanel } from '@/components/fiora/shared'
import { SegmentedChoice } from '@/components/shared/SegmentedChoice'
import { Button } from '@/components/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogTitle, DialogTrigger } from '@/components/ui/dialog'
import { CriticalBlock } from '@/features/home-dashboard/CriticalBlock'
import { day, Empty, Ends, ScopedEmpty, TableFooter, usePaged } from '@/features/home-dashboard/parts'
import { useScopedPanel } from '@/features/home-dashboard/scope'
import { ItemName, Table } from './presentation'
import { count, stamp } from '@/lib/format'
import { useLatest } from '@/lib/useLatest'
import { useProductScope } from '@/lib/useProductScope'
import { useServiceRead } from '@/lib/useServiceRead'
import { can } from '@/modules'
import { StockLoading } from './StockLoading'
import './stock-alerts.css'

type Notice = { text: string; undo?: number }
const failure = (error: unknown) => error instanceof Error ? error.message : 'A lista não mudou. Confere a conexão e tenta de novo.'

function DismissDialog({ row, onDone }: { row: CriticalProduct; onDone: (notice: Notice) => void }) {
  const [open, setOpen] = useState(false)
  const [reason, setReason] = useState('')
  const [state, setState] = useState({ busy: false, error: '' })
  const done = useRef(false)
  async function submit(event: FormEvent) {
    event.preventDefault()
    setState({ busy: true, error: '' })
    try {
      await dismissCritical(row.itemId, reason.trim())
      done.current = true
      setOpen(false)
      onDone({ text: `${row.name} saiu da lista por 15 dias.`, undo: row.itemId })
    } catch (error) { setState({ busy: false, error: failure(error) }) }
  }
  return <Dialog open={open} onOpenChange={next => { setOpen(next); if (next) { setReason(''); setState({ busy: false, error: '' }) } }}>
    <DialogTrigger asChild><Button size="sm" variant="outline" aria-label={`Retirar ${row.name} da lista`}>Retirar da lista</Button></DialogTrigger>
    {/* Retirado: o botão que abriu o diálogo vai sumir com a linha, então o foco não volta para ele. */}
    <DialogContent onCloseAutoFocus={event => { if (done.current) event.preventDefault() }}>
      <DialogTitle>Retirar da lista de críticos?</DialogTitle>
      <DialogDescription>{row.name} sai da lista, do Excel e do PDF para todos os usuários e volta em 15 dias, se continuar crítico. Em Atenção ele continua aparecendo.</DialogDescription>
      <form className="stk-criticality" onSubmit={submit}>
        <label className="stk-reason">Motivo (opcional)
          <textarea rows={2} maxLength={200} value={reason} disabled={state.busy} onChange={e => setReason(e.target.value)} placeholder="Ex.: usamos o similar enquanto a compra não chega…" /></label>
        {state.error && <p role="alert" className="stk-error">{state.error}</p>}
        <footer><Button type="button" variant="outline" disabled={state.busy} onClick={() => setOpen(false)}>Manter na lista</Button>
          <Button type="submit" disabled={state.busy}>{state.busy ? 'Retirando…' : 'Retirar da lista'}</Button></footer>
      </form>
    </DialogContent>
  </Dialog>
}

function DismissedBlock({ panel, canEdit, restore, busy }: { panel: HomePanel; canEdit: boolean; restore: (row: CriticalProduct) => void; busy: number | null }) {
  const paged = usePaged(panel.dismissed)
  const { active } = useProductScope()
  return <SectionPanel className="hd-block" title="Retirados da lista">
    {panel.dismissed.length ? <>
      <Table title="Produtos retirados da lista de críticos" columns={['Produto', 'Quando acaba', 'Motivo', 'Retirado por', 'Volta em', ...(canEdit ? ['Ação'] : [])]}>
        {paged.rows.map(({ product, reason, by, at, returnsOn }) => <tr key={product.itemId}>
          <th scope="row"><ItemName name={product.name} code={product.code} unit={product.unit} /></th>
          <td data-label="Quando acaba"><Ends row={product} /></td>
          <td data-label="Motivo">{reason ?? <span className="hd-muted">Não informado</span>}</td>
          <td data-label="Retirado por"><span className="hd-cell">{by}<small>{stamp(at)}</small></span></td>
          <td data-label="Volta em">{day(returnsOn)}</td>
          {canEdit && <td data-label="Ação"><Button size="sm" variant="outline" disabled={busy !== null} aria-label={`Devolver ${product.name} à lista`}
            onClick={() => restore(product)}>{busy === product.itemId ? 'Devolvendo…' : 'Devolver à lista'}</Button></td>}
        </tr>)}
      </Table>
      <TableFooter total={panel.dismissed.length} noun={['produto', 'produtos']} paged={paged} />
    </> : active ? <ScopedEmpty /> : <Empty icon={ListRestart} title="Nenhum produto retirado">Os que você retirar da lista ficam aqui por 15 dias.</Empty>}
  </SectionPanel>
}

/** Críticos: a lista do Início, com a retirada por produto e o caminho para desfazer, e o que tem uso esporádico à parte. */
export function CriticalPanel() {
  const { data: current, error, retry } = useServiceRead(readPanel)
  const panel = useLatest(current)
  if (!panel) return error
    ? <section className="stk-panel"><p role="alert">A lista de críticos não carregou. {error}</p><Button onClick={retry}>Tentar de novo</Button></section>
    : <StockLoading section="criticos" />
  return <CriticalLists all={panel} error={error} retry={retry} />
}

function CriticalLists({ all, error, retry }: { all: HomePanel; error?: string; retry: () => void }) {
  const { user } = useSession()
  const canEdit = can(user, 'AnalysisEdit')
  const panel = useScopedPanel(all)
  const [view, setView] = useState<'lista' | 'demanda' | 'retirados'>('lista')
  const [notice, setNotice] = useState<Notice | null>(null)
  const [busy, setBusy] = useState<number | null>(null)
  const [problem, setProblem] = useState('')
  const status = useRef<HTMLParagraphElement>(null)
  // A linha some da tabela junto com o botão: o foco vai para o aviso, que diz o que mudou e deixa desfazer.
  useEffect(() => { if (notice) status.current?.focus() }, [notice])
  const changed = (next: Notice) => { setProblem(''); setNotice(next); retry() }
  async function restore({ itemId, name }: { itemId: number; name: string }) {
    setBusy(itemId)
    try {
      await restoreCritical(itemId)
      changed({ text: `${name} voltou para a lista.` })
    } catch (error) { setProblem(failure(error)) }
    finally { setBusy(null) }
  }
  const awaiting = can(user, 'InvoicesView') ? readAwaitingEntry : undefined
  const undone = notice?.undo != null ? all.dismissed.find(d => d.product.itemId === notice.undo)?.product : undefined
  return <div className="hd-page">
    <SegmentedChoice legend="Mostrar" hideLegend value={view} onChange={setView} options={[
      { value: 'lista', label: `Na lista (${count(panel.critical.length)})` },
      { value: 'demanda', label: `Sob demanda (${count(panel.onDemand.length)})` }, { value: 'retirados', label: `Retirados (${count(panel.dismissed.length)})` }]} />
    {notice && <p className="hd-notice sa-notice" role="status" tabIndex={-1} ref={status}><span>{notice.text}</span>
      {undone && <Button variant="outline" size="sm" disabled={busy !== null} onClick={() => void restore(undone)}>Desfazer</Button>}</p>}
    {(problem || error) && <p className="hd-notice" role="alert">{problem || 'A lista não atualizou. Os produtos abaixo são da última leitura.'}
      {!problem && <Button variant="outline" size="sm" onClick={retry}>Tentar de novo</Button>}</p>}
    {view === 'lista'
      ? <CriticalBlock key={view} panel={panel} awaiting={awaiting} action={canEdit ? row => <DismissDialog row={row} onDone={changed} /> : undefined} />
      : view === 'demanda' ? <CriticalBlock key={view} panel={panel} awaiting={awaiting} onDemand />
      : <DismissedBlock panel={panel} canEdit={canEdit} restore={row => void restore(row)} busy={busy} />}
  </div>
}
