import { useEffect, useRef, useState, type KeyboardEvent } from 'react'
import { Check, CircleCheck, CircleDashed, CircleHelp, CircleSlash, Clock3, PackageOpen, TriangleAlert, type LucideIcon } from 'lucide-react'
import { saveDelivery, type DeliveryRow, type DeliveryStatus } from '@/api/deliveries'
import { Quantity } from '@/components/shared/Quantity'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { day, plural } from '@/features/home-dashboard/parts'
import { ItemName } from '@/features/stock/presentation'
import { StockSelect } from '@/features/stock/StockSelect'
import { deliveryStatus } from '@/lib/deliveryFilters'
import { quantity } from '@/lib/format'
import { DeliveryDetails } from './DeliveryDetails'

const looks: Record<DeliveryStatus, { tone: 'warning' | 'regular' | 'neutral'; icon: LucideIcon }> = {
  Pendente: { tone: 'neutral', icon: CircleDashed },
  EntregaParcial: { tone: 'warning', icon: PackageOpen },
  AConfirmar: { tone: 'warning', icon: CircleHelp },
  Recebido: { tone: 'regular', icon: CircleCheck },
  Cancelado: { tone: 'neutral', icon: CircleSlash },
}

export function DeliveryBadge({ status }: { status: DeliveryStatus }) {
  const { tone, icon: Icon } = looks[status]
  return <span className="pd-status" data-tone={tone} data-size="sm"><Icon size={13} aria-hidden="true" /><strong>{deliveryStatus[status]}</strong></span>
}

type Values = { expected: string; status: DeliveryStatus | ''; supplier: string; note: string }
const shownValues = (r: DeliveryRow): Values => ({ expected: r.expected ?? '', status: r.marked ?? '', supplier: r.supplier ?? '', note: r.note ?? '' })
/** Só o que o comprador digitou volta para a API; o que veio da cotação continua vindo dela. */
const typedValues = (r: DeliveryRow): Values => ({
  expected: r.expectedFrom === 'Comprador' ? r.expected ?? '' : '', status: r.marked ?? '',
  supplier: r.supplierFrom === 'Comprador' ? r.supplier ?? '' : '', note: r.note ?? '',
})
const without = (draft: Partial<Values>, field: keyof Values): Partial<Values> => ({ ...draft, [field]: undefined })
const marks: { value: DeliveryStatus; label: string }[] = [
  { value: 'Pendente', label: 'Pendente' }, { value: 'EntregaParcial', label: 'Entrega parcial' }, { value: 'Recebido', label: 'Recebido' },
  { value: 'Cancelado', label: 'Cancelado, não será fornecido' },
]

