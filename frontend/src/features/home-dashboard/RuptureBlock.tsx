import { useMemo, useState } from 'react'
import { CalendarCheck } from 'lucide-react'
import type { HomePanel } from '@/api/dashboard'
import { SectionPanel } from '@/components/fiora/shared'
import { BarList } from '@/components/shared/BarList'
import { ItemName, Table } from '@/features/stock/presentation'
import { count, quantity, rate } from '@/lib/format'
import { reference } from './CriticalBlock'
import { Classes, day, Empty, ExportButtons, matches, OpenOrders, plural, SearchField, shortDay, TableFooter, usePaged } from './parts'

export function RuptureBlock({ panel }: { panel: HomePanel }) {
  const { rupture, ruptureWindows: windows, rules, today } = panel
  const [month, setMonth] = useState<number | null>(null)
  const [search, setSearch] = useState('')
  // A ordem vem do servidor: ruptura mais próxima primeiro.
  const rows = useMemo(() => rupture.filter(r => (month == null || r.month === month) && matches(r, search)), [rupture, month, search])
  const paged = usePaged(rows)
  const chosen = windows.find(w => w.month === month)
  const months = Math.round(rules.horizonDays / 30)
  const title = `O que pode faltar nos próximos ${months} meses?`
  return <SectionPanel id="ruptura" className="hd-block" title={title}
    description={`Projeção dia a dia: estoque utilizável + pedidos com entrega prevista − consumo esperado (a maior média entre 30 e ${rules.windowDays} dias). Pedido com entrega vencida não entra. Os críticos ficam no quadro acima.`}
    action={rupture.length > 0 && <span className="hd-summary">{plural(rupture.length, 'produto')}<small>em {months} meses</small></span>}>
    {rupture.length ? <>
      <div className="hd-chart">
        <h3 className="hd-chart-title">Produtos por mês da ruptura prevista · escolha um mês para filtrar a tabela</h3>
        <BarList className="hd-rupture-bars" label="Produtos com ruptura prevista por mês. Escolha um mês para filtrar a tabela." selected={month == null ? null : String(month)}
          onSelect={key => { setMonth(key == null ? null : Number(key)); paged.reset() }}
          bars={windows.map(w => ({
            key: String(w.month), label: `Mês ${w.month}`, detail: `${shortDay(w.from)} a ${shortDay(w.to)}`, value: w.products, display: count(w.products),
            description: `Mês ${w.month}, de ${day(w.from)} a ${day(w.to)}: ${plural(w.products, 'produto')}. ${month === w.month ? 'Limpar o filtro.' : 'Filtrar a tabela.'}`,
          }))} />
      </div>
      <div className="hd-tools">
        <SearchField label="Buscar código ou produto" value={search} onChange={v => { setSearch(v); paged.reset() }} />
        {chosen && <p className="hd-chip">Mês {chosen.month}: {day(chosen.from)} a {day(chosen.to)}
          <button type="button" className="stk-disclosure" onClick={() => { setMonth(null); paged.reset() }}>Ver os {months} meses</button></p>}
      </div>
      <Table title={`Produtos com ruptura prevista em ${months} meses`} numeric={[1, 2]}
        columns={['Produto', 'Estoque utilizável', 'Consumo previsto/dia', 'Ruptura prevista', 'Pedido em aberto', 'ABC · XYZ']}>
        {paged.rows.map(r => <tr key={r.itemId}>
          <th scope="row"><ItemName name={r.name} code={r.code} /></th>
          <td className="numeric" data-label="Estoque utilizável">{quantity(r.stock, r.unit)}</td>
          <td className="numeric" data-label="Consumo previsto/dia">{rate(r.dailyRate, r.unit)}</td>
          <td data-label="Ruptura prevista"><span className="hd-cell">{day(r.ruptureOn)}<small>em {plural(r.days, 'dia')} · mês {r.month}</small></span></td>
          <td data-label="Pedido em aberto"><OpenOrders incoming={r.incoming} late={r.lateQuantity} unit={r.unit} /></td>
          <td data-label="ABC · XYZ"><Classes abc={r.abc} xyz={r.xyz} /></td>
        </tr>)}
      </Table>
      {!rows.length && <p className="hd-filtered" role="status">Nenhum produto com esses filtros. Tira algum e tenta de novo.</p>}
      <TableFooter total={rows.length} noun={['produto', 'produtos']} paged={paged}>
        <ExportButtons disabled={!rows.length} build={() => ({
          filename: 'ruptura-' + today, title, sheet: 'Ruptura', reference: reference(panel),
          columns: [
            { header: 'Código', width: 12 }, { header: 'Produto', width: 48 }, { header: 'Categoria', width: 30 }, { header: 'Unidade', width: 10 },
            { header: 'Estoque utilizável', width: 18 }, { header: 'Consumo previsto/dia', width: 20, format: v => rate(v) },
            { header: 'Ruptura prevista', width: 16 }, { header: 'Dias até a ruptura', width: 18 }, { header: 'Mês', width: 6 },
            { header: 'Pedido no prazo', width: 16 }, { header: 'Entrega vencida', width: 16 }, { header: 'ABC', width: 6 }, { header: 'XYZ', width: 6 },
          ],
          rows: rows.map(r => [r.code, r.name, r.category, r.unit, r.stock, r.dailyRate, day(r.ruptureOn), r.days, r.month,
            r.incoming, r.lateQuantity, r.abc ?? '', r.xyz == null ? '' : 'XYZ'[r.xyz]]),
        })} />
      </TableFooter>
    </> : <Empty icon={CalendarCheck} title={`Nenhuma ruptura prevista em ${months} meses`}>
      Com o consumo atual e os pedidos no prazo, nenhum produto fora dos críticos fica sem estoque em {rules.horizonDays} dias.</Empty>}
  </SectionPanel>
}
