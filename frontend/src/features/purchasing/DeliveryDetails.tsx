import { useCallback } from 'react'
import { History, PackageOpen } from 'lucide-react'
import { readDeliveryHistory, type DeliveryRow } from '@/api/deliveries'
import type { SolicitationArrival } from '@/api/solicitations'
import { Quantity } from '@/components/shared/Quantity'
import { Button } from '@/components/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogTitle, DialogTrigger } from '@/components/ui/dialog'
import { Skeleton } from '@/components/ui/skeleton'
import { day } from '@/features/home-dashboard/parts'
import { deliveryStatus } from '@/lib/deliveryFilters'
import { stamp } from '@/lib/format'
import { useServiceRead } from '@/lib/useServiceRead'

function Arrivals({ rows, unit }: { rows: SolicitationArrival[]; unit: string }) {
  return <ul className="dl-timeline">{rows.map((a, i) => <li key={a.date + (a.invoice ?? '') + i}>
    <time dateTime={a.date}>{day(a.date)}</time>
    <div><strong>{a.invoice ? 'NF ' + a.invoice : 'Sem nota'}</strong><small>{[a.supplier, a.origin].filter(Boolean).join(' · ')}</small></div>
    <span className="dl-qty"><Quantity value={a.quantity} unit={unit} /></span>
  </li>)}</ul>
}

function Changes({ row }: { row: DeliveryRow }) {
  const { solicitationId, code, unit } = row
  const read = useCallback((signal: AbortSignal) => readDeliveryHistory({ solicitationId, code, unit }, signal), [solicitationId, code, unit])
  const { data, error, retry } = useServiceRead(read)
  if (error) return <p role="alert">O histórico não carregou. {error} <Button variant="outline" size="sm" onClick={retry}>Tentar de novo</Button></p>
  if (!data) return <div role="status"><span className="sr-only">Buscando as alterações…</span><Skeleton className="dl-sk-line" /><Skeleton className="dl-sk-line" /></div>
  if (!data.length) return <p className="stk-caption">Ninguém alterou esta entrega ainda.</p>
  return <ul className="dl-timeline">{data.map(c => <li key={c.version}>
    <time dateTime={c.at}>{stamp(c.at)}</time>
    <div><strong>{c.by}</strong><small>{[c.expected ? 'Data prevista ' + day(c.expected) : 'Sem data digitada', c.status ? deliveryStatus[c.status] : 'Situação pelas notas',
      c.supplier, c.note && `“${c.note}”`].filter(Boolean).join(' · ')}</small></div>
  </li>)}</ul>
}

/** O que chegou, o que veio de outro fornecedor e quem alterou o item. */
export function DeliveryDetails({ row: r }: { row: DeliveryRow }) {
  const from = (origin: string | null) => origin === 'Cotação' ? 'da cotação' : origin === 'Comprador' ? 'digitado pelo comprador' : ''
  return <Dialog>
    <DialogTrigger asChild><Button variant="ghost" size="icon-sm" title="Notas e alterações" aria-label={`Notas e alterações de ${r.description}, SC ${r.number}`}><History /></Button></DialogTrigger>
    <DialogContent className="kit-dialog dl-dialog"><DialogTitle>{r.description}</DialogTitle>
      <DialogDescription>SC {r.number} · {r.destination} · emitida em {day(r.issuedOn)}</DialogDescription>
      <dl className="stk-facts">
        <div><dt>Recebido</dt><dd><Quantity value={r.received} unit={r.unit} /><small>de <Quantity value={r.requested} unit={r.unit} /></small></dd></div>
        <div><dt>Data prevista</dt><dd>{day(r.expected, 'Sem prazo')}{r.expectedFrom && <small>{from(r.expectedFrom)}</small>}</dd></div>
        <div><dt>Data máxima da SC</dt><dd>{day(r.deadline, 'Não informada')}</dd></div>
        <div><dt>Fornecedor</dt><dd>{r.supplier ?? 'Não informado'}{r.supplierFrom && <small>{from(r.supplierFrom)}</small>}</dd></div>
        <div><dt>Cotação</dt><dd>{r.quotations.join(', ') || 'Sem cotação'}</dd></div>
      </dl>
      {r.status === 'AConfirmar' && <p className="hd-notice" role="note">A quantidade chegou, mas a entrega só fica como recebida com a cotação da SC e o fornecedor da nota conferidos.</p>}
      <section><h3>Chegadas desta SC</h3>
        {r.arrivals.length ? <Arrivals rows={r.arrivals} unit={r.unit} /> : <p className="stk-caption"><PackageOpen size={15} aria-hidden="true" /> Nada chegou ainda.</p>}</section>
      {r.others.length > 0 && <section><h3>Entradas de outro fornecedor</h3>
        <p className="stk-caption">Mesmo produto, fornecedor diferente do desta SC. Não contam aqui.</p>
        <Arrivals rows={r.others} unit={r.unit} /></section>}
      <section><h3>Alterações</h3><Changes row={r} /></section>
    </DialogContent>
  </Dialog>
}