/** Uma linha da planilha: cada campo salva sozinho ao sair dele, um de cada vez, na ordem em que foram mudados. */
export function DeliveryLine({ row: r, editable, suppliers, saved, conflict }: {
  row: DeliveryRow; editable: boolean; suppliers: string; saved: (row: DeliveryRow) => void; conflict: () => Promise<void>
}) {
  const [draft, setDraft] = useState<Partial<Values>>({})
  const [state, setState] = useState<{ busy?: boolean; done?: boolean; error?: string }>({})
  const latest = useRef(r)
  const queue = useRef(Promise.resolve())
  useEffect(() => { if (r.version >= latest.current.version) latest.current = r }, [r])
  const pending = Object.fromEntries(Object.entries(draft).filter(([, value]) => value !== undefined)) as Partial<Values>
  const shown = { ...shownValues(r), ...pending }
  const label = (field: string) => `${field} de ${r.description}, SC ${r.number}`

  function save(change: Partial<Values>) {
    queue.current = queue.current.then(async () => {
      setState({ busy: true })
      const row = latest.current
      const next = { ...typedValues(row), ...change }
      try {
        const result = await saveDelivery({ solicitationId: row.solicitationId, code: row.code, unit: row.unit, version: row.version,
          expected: next.expected || null, status: next.status || null, supplier: next.supplier.trim() || null, note: next.note.trim() || null })
        latest.current = result
        // Some do rascunho só o que foi salvo: o campo seguinte pode já estar sendo digitado.
        setDraft(d => Object.fromEntries(Object.entries(d).filter(([key, value]) => change[key as keyof Values] !== value)))
        setState({ done: true })
        saved(result)
      } catch (e) {
        setState({ error: e instanceof Error ? e.message : 'A alteração não foi salva. Tente de novo.' })
        await conflict()
      }
    })
  }
  function commit(field: 'expected' | 'supplier' | 'note') {
    const value = draft[field]
    if (value === undefined) return
    if (value.trim() === shownValues(latest.current)[field]) setDraft(d => without(d, field))
    else save({ [field]: value })
  }
  const field = (name: 'expected' | 'supplier' | 'note') => ({
    value: shown[name],
    onChange: (e: { target: { value: string } }) => { setDraft(d => ({ ...d, [name]: e.target.value })); if (state.done) setState({}) },
    onBlur: () => commit(name),
    onKeyDown: (e: KeyboardEvent<HTMLInputElement>) => {
      if (e.key === 'Enter') commit(name)
      if (e.key === 'Escape') setDraft(d => without(d, name))
    },
  })
  const { tone, icon: Icon } = looks[r.status]
  const write = editable && !r.closed
  return <><tr data-error={state.error ? true : undefined}>
    <th scope="row"><ItemName name={r.description} code={r.code} unit={r.unit} /></th>
    <td data-label="SC"><span className="hd-cell"><strong>{r.number}</strong><small>{r.destination}</small><small>{day(r.issuedOn)}</small></span></td>
    <td data-label="Recebido"><span className="hd-cell"><span>{quantity(r.received)} de <Quantity value={r.requested} unit={r.unit} /></span>
      {r.missing > 0 && r.received > 0 && <small>faltam {quantity(r.missing)}</small>}
      {r.missing > 0 && r.others.length > 0 && <small className="hd-late"><TriangleAlert size={13} aria-hidden="true" />Chegou de outro fornecedor</small>}</span></td>
    <td data-label="Data prevista"><span className="hd-cell">
      {write ? <Input type="date" className="dl-date" aria-label={label('Data prevista')} data-empty={(!shown.expected && r.missing > 0) || undefined} {...field('expected')} /> : day(r.expected, 'Sem prazo')}
      {r.daysLate > 0 ? <small className="hd-late"><Clock3 size={13} aria-hidden="true" />{plural(r.daysLate, 'dia')} de atraso</small>
        : r.expectedFrom === 'Cotação' ? <small>Prazo da cotação</small> : !r.expected && r.deadline && r.missing > 0 && <small>A SC pede até {day(r.deadline)}</small>}</span></td>
    <td data-label="Situação">{write ? <span className="dl-status" data-tone={tone}><Icon size={15} aria-hidden="true" />
      <StockSelect label={label('Situação')} value={r.marked ?? ''} onChange={value => save({ status: value as DeliveryStatus | '' })}
        options={[{ value: '', label: r.marked ? 'Voltar para as notas' : deliveryStatus[r.status] }, ...marks]} /></span>
      : <span className="hd-cell"><DeliveryBadge status={r.status} />{r.closed && <small>SC encerrada</small>}</span>}</td>
    <td data-label="Fornecedor e observação">{write ? <span className="dl-texts">
      <Input aria-label={label('Fornecedor')} placeholder="Fornecedor" maxLength={255} list={suppliers} autoComplete="off" title={shown.supplier || undefined} {...field('supplier')} />
      <Input aria-label={label('Observação')} placeholder="Observação" maxLength={300} autoComplete="off" title={shown.note || undefined} {...field('note')} /></span>
      : <span className="hd-cell"><span>{r.supplier ?? <span className="hd-muted">Não informado</span>}</span>{r.note && <small>{r.note}</small>}</span>}</td>
    <td className="dl-actions"><DeliveryDetails row={r} />
      <small role="status">{state.busy ? 'Salvando…' : state.done && <><Check size={12} aria-hidden="true" />Salvo</>}</small></td>
  </tr>
  {state.error && <tr className="dl-error"><td colSpan={7}><div role="alert"><TriangleAlert size={15} aria-hidden="true" /><span>{state.error}</span>
    {Object.keys(pending).length > 0 && <Button variant="outline" size="sm" onClick={() => save(pending)}>Salvar de novo</Button>}
    <Button variant="ghost" size="sm" onClick={() => { setDraft({}); setState({}) }}>Descartar</Button></div></td></tr>}
  </>
}
