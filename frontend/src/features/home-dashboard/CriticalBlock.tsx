import { useMemo, useState, type ReactNode } from 'react'
import { ShieldCheck } from 'lucide-react'
import { Link } from 'react-router-dom'
import { Quantity } from '@/components/shared/Quantity'
import type { CriticalProduct, HomePanel } from '@/api/dashboard'
import { SectionPanel } from '@/components/fiora/shared'
import { ItemName, Table } from '@/features/stock/presentation'
import { StockSelect } from '@/features/stock/StockSelect'
import { days, rate, stamp } from '@/lib/format'
import { unitLabel } from '@/lib/units'
import { BandLegend, Classes, day, Empty, Ends, EssentialNote, ExportButtons, frequency, matches, plural, SearchField, TableFooter, Usage, usePaged } from './parts'

type Band = '' | 'urgent' | 'attention'

/** Situação por extenso, para o arquivo exportado. */
const situation = (r: CriticalProduct) => !r.reason ? 'Sob demanda' : r.reason === 'Minimo' ? 'Abaixo do mínimo' : r.urgent ? 'Urgente' : 'Crítico'

/**
 * Lista de críticos ou, com `onDemand`, a de uso esporádico, que não conta como crítica. A ordem vem do servidor.
 * `action` acrescenta uma última coluna com a ação da linha (a retirada da lista, em Análise de estoque).
 */
