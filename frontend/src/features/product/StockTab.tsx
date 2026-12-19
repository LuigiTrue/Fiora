import { useState } from 'react'
import { Boxes, CalendarX2, CircleCheck, Clock3, Infinity as NoExpiry, MapPin, TriangleAlert } from 'lucide-react'
import type { LotState, ProductSheet, SheetLot } from '@/api/products'
import { SectionPanel } from '@/components/fiora/shared'
import { Button } from '@/components/ui/button'
import { Empty, day, plural } from '@/features/home-dashboard/parts'
import { Table } from '@/features/stock/presentation'
import { count, quantity } from '@/lib/format'

const states: Record<LotState, { label: string; icon: typeof Clock3 }> = {
  Vencido: { label: 'Vencido', icon: CalendarX2 },
  VenceEmBreve: { label: 'Vence em breve', icon: Clock3 },
  Valido: { label: 'Válido', icon: CircleCheck },
  SemValidade: { label: 'Sem validade', icon: NoExpiry },
}

function Expiry({ lot }: { lot: SheetLot }) {
  const { label, icon: Icon } = states[lot.state]
  const when = lot.days == null ? null : lot.days < 0 ? `há ${plural(-lot.days, 'dia')}` : lot.days === 0 ? 'hoje' : `em ${plural(lot.days, 'dia')}`
  return <span className="hd-cell">
    <span className="pd-lot-state" data-state={lot.state}><Icon size={13} aria-hidden="true" />{label}</span>
    {lot.expiry && <small>{day(lot.expiry)}{when ? ' · ' + (lot.state === 'Vencido' ? 'venceu ' : 'vence ') + when : ''}</small>}
  </span>
}

const LOTS_SHOWN = 12

/** Saldo por local (válido e vencido) e lotes por validade, com os que vencem antes do uso destacados. */
export function StockTab({ sheet }: { sheet: ProductSheet }) {
  const { locations, lots, product, family, thresholds } = sheet
  const unit = product.unit
  const [all, setAll] = useState(false)
  const many = family.members.length > 1
  const valid = locations.reduce((sum, l) => sum + l.quantity, 0)
  const expired = locations.reduce((sum, l) => sum + l.expired, 0)
  const shown = all ? lots : lots.slice(0, LOTS_SHOWN)
  const risky = lots.filter(l => l.atRisk > 0).length
  return <div className="pd-stack">
    <SectionPanel className="hd-block" title="Saldo por local"
      description="Lotes válidos e vencidos em cada local. Todo lote válido entra na cobertura, em qualquer local. “Conta no pedido” indica os estoques do pedido de compras."
      action={<span className="hd-summary">{quantity(valid, unit)}<small>válido em {plural(locations.filter(l => l.quantity > 0).length, 'local', 'locais')}</small></span>}>
      {locations.length
        ? <Table title="Saldo por local" columns={['Local', 'Conta no pedido', 'Saldo válido', 'Vencido']} numeric={[2, 3]}>
          {locations.map(l => <tr key={l.code}>
            <th scope="row"><span className="hd-cell"><span>{l.code} · {l.name}</span>{l.role && <small>{l.role}</small>}</span></th>
            <td data-label="Conta no pedido">{l.counts ? 'Sim' : 'Não'}</td>
            <td data-label="Saldo válido" className="numeric">{quantity(l.quantity, unit)}</td>
            <td data-label="Vencido" className="numeric">{l.expired > 0 ? <span className="pd-expired">{quantity(l.expired, unit)}</span> : <span className="hd-muted">—</span>}</td>
          </tr>)}
          {locations.length > 1 && <tr className="pd-total"><th scope="row">Total</th><td data-label="Conta no pedido" />
            <td data-label="Saldo válido" className="numeric">{quantity(valid, unit)}</td>
            <td data-label="Vencido" className="numeric">{expired > 0 ? quantity(expired, unit) : '—'}</td></tr>}
        </Table>
        : <Empty icon={MapPin} title="Sem saldo em nenhum local">O último espelho de estoque não trouxe lote deste produto.</Empty>}
    </SectionPanel>
    <SectionPanel className="hd-block" title="Lotes e validade"
      description={`Do que vence primeiro ao último. “Vence em breve” é até ${thresholds.expiryDays} dias; “pode vencer antes do uso” segue o consumo médio.`}
      action={risky > 0 ? <span className="hd-summary">{count(risky)}<small>{risky === 1 ? 'lote pode vencer antes do uso' : 'lotes podem vencer antes do uso'}</small></span> : undefined}>
      {lots.length
        ? <>
          <Table title="Lotes e validade" columns={[many ? 'Lote e produto' : 'Lote', 'Local', 'Quantidade', 'Validade', 'Antes do uso']} numeric={[2]}>
            {shown.map(l => <tr key={l.code + l.batch + l.location} data-state={l.state}>
              <th scope="row"><span className="hd-cell"><span>{l.batch}</span>{many && <small>Produto {l.code}</small>}</span></th>
              <td data-label="Local">{l.location} · {l.locationName}</td>
              <td data-label="Quantidade" className="numeric">{l.quantity < 0 ? <span className="pd-expired">{quantity(l.quantity, unit)}</span> : quantity(l.quantity, unit)}</td>
              <td data-label="Validade"><Expiry lot={l} /></td>
              <td data-label="Antes do uso">{l.atRisk > 0
                ? <span className="hd-expiry"><TriangleAlert size={13} aria-hidden="true" />{quantity(l.atRisk, unit)} podem vencer</span>
                : <span className="hd-muted">—</span>}</td>
            </tr>)}
          </Table>
          {lots.length > LOTS_SHOWN && <div className="hd-footer"><span>{plural(lots.length, 'lote')}{all ? '' : ` · mostrando ${LOTS_SHOWN}`}</span>
            <div><Button variant="outline" size="sm" onClick={() => setAll(!all)}>{all ? 'Mostrar menos' : 'Mostrar todos os lotes'}</Button></div></div>}
        </>
        : <Empty icon={Boxes} title="Nenhum lote no espelho">Sem lote registrado para este produto e os filhos dele.</Empty>}
    </SectionPanel>
  </div>
}
