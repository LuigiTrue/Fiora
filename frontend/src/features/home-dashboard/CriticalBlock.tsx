import { useMemo, useState, type ReactNode } from 'react'
import { ShieldCheck } from 'lucide-react'
import { Quantity, Rate } from '@/components/shared/Quantity'
import type { CriticalProduct, HomePanel } from '@/api/dashboard'
import { SectionPanel } from '@/components/fiora/shared'
import { ItemName, Table } from '@/features/stock/presentation'
import { StockSelect } from '@/features/stock/StockSelect'
import { days, rate, stamp } from '@/lib/format'
import { unitLabel } from '@/lib/units'
import { BandLegend, between, Classes, Coverage, day, Empty, ExportButtons, matches, OpenOrders, plural, SearchField, TableFooter, usePaged } from './parts'

type Band = '' | 'urgent' | 'attention'

/** `action` acrescenta uma última coluna com a ação da linha (a retirada da lista, em Análise de estoque). */
export function CriticalBlock({ panel, action }: { panel: HomePanel; action?: (row: CriticalProduct) => ReactNode }) {
  const { critical, rules, today } = panel
  const [search, setSearch] = useState('')
  const [category, setCategory] = useState('')
  const [band, setBand] = useState<Band>('')
  const categories = useMemo(() => [...new Set(critical.map(r => r.category))].sort((a, b) => a.localeCompare(b, 'pt-BR')), [critical])
  // A ordem vem do servidor: menor cobertura primeiro.
  const rows = useMemo(() => critical.filter(r => matches(r, search) && (!category || r.category === category) &&
    (!band || (r.coverage < rules.urgentDays) === (band === 'urgent'))), [critical, search, category, band, rules.urgentDays])
  const paged = usePaged(rows)
  const urgent = critical.filter(r => r.coverage < rules.urgentDays).length
  const title = 'Produtos com estoque crítico'
  return <SectionPanel id="criticos" className="hd-block" title={title}
    action={critical.length > 0 && <span className="hd-summary">{plural(critical.length, 'produto')}<small>{plural(urgent, 'urgente')}</small></span>}>
    {critical.length ? <>
      <div className="hd-tools">
        <SearchField label="Buscar código ou produto" value={search} onChange={v => { setSearch(v); paged.reset() }} />
        <StockSelect label="Filtrar categoria" value={category} onChange={v => { setCategory(v); paged.reset() }}
          options={[{ value: '', label: 'Todas as categorias' }, ...categories.map(value => ({ value, label: value }))]} />
        <StockSelect label="Filtrar faixa de cobertura" value={band} onChange={v => { setBand(v as Band); paged.reset() }}
          options={[{ value: '', label: 'Todas as faixas' }, { value: 'urgent', label: `Urgente · menos de ${rules.urgentDays} dias` },
            { value: 'attention', label: `Crítico · ${rules.urgentDays} a ${rules.criticalDays - 1} dias` }]} />
      </div>
      <BandLegend rules={rules} />
      <Table title={`Produtos com cobertura abaixo de ${rules.criticalDays} dias`} numeric={[1, 2]}
        columns={['Produto', 'Estoque', 'Média/dia', 'Cobertura', 'Ruptura prevista', 'Pedido em aberto', 'ABC · XYZ', ...(action ? ['Ação'] : [])]}>
        {paged.rows.map(r => <tr key={r.itemId}>
          <th scope="row"><ItemName name={r.name} code={r.code} />{r.monthlyBasis && <small className="hd-note">Média pelos meses fechados</small>}</th>
          <td className="numeric" data-label="Estoque"><Quantity value={r.stock} unit={r.unit} /></td>
          <td className="numeric" data-label="Média/dia"><Rate value={r.dailyAverage} unit={r.unit} /></td>
          <td data-label="Cobertura"><Coverage value={r.coverage} rules={rules} /></td>
          <td data-label="Ruptura prevista">{r.ruptureOn
            ? <span className="hd-cell">{day(r.ruptureOn)}<small>{relative(between(today, r.ruptureOn))}</small></span>
            : <span className="hd-muted">Pedidos cobrem {rules.horizonDays} dias</span>}</td>
          <td data-label="Pedido em aberto"><OpenOrders incoming={r.incoming} next={r.nextDelivery} late={r.lateQuantity} unit={r.unit} /></td>
          <td data-label="ABC · XYZ"><Classes abc={r.abc} xyz={r.xyz} /></td>
          {action && <td data-label="Ação">{action(r)}</td>}
        </tr>)}
      </Table>
      {!rows.length && <p className="hd-filtered" role="status">Nenhum produto com esses filtros. Tira algum e tenta de novo.</p>}
      <TableFooter total={rows.length} noun={['produto', 'produtos']} paged={paged}>
        <ExportButtons disabled={!rows.length} build={() => ({
          filename: 'criticos-' + today, title, sheet: 'Críticos', reference: reference(panel),
          columns: [
            { header: 'Código', width: 12 }, { header: 'Produto', width: 48 }, { header: 'Categoria', width: 30 }, { header: 'Unidade', width: 10 },
            { header: 'Estoque', width: 18 }, { header: 'Média/dia', width: 12, format: v => rate(v) },
            { header: 'Cobertura (dias)', width: 16, format: v => days(v) }, { header: 'Ruptura prevista', width: 16 },
            { header: 'Pedido no prazo', width: 16 }, { header: 'Próxima entrega', width: 16 }, { header: 'Entrega vencida', width: 16 },
            { header: 'ABC', width: 6 }, { header: 'XYZ', width: 6 },
          ],
          rows: rows.map(r => [r.code, r.name, r.category, unitLabel(r.unit), r.stock, r.dailyAverage, r.coverage, day(r.ruptureOn, ''),
            r.incoming, day(r.nextDelivery, ''), r.lateQuantity, r.abc ?? '', r.xyz == null ? '' : 'XYZ'[r.xyz]]),
        })} />
      </TableFooter>
    </> : <Empty icon={ShieldCheck} title={`Nada acaba nos próximos ${rules.criticalDays} dias`}>
      Nenhum produto com cobertura abaixo de {rules.criticalDays} dias.</Empty>}
  </SectionPanel>
}

/** Período do consumo da média: as datas vêm do servidor (180 dias do diário ou os 6 meses fechados). */
export function consumptionPeriod({ freshness: f, rules }: HomePanel) {
  const months = Math.round(rules.coverageDays / 30)
  return f.coverageFrom && f.coverageTo ? `${months} meses (consumo de ${day(f.coverageFrom)} a ${day(f.coverageTo)})` : `${months} meses`
}

const relative = (n: number) => n <= 0 ? 'hoje' : n === 1 ? 'amanhã' : `em ${n} dias`

export function reference(panel: HomePanel) {
  const mirror = stamp(panel.freshness.mirrorAt, 'indisponível')
  return `Calculado em ${day(panel.today)} | Espelho de estoque: ${mirror} | Consumo até ${day(panel.freshness.consumptionThrough, 'sem registro')} | Média da cobertura: ${consumptionPeriod(panel)}`
}
