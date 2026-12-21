import { useCallback, useState, type FormEvent } from 'react'
import { AlertTriangle, Clock3, PackageCheck, Truck } from 'lucide-react'
import { cancelPurchaseOrder, readPurchaseOrders, registerPurchaseOrder, type ApprovedWithoutOrder, type OrdersOverview,
  type PurchaseOrder, type PurchaseOrderStatus } from '@/api/purchaseOrders'
import { Quantity } from '@/components/shared/Quantity'
import { Button } from '@/components/ui/button'
import { Dialog, DialogClose, DialogContent, DialogDescription, DialogTitle, DialogTrigger } from '@/components/ui/dialog'
import { Input } from '@/components/ui/input'
import { Skeleton } from '@/components/ui/skeleton'
import { useNotifications } from '@/components/layout/Notifications'
import { date, ItemName, Metric, qty, Table } from '@/features/stock/presentation'
import { StockSelect } from '@/features/stock/StockSelect'
import { useServiceRead } from '@/lib/useServiceRead'
import { Solicitations } from './Solicitations'
import { decimal, percent } from '@/lib/format'

const statusNames: Record<PurchaseOrderStatus, string> = { Aberta: 'Aberta', Parcial: 'Entrega parcial', Atrasada: 'Atrasada', Entregue: 'Entregue', Cancelada: 'Cancelada' }
const days = (n: number) => `${n} ${n === 1 ? 'dia' : 'dias'}`

function situation(order: PurchaseOrder) {
  if (order.status === 'Entregue') return order.onTime ? `Em ${days(order.leadDays!)}, no prazo` : `Em ${days(order.leadDays!)}, ${days(order.daysLate)} após a promessa`
  if (order.status === 'Atrasada') return `${days(order.daysLate)} de atraso`
  if (order.status === 'Cancelada') return 'Fora do trânsito e do prazo'
  return 'Promessa em ' + date(order.promisedOn)
}

type Draft = { code: string; requestId: string | null; quantity: string; emergency: boolean; title: string; detail: string }

function Register({ draft, reasons, today, trigger, done }: { draft: Draft; reasons: string[]; today: string; trigger: string; done: () => Promise<void> }) {
  const blank = () => ({ number: '', code: draft.code, supplier: '', quantity: draft.quantity, issuedOn: today, promisedOn: '', reason: draft.emergency ? reasons[0] : '', note: '' })
  const [open, setOpen] = useState(false)
  const [form, setForm] = useState(blank)
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)
  const { notify } = useNotifications()
  const set = (field: keyof typeof form) => (e: { target: { value: string } }) => setForm({ ...form, [field]: e.target.value })
  async function submit(event: FormEvent) {
    event.preventDefault()
    setBusy(true)
    setError('')
    try {
      await registerPurchaseOrder({ number: form.number, code: form.code, requestId: draft.requestId, supplier: form.supplier, quantity: Number(form.quantity),
        issuedOn: form.issuedOn, promisedOn: form.promisedOn, emergency: draft.emergency, emergencyReason: draft.emergency ? form.reason : null, note: form.note.trim() || null })
      setOpen(false)
      notify(`OC ${form.number.trim()} registrada. As entradas do fornecedor passam a baixar o saldo dela.`)
      await done()
    } catch (e) { setError(e instanceof Error ? e.message : 'A OC não foi registrada. Tente de novo.') }
    finally { setBusy(false) }
  }
  return <Dialog open={open} onOpenChange={next => { setOpen(next); if (next) { setForm(blank()); setError('') } }}>
    <DialogTrigger asChild><Button variant={draft.emergency ? 'outline' : 'default'} size="sm">{trigger}</Button></DialogTrigger>
    <DialogContent className="kit-dialog"><DialogTitle>{draft.title}</DialogTitle>
      <DialogDescription>{draft.detail}</DialogDescription>
      <form className="kit-form" onSubmit={submit}><fieldset disabled={busy} className="poc-form">
        <label className="kit-field">Número da OC no Soul MV<Input required maxLength={50} value={form.number} onChange={set('number')} /></label>
        {draft.emergency && <label className="kit-field">Código do produto<Input required inputMode="numeric" value={form.code} onChange={set('code')}
          aria-describedby="poc-code-help" /><small id="poc-code-help" className="po-caption">Como aparece no Soul MV, com os zeros à esquerda.</small></label>}
        <label className="kit-field">Fornecedor<Input required maxLength={255} value={form.supplier} onChange={set('supplier')} /></label>
        <label className="kit-field">Quantidade<Input required type="number" min="0.001" step="0.001" value={form.quantity} onChange={set('quantity')} /></label>
        <div className="poc-pair">
          <label className="kit-field">Emitida em<Input required type="date" max={today} value={form.issuedOn} onChange={set('issuedOn')} /></label>
          <label className="kit-field">Entrega prometida<Input required type="date" min={form.issuedOn} value={form.promisedOn} onChange={set('promisedOn')} /></label>
        </div>
        {draft.emergency && <div className="kit-field"><span>Motivo da compra emergencial</span>
          <StockSelect label="Motivo da compra emergencial" value={form.reason} onChange={reason => setForm({ ...form, reason })}
            options={reasons.map(r => ({ value: r, label: r }))} /></div>}
        <label className="kit-field">{form.reason === 'Outro motivo' ? 'Observação' : 'Observação (opcional)'}
          <textarea className="po-notes" rows={2} maxLength={500} required={form.reason === 'Outro motivo'} value={form.note} onChange={set('note')} /></label>
        {error && <p role="alert" className="kit-error">{error}</p>}
        <footer className="kit-actions"><DialogClose asChild><Button type="button" variant="outline">Cancelar</Button></DialogClose>
          <Button type="submit">{busy ? 'Registrando…' : 'Registrar OC'}</Button></footer>
      </fieldset></form>
    </DialogContent></Dialog>
}

