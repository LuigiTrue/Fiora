import { useCallback } from 'react'
import { ArrowDownRight, ArrowUpRight, ClipboardList, Clock3, FileText, Minus, PackageCheck, ShoppingCart } from 'lucide-react'
import { AccessLink } from '@/components/shared/AccessLink'
import { useAccess } from '@/auth/SessionProvider'
import { Quantity, Unit } from '@/components/shared/Quantity'
import type { ProductSheet } from '@/api/products'
import { searchSolicitations } from '@/api/solicitations'
import { Button } from '@/components/ui/button'
import { Skeleton } from '@/components/ui/skeleton'
import { MatchTable } from '@/features/purchasing/SolicitationParts'
import '@/features/purchasing/purchasing.css'
import { useServiceRead } from '@/lib/useServiceRead'
import { SectionPanel } from '@/components/fiora/shared'
import { Empty, day, plural } from '@/features/home-dashboard/parts'
import { Table } from '@/features/stock/presentation'
import { money, percent, unitPrice } from '@/lib/format'
import { unitLabel } from '@/lib/units'
import { deliveriesHref } from '@/modules'

const requestStates = { AprovadoSemSc: 'Aprovado, sem SC', EmElaboracao: 'Em elaboração' } as const

function Variation({ value }: { value: number | null }) {
  if (value == null) return <span className="hd-muted">Sem base</span>
  const flat = Math.abs(value) < 0.005
  const Icon = flat ? Minus : value > 0 ? ArrowUpRight : ArrowDownRight
  return <span className="pd-variation"><Icon size={14} aria-hidden="true" />{flat ? 'Estável' : percent(value, { fraction: true, sign: true })}
    <span className="sr-only">{flat ? '' : value > 0 ? ' acima da média' : ' abaixo da média'}</span></span>
}

/** Todas as SCs do Soul MV com o produto (ou os códigos da família), com o que já chegou de cada uma. */
function MvSolicitations({ codes }: { codes: string[] }) {
  const key = codes.join(',')
  const read = useCallback((signal: AbortSignal) => searchSolicitations({ codes: key.split(',') }, signal), [key])
  const { data, loading, error, retry } = useServiceRead(read)
  const open = data?.lines.filter(l => l.solicitation.status === 'Aberta' || l.solicitation.status === 'Parcial') ?? []
  return <SectionPanel className="hd-block" title="Histórico de SCs"
    action={open.length ? <span className="hd-summary">{plural(open.length, 'SC aberta', 'SCs abertas')}</span> : undefined}>
    {loading && !data ? <div role="status" aria-busy="true"><span className="sr-only">Procurando as SCs do produto…</span>
      {[1, 2].map(i => <Skeleton key={i} className="po-sk-row" />)}</div>
      : error || !data ? <div><p role="alert">As SCs não carregaram. {error}</p><Button variant="outline" size="sm" onClick={retry}>Tentar novamente</Button></div>
      : data.lines.length
        ? <div className="sol-results"><MatchTable title="Histórico de SCs" rows={data.lines} product={codes.length > 1} /></div>
        : <Empty icon={ClipboardList} title="Nenhuma SC com este produto">Nenhuma SC lida pelo Fiora traz este código.</Empty>}
  </SectionPanel>
}

