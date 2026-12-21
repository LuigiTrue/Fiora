import { useCallback } from 'react'
import { ArrowDownRight, ArrowUpRight, ClipboardList, Clock3, FileText, Minus, PackageCheck, ShoppingCart } from 'lucide-react'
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
import { money, percent, quantity } from '@/lib/format'

const requestStates = { AprovadoSemOc: 'Aprovado, sem OC', EmElaboracao: 'Em elaboração' } as const

function Variation({ value }: { value: number | null }) {
  if (value == null) return <span className="hd-muted">Sem base</span>
  const flat = Math.abs(value) < 0.005
  const Icon = flat ? Minus : value > 0 ? ArrowUpRight : ArrowDownRight
  return <span className="pd-variation"><Icon size={14} aria-hidden="true" />{flat ? 'Estável' : percent(value, { fraction: true, sign: true })}
    <span className="sr-only">{flat ? '' : value > 0 ? ' acima da média' : ' abaixo da média'}</span></span>
}

/** Solicitações de compra do Soul MV com o produto (ou os códigos da família), com o que já chegou de cada uma. */
function MvSolicitations({ codes }: { codes: string[] }) {
  const key = codes.join(',')
  const read = useCallback((signal: AbortSignal) => searchSolicitations({ codes: key.split(',') }, signal), [key])
  const { data, loading, error, retry } = useServiceRead(read)
  const open = data?.lines.filter(l => l.solicitation.status === 'Aberta' || l.solicitation.status === 'Parcial') ?? []
  return <SectionPanel className="hd-block" title="Solicitações de compra do Soul MV"
    description="Relatórios de solicitação lidos das pastas de cotação no Drive. O recebido vem das entradas do Soul MV, das NFs conferidas e do Registro de Produtos, pelo código do produto."
    action={open.length ? <span className="hd-summary">{plural(open.length, 'solicitação aberta', 'solicitações abertas')}</span> : undefined}>
    {loading && !data ? <div role="status" aria-busy="true"><span className="sr-only">Procurando as solicitações do produto…</span>
      {[1, 2].map(i => <Skeleton key={i} className="po-sk-row" />)}</div>
      : error || !data ? <div><p role="alert">Falha ao consultar as solicitações de compra. {error}</p><Button variant="outline" size="sm" onClick={retry}>Tentar novamente</Button></div>
      : data.lines.length
        ? <div className="sol-results"><MatchTable title="Solicitações de compra do Soul MV" rows={data.lines} product={codes.length > 1} /></div>
        : <Empty icon={ClipboardList} title="Nenhuma solicitação com este produto">Nenhuma solicitação de compra guardada no Fiora traz este código.</Empty>}
  </SectionPanel>
}

