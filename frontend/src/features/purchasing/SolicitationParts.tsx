import { CheckCircle2, Clock3, Hourglass } from 'lucide-react'
import { quotationsLabel, solicitationStatus, type SolicitationLine, type SolicitationSummary } from '@/api/solicitations'
import { day, plural } from '@/features/home-dashboard/parts'
import { ItemName, Table } from '@/features/stock/presentation'
import { quantity } from '@/lib/format'
import { unitLabel } from '@/lib/units'

/** Situação do prazo de um item: vale a data prevista e, sem ela, a data máxima da SC. */
function delayText(line: SolicitationLine, deadline: string | null | undefined, closed = false) {
  const due = line.expected ?? deadline
  const detail = due ? (line.expected ? 'Prevista para ' : 'Data máxima ') + day(due) : ''
  if (line.lateOpen) return { late: true, text: `${plural(line.daysLate, 'dia')} de atraso`, detail }
  if (line.daysLate > 0) return { late: true, text: `Chegou ${plural(line.daysLate, 'dia')} depois`, detail }
  if (closed && line.pending) return { late: false, text: 'Encerrada', detail: 'Saldo não virá' }
  if (!due) return { late: false, text: 'Sem prazo', detail: '' }
  return { late: false, text: line.pending ? 'Dentro do prazo' : 'No prazo', detail }
}

function Delay({ line, deadline, closed }: { line: SolicitationLine; deadline: string | null | undefined; closed?: boolean }) {
  const d = delayText(line, deadline, closed)
  const Icon = d.late ? Clock3 : line.pending ? Hourglass : CheckCircle2
  return <span className="hd-cell"><span className={d.late ? 'sol-delay' : undefined} data-open={line.lateOpen || undefined}>
    {d.late && <Icon size={13} aria-hidden="true" />}{d.text}</span>{d.detail && <small>{d.detail}</small>}</span>
}

/** Itens de solicitações encontrados por produto: busca em Pedidos de compras → SC e Ficha do produto. */
export function MatchTable({ title, rows, product = true }: {
  title: string; rows: { solicitation: SolicitationSummary; line: SolicitationLine }[]; product?: boolean
}) {
  // Na ficha do produto a linha é identificada pela solicitação.
  const Cell = product ? 'td' : 'th'
  return <Table title={title} numeric={product ? [2, 3, 4] : [1, 2, 3]}
    columns={[...(product ? ['Produto'] : []), 'SC', 'Solicitado', 'Recebido', 'Falta', 'Situação']}>
    {rows.map(({ solicitation: s, line: l }) => <tr key={s.id + '-' + l.id} data-pending={l.pending || undefined}>
      {product && <th scope="row"><ItemName name={l.description} code={l.code} unit={l.unit} /></th>}
      <Cell scope={product ? undefined : 'row'} data-label="SC"><span className="hd-cell"><span>{s.number}{s.quotations.length > 0 && <span className="hd-muted"> · {quotationsLabel(s.quotations)}</span>}</span>
        <small>{[s.issuedOn && 'Emitida em ' + day(s.issuedOn), l.supplier, !product && l.unit && 'em ' + unitLabel(l.unit)].filter(Boolean).join(' · ')}</small></span></Cell>
      <td data-label="Solicitado" className="numeric">{quantity(l.quantity)}</td>
      <td data-label="Recebido" className="numeric"><span className="hd-cell">{quantity(l.delivered)}
        {l.lastArrival && <small>última em {day(l.lastArrival)}</small>}</span></td>
      <td data-label="Falta" className="numeric">{l.missing > 0 ? quantity(l.missing) : '—'}</td>
      <td data-label="Situação"><span className="hd-cell"><span className="poc-status" data-status={s.status}>{solicitationStatus[s.status] ?? s.status}</span>
        <Delay line={l} deadline={s.deadline} closed={s.status === 'Encerrada'} /></span></td>
    </tr>)}
  </Table>
}