function Cancel({ order, done }: { order: PurchaseOrder; done: () => Promise<void> }) {
  const { notify } = useNotifications()
  async function cancel() {
    try { await cancelPurchaseOrder(order.id); notify(`OC ${order.number} cancelada.`); await done() }
    catch (e) { notify(e instanceof Error ? e.message : 'A OC não foi cancelada. Tente de novo.') }
  }
  return <Dialog><DialogTrigger asChild><Button variant="ghost" size="sm">Cancelar OC</Button></DialogTrigger>
    <DialogContent><DialogTitle>Cancelar a OC {order.number}?</DialogTitle>
      <DialogDescription>Ela sai do trânsito do próximo pedido e do prazo do fornecedor. O registro continua na lista como cancelado.</DialogDescription>
      <footer className="kit-actions"><DialogClose asChild><Button variant="outline">Manter OC</Button></DialogClose>
        <DialogClose asChild><Button onClick={() => void cancel()}>Cancelar OC</Button></DialogClose></footer>
    </DialogContent></Dialog>
}

function Pending({ rows, data, reload }: { rows: ApprovedWithoutOrder[]; data: OrdersOverview; reload: () => Promise<void> }) {
  return <section className="poc-block" aria-labelledby="poc-pending">
    <header className="po-panel-head"><div><h3 id="poc-pending">Aprovados sem OC</h3>
      <p className="po-caption">Itens aprovados nos últimos 60 dias que ainda não têm OC registrada. Sem a OC, a quantidade não entra como trânsito no próximo pedido.</p></div>
      {data.editable && <Register reasons={data.reasons} today={data.today} trigger="Registrar compra emergencial" done={reload}
        draft={{ code: '', requestId: null, quantity: '', emergency: true, title: 'Registrar compra emergencial',
          detail: 'OC emitida fora de um pedido aprovado no Fiora. O motivo entra no histórico de emergências.' }} />}</header>
    {rows.length === 0 ? <p className="stk-empty">Todos os itens aprovados já têm OC.</p> :
      <Table title="Itens aprovados sem OC" columns={['Produto', 'Pedido', 'Aprovado', '']}>
        {rows.map(r => <tr key={r.requestId + r.itemId}>
          <th scope="row"><ItemName name={r.name} code={r.code} /></th>
          <td data-label="Pedido">{r.request}<small className="stk-code">Referência {date(r.reference)}</small></td>
          <td data-label="Aprovado"><Quantity value={r.approved} unit={r.unit} /></td>
          <td>{data.editable && <Register reasons={data.reasons} today={data.today} trigger="Registrar OC" done={reload}
            draft={{ code: r.code, requestId: r.requestId, quantity: String(r.approved), emergency: false, title: 'Registrar OC de ' + r.name,
              detail: `Aprovado no pedido ${r.request}: ${qty(r.approved, r.unit)}. Informe a OC emitida no Soul MV.` }} />}</td>
        </tr>)}
      </Table>}
  </section>
}

