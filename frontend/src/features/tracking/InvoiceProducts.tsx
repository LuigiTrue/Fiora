import { useEffect, useState, type FormEvent } from 'react'
import { PackageCheck, Trash2 } from 'lucide-react'
import { Quantity, Unit } from '@/components/shared/Quantity'
import type { ProductHit } from '@/api/products'
import { addInvoiceProduct, invoiceProducts, productSolicitations, removeInvoiceProduct, type InvoiceProducts as List, type SolicitationOption } from '@/api/tracking'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { Skeleton } from '@/components/ui/skeleton'
import { ProductSearch } from '@/features/product/ProductSearch'
import { qty } from '@/lib/format'
import { unitLabel } from '@/lib/units'
import { date, problem, stamp } from './shared'

type Form = { quantity: string; receivedOn: string; order: string }

/**
 * Aba Registro de Produtos do card da NF: o que chegou nesta nota, quanto, quando e por qual SC.
 * O Acompanhamento de Entregas usa este registro como chegada da SC.
 */
export function InvoiceProducts({ id, edit }: { id: number; edit: boolean }) {
  const [list, setList] = useState<List>()
  const [error, setError] = useState('')
  const [message, setMessage] = useState('')
  const [busy, setBusy] = useState(false)
  const [picked, setPicked] = useState<ProductHit>()
  const [orders, setOrders] = useState<{ itemId: number; options?: SolicitationOption[]; error?: boolean }>()
  const [form, setForm] = useState<Form>({ quantity: '', receivedOn: '', order: '' })
  const [removing, setRemoving] = useState<number>()
  useEffect(() => {
    const controller = new AbortController()
    invoiceProducts(id, controller.signal).then(data => { setList(data); setForm(f => ({ ...f, receivedOn: f.receivedOn || data.today })) })
      .catch(e => { if (!controller.signal.aborted) setError(problem(e)) })
    return () => controller.abort()
  }, [id])
  useEffect(() => {
    if (!picked) return
    const controller = new AbortController()
    productSolicitations(picked.itemId, controller.signal).then(options => setOrders({ itemId: picked.itemId, options }))
      .catch(() => { if (!controller.signal.aborted) setOrders({ itemId: picked.itemId, error: true }) })
    return () => controller.abort()
  }, [picked])
  const options = orders?.itemId === picked?.itemId ? orders : undefined

  async function submit(event: FormEvent) {
    event.preventDefault()
    if (!picked || busy) return
    setBusy(true); setError(''); setMessage('')
    try {
      setList(await addInvoiceProduct(id, { itemId: picked.itemId, quantity: Number(form.quantity), receivedOn: form.receivedOn, solicitation: form.order.trim() || null }))
      setMessage(`Registro feito: ${picked.name}. A chegada já conta no Acompanhamento de Entregas.`)
      setPicked(undefined)
      setForm(f => ({ ...f, quantity: '', order: '' }))
    } catch (e) { setError(problem(e)) } finally { setBusy(false) }
  }
  async function remove(productId: number) {
    setBusy(true); setError(''); setMessage('')
    try { setList(await removeInvoiceProduct(id, productId)); setMessage('Registro removido. A chegada saiu do acompanhamento.') }
    catch (e) { setError(problem(e)); setList(await invoiceProducts(id).catch(() => list)) }
    finally { setBusy(false); setRemoving(undefined) }
  }

  if (!list) return error ? <p role="alert">{error}</p>
    : <div className="grid gap-3" role="status" aria-label="Abrindo os produtos desta nota…"><Skeleton className="h-40" /><Skeleton className="h-24" /></div>
  const items = new Set(list.rows.map(r => r.itemId)).size
  return <div className="grid gap-5 nfp">
    {edit && <form className="grid gap-3" onSubmit={e => void submit(e)} aria-busy={busy}>
      <div><h3>Registrar produto que chegou</h3>
        <p className="text-muted-foreground">Um registro por produto e SC. Se o mesmo produto veio por duas SCs, registre duas vezes.</p></div>
      {picked
        ? <div className="nfp-picked"><div className="grid min-w-0"><strong className="wrap-anywhere">{picked.name}</strong>
            <span className="text-muted-foreground">{picked.code} · <Unit unit={picked.unit} /></span></div>
          <Button type="button" variant="outline" size="sm" disabled={busy} onClick={() => setPicked(undefined)}>Trocar produto</Button></div>
        : <ProductSearch label="Produto da nota, por código ou nome" onPick={hit => { setPicked(hit); setForm(f => ({ ...f, order: '' })) }} />}
      <div className="nfp-fields">
        <label>Quantidade recebida{picked ? ` (${unitLabel(picked.unit)})` : ''}<Input type="number" min={0} step="any" inputMode="decimal" required value={form.quantity}
          onChange={e => setForm({ ...form, quantity: e.target.value })} /></label>
        <label>Recebido em<Input type="date" required max={list.today} value={form.receivedOn} onChange={e => setForm({ ...form, receivedOn: e.target.value })} /></label>
        <label>SC (opcional)<Input inputMode="numeric" maxLength={20} value={form.order} placeholder="Número no Soul MV" autoComplete="off"
          onChange={e => setForm({ ...form, order: e.target.value.replace(/\D/g, '') })} /></label>
      </div>
      {picked && <div className="nfp-orders">
        {!options ? <span className="text-muted-foreground" role="status">Procurando as SCs deste produto…</span>
          : options.error ? <span className="text-muted-foreground">As SCs não carregaram. Digite o número da SC, se houver.</span>
          : options.options!.length === 0 ? <span className="text-muted-foreground">Nenhuma SC em aberto com este produto. Digite o número, se houver.</span>
          : <><span className="text-muted-foreground" id={'nfp-orders-' + id}>SCs em aberto deste produto:</span>
            <ul aria-labelledby={'nfp-orders-' + id}>{options.options!.map(o => <li key={o.id}>
              <button type="button" aria-pressed={form.order.trim() === o.number} onClick={() => setForm({ ...form, order: o.number })}>
                <strong>{o.number}</strong> {o.supplier ?? 'Fornecedor não informado'} · faltam {qty(o.missing)} de <Quantity value={o.quantity} unit={picked.unit} /> · {o.expected ? 'prevista ' + date(o.expected) : 'sem prazo'}
              </button></li>)}</ul></>}
      </div>}
      <div className="flex flex-wrap items-center justify-end gap-2">
        {!picked && <span className="text-muted-foreground">Escolha o produto na busca para registrar.</span>}
        <Button disabled={!picked || busy}><PackageCheck />Registrar produto</Button></div>
    </form>}
    {error && <p role="alert">{error}</p>}
    <p role="status" className="nfp-message">{message}</p>
    <section className="grid gap-2" aria-labelledby={'nfp-list-' + id}>
      <h3 id={'nfp-list-' + id}>Produtos desta nota{list.rows.length > 0 && <span className="text-muted-foreground"> · {list.rows.length} {list.rows.length === 1 ? 'registro' : 'registros'}, {items} {items === 1 ? 'produto' : 'produtos'}</span>}</h3>
      {list.rows.length === 0
        ? <p className="text-muted-foreground">Nenhum produto registrado nesta nota.{edit && ' Registre o que chegou para a entrega contar na SC.'}</p>
        : <ul className="track-issues">{list.rows.map(r => <li key={r.id} className="nfp-row">
          <div className="grid min-w-0 gap-0.5"><strong className="wrap-anywhere">{r.name}</strong>
            <span className="text-xs text-muted-foreground">{r.code} · recebido em {date(r.receivedOn)} · por {r.createdBy}, {stamp(r.createdAt)}</span>
            <span className="text-xs">{!r.solicitation ? 'Sem SC informada' : !r.solicitationId ? `SC ${r.solicitation} · não encontrada para este produto`
              : [`SC ${r.solicitation}`, r.solicitationSupplier, qty(r.solicitationQuantity, r.unit) + ' na SC', r.expected ? 'prevista ' + date(r.expected) : 'sem prazo'].filter(Boolean).join(' · ')}</span></div>
          <strong className="nfp-qty"><Quantity value={r.quantity} unit={r.unit} /></strong>
          {edit && (removing === r.id
            ? <div className="flex flex-wrap gap-1"><Button size="sm" variant="outline" disabled={busy} onClick={() => setRemoving(undefined)}>Manter</Button>
              <Button size="sm" variant="destructive" disabled={busy} onClick={() => void remove(r.id)}>Remover registro</Button></div>
            : <Button size="icon-sm" variant="ghost" disabled={busy} aria-label={'Remover ' + r.name + ' desta nota'} onClick={() => setRemoving(r.id)}><Trash2 /></Button>)}
        </li>)}</ul>}
    </section>
  </div>
}