/** Pedidos em aberto, solicitações, últimas entradas com nota e o preço (média ponderada de 12 meses na unidade do cadastro). */
export function PurchasesTab({ sheet }: { sheet: ProductSheet }) {
  const { purchases: p, product, family } = sheet
  const unit = product.unit
  const many = family.members.length > 1
  const prices = p.prices
  const open = p.orders.reduce((sum, o) => sum + o.remaining, 0)
  return <div className="pd-stack">
    <SectionPanel className="hd-block" title="Preço de compra"
      description={`Média ponderada pela quantidade das notas dos últimos 12 meses, só nas entradas em ${unit} (em produto de mL, a nota por embalagem entra convertida pelo volume). A variação compara o último preço com a média.`}>
      <dl className="pd-facts">
        <div><dt>Preço médio em 12 meses</dt><dd>{money(prices.average)}</dd><small>{plural(prices.entries, 'nota considerada', 'notas consideradas')}</small></div>
        <div><dt>Último preço</dt><dd>{money(prices.last)}</dd><small>{prices.lastOn ? 'Nota de ' + day(prices.lastOn) : 'Sem nota no período'}</small></div>
        <div><dt>Preço anterior</dt><dd>{money(prices.previous)}</dd><small>{prices.previousOn ? 'Nota de ' + day(prices.previousOn) : 'Sem nota anterior'}</small></div>
        <div><dt>Último contra a média</dt><dd><Variation value={prices.variation} /></dd><small>Positivo: o último preço ficou acima da média</small></div>
      </dl>
    </SectionPanel>
    <SectionPanel className="hd-block" title="Pedidos em aberto"
      description="Ordens de compra com saldo a receber. As de entrega vencida aparecem primeiro e ficam fora da projeção."
      action={p.orders.length ? <span className="hd-summary">{quantity(open, unit)}<small>a receber em {plural(p.orders.length, 'pedido')}</small></span> : undefined}>
      {p.orders.length
        ? <Table title="Pedidos em aberto" columns={['Ordem de compra', 'Fornecedor', 'Pedida', 'Recebida', 'Falta', 'Entrega prevista']} numeric={[2, 3, 4]}>
          {p.orders.map(o => <tr key={o.number + o.code}>
            <th scope="row"><span className="hd-cell"><span>{o.number}</span>{many && <small>Produto {o.code}</small>}</span></th>
            <td data-label="Fornecedor">{o.supplier || '—'}</td>
            <td data-label="Pedida" className="numeric">{quantity(o.quantity, unit)}</td>
            <td data-label="Recebida" className="numeric">{quantity(o.received, unit)}</td>
            <td data-label="Falta" className="numeric">{quantity(o.remaining, unit)}</td>
            <td data-label="Entrega prevista">{o.late
              ? <span className="hd-cell"><span>{day(o.promisedOn)}</span><span className="hd-late"><Clock3 size={13} aria-hidden="true" />Entrega vencida</span></span>
              : day(o.promisedOn)}</td>
          </tr>)}
        </Table>
        : <Empty icon={ShoppingCart} title="Nenhum pedido em aberto">Sem ordem de compra com saldo a receber para este produto.</Empty>}
    </SectionPanel>
    <MvSolicitations codes={many ? family.members.map(m => m.code) : [product.code]} />
    <SectionPanel className="hd-block" title="Solicitações sem ordem de compra"
      description="Pedidos aprovados nos últimos 60 dias que ainda não viraram OC e pedidos em elaboração.">
      {p.requests.length
        ? <Table title="Solicitações sem ordem de compra" columns={['Pedido', 'Referência', 'Quantidade', 'Situação']} numeric={[2]}>
          {p.requests.map(r => <tr key={r.request + r.code + r.state}>
            <th scope="row"><span className="hd-cell"><span>{r.request}</span>{many && <small>Produto {r.code}</small>}</span></th>
            <td data-label="Referência">{day(r.reference)}</td>
            <td data-label="Quantidade" className="numeric">{quantity(r.quantity, unit, 'Sem quantidade')}</td>
            <td data-label="Situação">{requestStates[r.state]}</td>
          </tr>)}
        </Table>
        : <Empty icon={PackageCheck} title="Sem solicitação pendente">Sem novidade: nenhum pedido aprovado sem OC nem em elaboração.</Empty>}
    </SectionPanel>
    <SectionPanel className="hd-block" title="Últimas entradas com nota" description="As 10 entradas mais recentes com nota fiscal, de até 24 meses.">
      {p.entries.length
        ? <Table title="Últimas entradas com nota" columns={['Data', 'Nota e fornecedor', 'Quantidade', 'Preço unitário', 'Total']} numeric={[2, 3, 4]}>
          {p.entries.map((e, i) => <tr key={e.date + (e.invoice ?? '') + i}>
            <th scope="row"><span className="hd-cell"><span>{day(e.date)}</span>{many && <small>Produto {e.code}</small>}</span></th>
            <td data-label="Nota e fornecedor"><span className="hd-cell"><span>{e.invoice ? 'NF ' + e.invoice : 'Sem número'}</span><small>{e.supplier || 'Fornecedor não informado'}</small></span></td>
            <td data-label="Quantidade" className="numeric">{quantity(e.quantity, e.unit)}</td>
            <td data-label="Preço unitário" className="numeric">{money(e.unitPrice)}{e.unit.trim().toUpperCase() !== unit.trim().toUpperCase() && <small className="hd-note">por {e.unit}</small>}</td>
            <td data-label="Total" className="numeric">{money(e.total)}</td>
          </tr>)}
        </Table>
        : <Empty icon={FileText} title="Nenhuma entrada com nota">Sem nota fiscal de entrada deste produto nos últimos 24 meses.</Empty>}
    </SectionPanel>
  </div>
}