function Orders({ orders, editable, reload }: { orders: PurchaseOrder[]; editable: boolean; reload: () => Promise<void> }) {
  const [status, setStatus] = useState('')
  const shown = orders.filter(o => status === '' || o.status === status)
  const present = [...new Set(orders.map(o => o.status))]
  return <section className="poc-block" aria-labelledby="poc-orders">
    <header className="po-panel-head"><div><h3 id="poc-orders">OCs registradas</h3>
      <p className="po-caption">As entradas de compra importadas baixam a OC mais antiga do mesmo produto e fornecedor. Entregas parciais ficam somadas até completar a quantidade.</p></div>
      {present.length > 1 && <StockSelect label="Filtrar por situação" value={status} onChange={setStatus}
        options={[{ value: '', label: 'Todas as situações' }, ...present.map(s => ({ value: s, label: statusNames[s] }))]} />}</header>
    {shown.length === 0 ? <p className="stk-empty">Nenhuma OC registrada nos últimos 12 meses.</p> :
      <Table title="OCs registradas" columns={['OC', 'Produto', 'Fornecedor', 'Recebido', 'Situação', '']}>
        {shown.map(o => <tr key={o.id} data-status={o.status}>
          <th scope="row">{o.number}<small className="stk-code">{o.emergency ? 'Emergencial · ' + o.emergencyReason : o.request ?? 'Sem pedido'}</small></th>
          <td data-label="Produto"><ItemName name={o.name} code={o.code} /></td>
          <td data-label="Fornecedor">{o.supplier}<small className="stk-code">Emitida em {date(o.issuedOn)}</small></td>
          <td data-label="Recebido"><Quantity value={o.received} unit={o.unit} /> de {qty(o.quantity)}
            {o.deliveries.length > 0 && <small className="stk-code">{o.deliveries.map(d => `${date(d.date)}${d.invoice ? ' · NF ' + d.invoice : ''}`).join('; ')}</small>}</td>
          <td data-label="Situação"><span className="poc-status" data-status={o.status}>{statusNames[o.status]}</span><small className="stk-code">{situation(o)}</small></td>
          <td>{editable && !o.cancelled && o.status !== 'Entregue' && <Cancel order={o} done={reload} />}</td>
        </tr>)}
      </Table>}
  </section>
}

function Suppliers({ rows }: { rows: OrdersOverview['suppliers'] }) {
  return <section className="poc-block" aria-labelledby="poc-suppliers">
    <h3 id="poc-suppliers">Prazo real por fornecedor</h3>
    <p className="po-caption">Dias entre a emissão da OC e a entrada que completou a quantidade. Com três OCs entregues ou mais, a variação do prazo entra na proteção pelo nível de serviço.</p>
    {rows.length === 0 ? <p className="stk-empty">Nenhuma OC registrada ainda. O prazo aparece quando a primeira for entregue.</p> :
      <Table title="Prazo real por fornecedor" columns={['Fornecedor', 'OCs entregues', 'Prazo médio', 'Variação', 'No prazo', 'Em aberto']}>
        {rows.map(s => <tr key={s.supplier}>
          <th scope="row">{s.supplier}</th>
          <td data-label="OCs entregues">{s.orders}</td>
          <td data-label="Prazo médio">{s.orders ? `${decimal(s.meanLead)} dias` : 'Sem entrega'}<small className="stk-code">{s.orders ? `Prometido: ${decimal(s.meanPromised)} dias` : ''}</small></td>
          <td data-label="Variação">{s.deviation == null ? 'Poucas OCs' : `± ${decimal(s.deviation)} dias`}</td>
          <td data-label="No prazo">{s.orders ? percent(s.onTime, { fraction: true }) : '—'}</td>
          <td data-label="Em aberto">{s.open}{s.late > 0 && <small className="stk-code">{s.late} {s.late === 1 ? 'atrasada' : 'atrasadas'}</small>}</td>
        </tr>)}
      </Table>}
  </section>
}

function Loading() {
  return <div className="poc" role="status" aria-busy="true"><span className="sr-only">Juntando as OCs…</span>
    <div className="stk-metrics">{[1, 2, 3].map(i => <Skeleton key={i} className="poc-sk-metric" />)}</div>
    {[1, 2].map(b => <div key={b} className="poc-block"><Skeleton className="poc-sk-title" />{[1, 2, 3].map(i => <Skeleton key={i} className="po-sk-row" />)}</div>)}
  </div>
}

export function PurchaseOrders() {
  const read = useCallback((signal: AbortSignal) => readPurchaseOrders(signal), [])
  const { data: first, loading, error, retry } = useServiceRead(read)
  const [fresh, setFresh] = useState<OrdersOverview>()
  const data = fresh ?? first
  async function reload() {
    try { setFresh(await readPurchaseOrders()) }
    catch { retry() }
  }
  if (loading && !fresh) return <Loading />
  if (error || !data) return <><p role="alert">Falha ao consultar as ordens de compra. {error}</p><Button onClick={retry}>Tentar novamente</Button></>
  const active = data.orders.filter(o => !o.cancelled)
  const open = active.filter(o => o.status !== 'Entregue')
  const late = active.filter(o => o.status === 'Atrasada').length
  const emergencies = active.filter(o => o.emergency).length
  return <div className="poc">
    <div className="stk-metrics">
      <Metric icon={Truck} label="OCs em trânsito" value={qty(open.length)} detail={late ? `${late} ${late === 1 ? 'atrasada' : 'atrasadas'}` : 'Nenhuma atrasada. Milagre.'} />
      <Metric icon={Clock3} label="Aprovados sem OC" value={qty(data.pending.length)} detail="Fora do trânsito do próximo pedido" />
      <Metric icon={emergencies ? AlertTriangle : PackageCheck} label="Compras emergenciais" value={qty(emergencies)} detail="Últimos 12 meses" />
    </div>
    <Solicitations />
    <Pending rows={data.pending} data={data} reload={reload} />
    <Orders orders={data.orders} editable={data.editable} reload={reload} />
    <Suppliers rows={data.suppliers} />
  </div>
}
