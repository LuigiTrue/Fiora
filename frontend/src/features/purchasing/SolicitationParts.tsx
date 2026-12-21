import { CheckCircle2, Clock3, Hourglass } from 'lucide-react'
import { quotationsLabel, solicitationStatus, type SolicitationArrival, type SolicitationLine, type SolicitationSummary } from '@/api/solicitations'
import { day, plural } from '@/features/home-dashboard/parts'
import { ItemName, Table } from '@/features/stock/presentation'
import { money, quantity } from '@/lib/format'
import { unitLabel } from '@/lib/units'

/** Situação do prazo de um item contra a data máxima da solicitação. */
export function delayText(line: SolicitationLine, deadline: string | null | undefined, closed = false) {
  if (line.lateOpen) return { late: true, text: `${plural(line.daysLate, 'dia')} de atraso`, detail: 'Data máxima ' + day(deadline) }
  if (line.daysLate > 0) return { late: true, text: `Chegou ${plural(line.daysLate, 'dia')} depois`, detail: 'Data máxima ' + day(deadline) }
  if (!deadline) return { late: false, text: 'Sem data máxima', detail: '' }
  if (!line.pending) return { late: false, text: 'No prazo', detail: 'Data máxima ' + day(deadline) }
  if (closed) return { late: false, text: 'Encerrada', detail: 'Saldo não virá' }
  return { late: false, text: 'Dentro do prazo', detail: 'Até ' + day(deadline) }
}

export function Delay({ line, deadline, closed }: { line: SolicitationLine; deadline: string | null | undefined; closed?: boolean }) {
  const d = delayText(line, deadline, closed)
  const Icon = d.late ? Clock3 : line.pending ? Hourglass : CheckCircle2
  return <span className="hd-cell"><span className={d.late ? 'sol-delay' : undefined} data-open={line.lateOpen || undefined}>
    {d.late && <Icon size={13} aria-hidden="true" />}{d.text}</span>{d.detail && <small>{d.detail}</small>}</span>
}

/** Valor com aviso quando não há como calcular (item sem último preço ou chegada registrada sem valor). */
export const value = (n: number | null | undefined, empty: string) => n == null ? <span className="hd-muted">{empty}</span> : money(n)

/** Origem de cada chegada, em texto curto para a tabela e a exportação. */
export const arrivalLabel = (a: SolicitationArrival) => [day(a.date), a.invoice ? 'NF ' + a.invoice : 'sem nota', a.origin].join(' · ')

/** Itens de solicitações encontrados por produto: busca em Compras → OC e ficha do produto. */
export function MatchTable({ title, rows, product = true }: {
  title: string; rows: { solicitation: SolicitationSummary; line: SolicitationLine }[]; product?: boolean
}) {
  // Na ficha do produto a linha é identificada pela solicitação.
  const Cell = product ? 'td' : 'th'
  return <Table title={title} numeric={product ? [2, 3, 4] : [1, 2, 3]}
    columns={[...(product ? ['Produto'] : []), 'Solicitação', 'Solicitado', 'Recebido', 'Falta', 'Situação']}>
    {rows.map(({ solicitation: s, line: l }) => <tr key={s.id + '-' + l.id} data-pending={l.pending || undefined}>
      {product && <th scope="row"><ItemName name={l.description} code={l.code} unit={l.unit} /></th>}
      <Cell scope={product ? undefined : 'row'} data-label="Solicitação"><span className="hd-cell"><span>{s.number}{s.quotations.length > 0 && <span className="hd-muted"> · {quotationsLabel(s.quotations)}</span>}</span>
        <small>{[s.issuedOn && 'Emitida em ' + day(s.issuedOn), s.requester, !product && l.unit && 'em ' + unitLabel(l.unit)].filter(Boolean).join(' · ')}</small></span></Cell>
      <td data-label="Solicitado" className="numeric">{quantity(l.quantity)}</td>
      <td data-label="Recebido" className="numeric"><span className="hd-cell">{quantity(l.delivered)}
        {l.lastArrival && <small>última em {day(l.lastArrival)}</small>}</span></td>
      <td data-label="Falta" className="numeric">{l.missing > 0 ? quantity(l.missing) : '—'}</td>
      <td data-label="Situação"><span className="hd-cell"><span className="poc-status" data-status={s.status}>{solicitationStatus[s.status] ?? s.status}</span>
        <Delay line={l} deadline={s.deadline} closed={s.status === 'Encerrada'} /></span></td>
    </tr>)}
  </Table>
}
