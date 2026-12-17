import { useMemo, useState } from 'react'
import { CalendarClock, PackageCheck } from 'lucide-react'
import type { HomePanel } from '@/api/dashboard'
import { SectionPanel } from '@/components/fiora/shared'
import { BarList } from '@/components/shared/BarList'
import { Input } from '@/components/ui/input'
import { ItemName, Table } from '@/features/stock/presentation'
import { days, money, moneyCompact, quantity, rate } from '@/lib/format'
import { reference } from './CriticalBlock'
import { day, Empty, ExportButtons, matches, plural, SearchField, TableFooter, usePaged } from './parts'

const TOP = 10
// Campo numérico em pt-BR: aceita "1.500,50", "1.000", "1500" e "1500.5" (ponto seguido de três dígitos é milhar).
const parse = (text: string) => {
  const clean = text.trim().replace(/^R\$/i, '').replace(/\s/g, '')
  if (!clean) return null
  const normalized = clean.includes(',') ? clean.replace(/\./g, '').replace(',', '.')
    : /^\d{1,3}(\.\d{3})+$/.test(clean) ? clean.replace(/\./g, '') : clean
  const n = Number(normalized)
  return Number.isFinite(n) && n >= 0 ? n : null
}

export function SlowBlock({ panel }: { panel: HomePanel }) {
  const { slow, rules, kpis, today } = panel
  const [search, setSearch] = useState('')
  const [minValue, setMinValue] = useState('')
  const [minStock, setMinStock] = useState('')
  const value = parse(minValue), stock = parse(minStock)
  // A ordem vem do servidor: maior valor parado primeiro; sem preço no fim, por saldo.
  const rows = useMemo(() => slow.filter(r => matches(r, search) && (value == null || (r.value ?? -1) >= value) && (stock == null || r.stock >= stock)),
    [slow, search, value, stock])
  const paged = usePaged(rows)
  const top = rows.filter(r => r.value != null && r.value > 0).slice(0, TOP)
  const unpriced = rows.filter(r => r.value == null).length
  const title = 'O que está parado ocupando estoque?'
  return <SectionPanel id="baixo-giro" className="hd-block" title={title}
    description={`Cobertura acima de ${rules.slowCoverageDays} dias ou nenhum consumo em ${rules.slowWindowDays} dias, somando os lotes válidos de todos os locais. Valor pelo último preço de cada produto.`}
    action={slow.length > 0 && <span className="hd-summary" title={money(kpis.idleValue)}>{moneyCompact(kpis.idleValue, 'Sem preço')}<small>em {plural(kpis.idleItems, 'produto')}</small></span>}>
    {slow.length ? <>
      <div className="hd-tools">
        <SearchField label="Buscar código ou produto" value={search} onChange={v => { setSearch(v); paged.reset() }} />
        <label className="hd-number">Valor mínimo (R$)
          <Input inputMode="decimal" value={minValue} placeholder="0,00" aria-invalid={minValue.trim() !== '' && value == null}
            onChange={e => { setMinValue(e.target.value); paged.reset() }} /></label>
        <label className="hd-number">Saldo mínimo
          <Input inputMode="decimal" value={minStock} placeholder="0" aria-invalid={minStock.trim() !== '' && stock == null}
            onChange={e => { setMinStock(e.target.value); paged.reset() }} /></label>
      </div>
      {(minValue.trim() !== '' && value == null) || (minStock.trim() !== '' && stock == null)
        ? <p className="hd-filtered" role="alert">Use só números, como 1.500,00. Filtro com número inválido fica de fora.</p> : null}
      {top.length > 0 && <div className="hd-chart">
        <h3 className="hd-chart-title">Os {top.length === 1 ? 'produto' : top.length + ' produtos'} de maior valor parado</h3>
        <BarList className="hd-top-bars" label={`Maior valor parado, até ${TOP} produtos`} bars={top.map(r => ({
          key: String(r.itemId), label: r.name, detail: `${quantity(r.stock, r.unit)} · ${r.coverage == null ? 'sem consumo' : days(r.coverage) + ' de cobertura'}`,
          value: r.value ?? 0, display: moneyCompact(r.value), description: `${r.name}: ${money(r.value)}`,
        }))} />
        {unpriced > 0 && <p className="hd-caption">{plural(unpriced, 'produto sem preço fica', 'produtos sem preço ficam')} só na tabela.</p>}
      </div>}
      <Table title="Produtos parados em baixo giro" numeric={[1, 2, 3]}
        columns={['Produto', 'Saldo em todos os locais', 'Valor', 'Média/dia', 'Cobertura', 'Último consumo', `Vence em ${rules.expiryDays} dias`]}>
        {paged.rows.map(r => <tr key={r.itemId}>
          <th scope="row"><ItemName name={r.name} code={r.code} /></th>
          <td className="numeric" data-label="Saldo em todos os locais">{quantity(r.stock, r.unit)}</td>
          <td className="numeric" data-label="Valor"><span className="hd-cell">{money(r.value)}{r.partialValue && r.value != null && <small>sem o preço de um item da família</small>}</span></td>
          <td className="numeric" data-label="Média/dia">{rate(r.dailyAverage, r.unit)}</td>
          <td data-label="Cobertura">{r.coverage == null ? <span className="hd-muted">Sem consumo</span> : days(r.coverage)}</td>
          <td data-label="Último consumo">{day(r.lastConsumption, 'Sem registro')}</td>
          <td data-label={`Vence em ${rules.expiryDays} dias`}>{r.expiringQuantity > 0
            ? <span className="hd-cell"><span className="hd-expiry"><CalendarClock size={13} aria-hidden="true" />{quantity(r.expiringQuantity, r.unit)}</span>
              <small>a partir de {day(r.nextExpiry)}{r.expiringValue != null && ' · ' + money(r.expiringValue)}</small></span>
            : <span className="hd-muted">Nada</span>}</td>
        </tr>)}
      </Table>
      {!rows.length && <p className="hd-filtered" role="status">Nenhum produto com esses filtros. Tira algum e tenta de novo.</p>}
      <TableFooter total={rows.length} noun={['produto', 'produtos']} paged={paged}>
        <ExportButtons disabled={!rows.length} build={() => ({
          filename: 'baixo-giro-' + today, title, sheet: 'Baixo giro', reference: reference(panel),
          columns: [
            { header: 'Código', width: 12 }, { header: 'Produto', width: 48 }, { header: 'Categoria', width: 30 }, { header: 'Unidade', width: 10 },
            { header: 'Saldo em todos os locais', width: 22 }, { header: 'Valor (R$)', width: 16, format: v => money(v) },
            { header: 'Valor parcial', width: 12 }, { header: 'Média/dia', width: 12, format: v => rate(v) },
            { header: 'Cobertura (dias)', width: 16, format: v => days(v) }, { header: 'Último consumo', width: 16 },
            { header: `Vence em ${rules.expiryDays} dias`, width: 18 }, { header: 'Primeiro vencimento', width: 18 },
            { header: 'Valor a vencer (R$)', width: 18, format: v => money(v) }, { header: 'ABC', width: 6 },
          ],
          rows: rows.map(r => [r.code, r.name, r.category, r.unit, r.stock, r.value, r.partialValue ? 'Sim' : 'Não', r.dailyAverage, r.coverage,
            day(r.lastConsumption, ''), r.expiringQuantity, day(r.nextExpiry, ''), r.expiringValue, r.abc ?? '']),
        })} />
      </TableFooter>
    </> : <Empty icon={PackageCheck} title="Nenhum produto parado">
      Todos os produtos com saldo têm consumo nos últimos {rules.slowWindowDays} dias e cobertura de até {rules.slowCoverageDays} dias.</Empty>}
  </SectionPanel>
}