/** SCs em aberto, histórico, pedidos sem SC, últimas entradas com nota e o preço (média ponderada de 12 meses na unidade do cadastro). */
export function PurchasesTab({ sheet }: { sheet: ProductSheet }) {
  const { purchases: p, product, family } = sheet
  const { can } = useAccess()
  const unit = product.unit
  const many = family.members.length > 1
  const prices = p.prices
  const open = p.orders.reduce((sum, o) => sum + o.remaining, 0)
  return <div className="pd-stack">
    <SectionPanel className="hd-block" title="Preço de compra">
      <dl className="pd-facts">
        <div><dt>Preço médio em 12 meses</dt><dd>{unitPrice(prices.average)}</dd><small>{plural(prices.entries, 'nota considerada', 'notas consideradas')}</small></div>
        <div><dt>Último preço</dt><dd>{unitPrice(prices.last)}</dd><small>{prices.lastOn ? 'Nota de ' + day(prices.lastOn) : 'Sem nota no período'}</small></div>
        <div><dt>Preço anterior</dt><dd>{unitPrice(prices.previous)}</dd><small>{prices.previousOn ? 'Nota de ' + day(prices.previousOn) : 'Sem nota anterior'}</small></div>
        <div><dt>Último contra a média</dt><dd><Variation value={prices.variation} /></dd><small>Positivo: acima da média</small></div>
      </dl>
    </SectionPanel>
    <SectionPanel className="hd-block" title="SCs em aberto"
      description="Emitidas nos últimos 3 meses, com saldo a receber. As atrasadas e as sem prazo ficam fora da projeção."
      action={p.orders.length ? <span className="hd-summary"><Quantity value={open} unit={unit} /><small>a receber em {plural(p.orders.length, 'SC', 'SCs')}</small></span> : undefined}>
      {p.orders.length
        ? <Table title="SCs em aberto" columns={['SC', 'Fornecedor', 'Pedida', 'Recebida', 'Falta', 'Entrega prevista']} numeric={[2, 3, 4]}>
          {p.orders.map(o => <tr key={o.number + o.code}>
            <th scope="row"><span className="hd-cell"><AccessLink className="item-link" to={deliveriesHref({ sc: o.number })}>{o.number}</AccessLink>{many && <small>Produto {o.code}</small>}</span></th>
            <td data-label="Fornecedor">{o.supplier || '—'}</td>
            <td data-label="Pedida" className="numeric"><Quantity value={o.quantity} unit={unit} /></td>
            <td data-label="Recebida" className="numeric"><Quantity value={o.received} unit={unit} /></td>
            <td data-label="Falta" className="numeric"><Quantity value={o.remaining} unit={unit} /></td>
            <td data-label="Entrega prevista"><span className="hd-cell"><span>{o.expected ? day(o.expected) : 'Sem prazo'}</span>
              {o.late ? <span className="hd-late"><Clock3 size={13} aria-hidden="true" />{o.expected ? 'Atrasada' : 'Passou da data máxima'}</span>
                : !o.expected && o.deadline && <small>A SC pede até {day(o.deadline)}</small>}</span></td>
          </tr>)}
        </Table>
        : <Empty icon={ShoppingCart} title="Nenhuma SC em aberto">Nada a receber deste produto.</Empty>}
    </SectionPanel>
    {can('SolicitationsView') && <MvSolicitations codes={many ? family.members.map(m => m.code) : [product.code]} />}
    {can('PurchasingView') && <SectionPanel className="hd-block" title="Pedidos sem SC"
      description="Aprovados nos últimos 60 dias que ainda não viraram SC, e pedidos em elaboração.">
      {p.requests.length
        ? <Table title="Pedidos sem SC" columns={['Pedido', 'Referência', 'Quantidade', 'Situação']} numeric={[2]}>
          {p.requests.map(r => <tr key={r.request + r.code + r.state}>
            <th scope="row"><span className="hd-cell"><span>{r.request}</span>{many && <small>Produto {r.code}</small>}</span></th>
            <td data-label="Referência">{day(r.reference)}</td>
            <td data-label="Quantidade" className="numeric"><Quantity value={r.quantity} unit={unit} empty="Sem quantidade" /></td>
            <td data-label="Situação">{requestStates[r.state]}</td>
          </tr>)}
        </Table>
        : <Empty icon={PackageCheck} title="Nenhum pedido sem SC">Sem novidade: tudo que foi aprovado já virou SC.</Empty>}
    </SectionPanel>}
    <SectionPanel className="hd-block" title="Últimas entradas com nota" description="As 10 entradas mais recentes com nota fiscal, de até 24 meses.">
      {p.entries.length
        ? <Table title="Últimas entradas com nota" columns={['Data', 'Nota e fornecedor', 'Quantidade', 'Preço unitário', 'Total']} numeric={[2, 3, 4]}>
          {p.entries.map((e, i) => <tr key={e.date + (e.invoice ?? '') + i}>
            <th scope="row"><span className="hd-cell"><span>{day(e.date)}</span>{many && <small>Produto {e.code}</small>}</span></th>
            <td data-label="Nota e fornecedor"><span className="hd-cell"><span>{e.invoice ? 'NF ' + e.invoice : 'Sem número'}</span><small>{e.supplier || 'Fornecedor não informado'}</small></span></td>
            <td data-label="Quantidade" className="numeric"><Quantity value={e.quantity} unit={e.unit} /></td>
            <td data-label="Preço unitário" className="numeric">{unitPrice(e.unitPrice)}{unitLabel(e.unit) !== unitLabel(unit) && <small className="hd-note">por <Unit unit={e.unit} /></small>}</td>
            <td data-label="Total" className="numeric">{money(e.total)}</td>
          </tr>)}
        </Table>
        : <Empty icon={FileText} title="Nenhuma entrada com nota">Sem nota fiscal de entrada deste produto nos últimos 24 meses.</Empty>}
    </SectionPanel>
  </div>
}