export function CriticalBlock({ panel, onDemand = false, action }: { panel: HomePanel; onDemand?: boolean; action?: (row: CriticalProduct) => ReactNode }) {
  const { rules, today, freshness } = panel
  const list = onDemand ? panel.onDemand : panel.critical
  const [search, setSearch] = useState('')
  const [category, setCategory] = useState('')
  const [band, setBand] = useState<Band>('')
  const categories = useMemo(() => [...new Set(list.map(r => r.category))].sort((a, b) => a.localeCompare(b, 'pt-BR')), [list])
  const rows = useMemo(() => list.filter(r => matches(r, search) && (!category || r.category === category) &&
    (!band || r.urgent === (band === 'urgent'))), [list, search, category, band])
  const paged = usePaged(rows)
  const urgent = list.filter(r => r.urgent).length
  const title = onDemand ? 'Produtos sob demanda' : 'Produtos com estoque crítico'
  const often = freshness.monthlyBasis ? 'em só 1 dos 3 últimos meses fechados, ou em nenhum,'
    : `em menos de ${rules.recurringWeeks} das últimas ${Math.ceil(rules.windowDays / 7)} semanas`
  return <SectionPanel id={onDemand ? undefined : 'criticos'} className="hd-block" title={title}
    description={onDemand ? `Saíram ${often} e têm menos de ${rules.criticalDays} dias de estoque. Não contam como críticos.`
      : 'Primeiro os de criticidade Z, depois os que acabam antes, a curva ABC e o nome. A data conta só o estoque de hoje, sem SC.'}
    action={list.length > 0 && <span className="hd-summary">{plural(list.length, 'produto')}{!onDemand && <small>{plural(urgent, 'urgente')}</small>}</span>}>
    {list.length ? <>
      <div className="hd-tools">
        <SearchField label="Buscar código ou produto" value={search} onChange={v => { setSearch(v); paged.reset() }} />
        <StockSelect label="Filtrar categoria" value={category} onChange={v => { setCategory(v); paged.reset() }}
          options={[{ value: '', label: 'Todas as categorias' }, ...categories.map(value => ({ value, label: value }))]} />
        {!onDemand && <StockSelect label="Filtrar faixa" value={band} onChange={v => { setBand(v as Band); paged.reset() }}
          options={[{ value: '', label: 'Todas as faixas' }, { value: 'urgent', label: 'Só urgentes' }, { value: 'attention', label: 'Só críticos' }]} />}
      </div>
      {onDemand ? <div className="hd-legend"><p>Algum destes não pode faltar? <Link className="sa-term" to="/StockAnalysis?aba=xyz">Defina a criticidade Z</Link> ou
        um mínimo no cadastro: ele passa a contar como crítico quando zerar ou ficar abaixo do mínimo.</p></div> : <BandLegend rules={rules} />}
      <Table title={onDemand ? 'Produtos de uso esporádico com pouco estoque' : 'Produtos críticos'} numeric={[1]}
        columns={['Produto', 'Estoque', 'Consumo', 'Quando acaba', 'ABC · XYZ', ...(action ? ['Ação'] : [])]}>
        {paged.rows.map(r => <tr key={r.itemId}>
          <th scope="row"><ItemName name={r.name} code={r.code} />{r.monthlyBasis && <small className="hd-note">Média pelos meses fechados</small>}<EssentialNote row={r} /></th>
          <td className="numeric" data-label="Estoque"><Quantity value={r.stock} unit={r.unit} /></td>
          <td data-label="Consumo"><Usage row={r} /></td>
          <td data-label="Quando acaba"><Ends row={r} /></td>
          <td data-label="ABC · XYZ"><Classes abc={r.abc} xyz={r.xyz} /></td>
          {action && <td data-label="Ação">{action(r)}</td>}
        </tr>)}
      </Table>
      {!rows.length && <p className="hd-filtered" role="status">Nenhum produto com esses filtros. Tira algum e tenta de novo.</p>}
      <TableFooter total={rows.length} noun={['produto', 'produtos']} paged={paged}>
        <ExportButtons disabled={!rows.length} build={() => ({
          filename: (onDemand ? 'sob-demanda-' : 'criticos-') + today, title, sheet: onDemand ? 'Sob demanda' : 'Críticos', reference: reference(panel),
          columns: [
            { header: 'Código', width: 12 }, { header: 'Produto', width: 48 }, { header: 'Categoria', width: 30 }, { header: 'Unidade', width: 10 },
            { header: 'Estoque', width: 18 }, { header: 'Média/dia', width: 12, format: v => rate(v) }, { header: 'Saídas', width: 18 },
            { header: 'Última saída', width: 14 }, { header: 'Cobertura (dias)', width: 16, format: v => days(v) }, { header: 'Quando acaba', width: 16 },
            { header: 'Situação', width: 18 }, { header: 'ABC', width: 6 }, { header: 'XYZ', width: 6 },
          ],
          rows: rows.map(r => [r.code, r.name, r.category, unitLabel(r.unit), r.stock, r.dailyAverage, frequency(r.activePeriods, r.periods, r.monthlyBasis).replace('saiu em ', ''),
            day(r.lastConsumption, ''), r.coverage, r.stock <= 0 ? 'Zerado' : day(r.ruptureOn, 'Sem previsão'), situation(r), r.abc ?? '', r.xyz == null ? '' : 'XYZ'[r.xyz]]),
        })} />
      </TableFooter>
    </> : onDemand ? <Empty icon={ShieldCheck} title="Nenhum produto sob demanda">Nenhum produto de uso esporádico com menos de {rules.criticalDays} dias de estoque.</Empty>
      : <Empty icon={ShieldCheck} title={`Nada acaba nos próximos ${rules.criticalDays} dias`}>
        Nenhum produto de uso recorrente nesse prazo, e nenhum dos que não podem faltar zerado ou abaixo do mínimo.</Empty>}
  </SectionPanel>
}

/** Período do consumo da média: as datas vêm do servidor (90 dias do diário ou os 3 últimos meses fechados). */
export function consumptionPeriod({ freshness: f, rules }: HomePanel) {
  const months = Math.round(rules.coverageDays / 30)
  return f.coverageFrom && f.coverageTo ? `${months} meses (consumo de ${day(f.coverageFrom)} a ${day(f.coverageTo)})` : `${months} meses`
}

export function reference(panel: HomePanel) {
  const mirror = stamp(panel.freshness.mirrorAt, 'indisponível')
  return `Calculado em ${day(panel.today)} | Espelho de estoque: ${mirror} | Consumo até ${day(panel.freshness.consumptionThrough, 'sem registro')} | Média da cobertura: ${consumptionPeriod(panel)}`
}
