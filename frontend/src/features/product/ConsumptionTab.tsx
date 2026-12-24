import { Building2, CalendarDays, ChartColumn, EyeOff } from 'lucide-react'
import type { ProductSheet } from '@/api/products'
import { SectionPanel } from '@/components/fiora/shared'
import { BarList } from '@/components/shared/BarList'
import { ColumnChart, type Column } from '@/components/shared/ColumnChart'
import { Empty, shortDay } from '@/features/home-dashboard/parts'
import { period } from '@/features/stock/presentation'
import { percent, quantity, rate } from '@/lib/format'
import { Rate } from '@/components/shared/Quantity'

const monthShort = new Intl.DateTimeFormat('pt-BR', { month: 'short', timeZone: 'UTC' })
const short = (iso: string) => {
  const date = new Date(iso.slice(0, 10) + 'T00:00:00Z')
  const name = monthShort.format(date).replace('.', '')
  return date.getUTCMonth() === 0 ? `${name}/${String(date.getUTCFullYear()).slice(2)}` : name
}
const directions = { Alta: 'alta', Estavel: 'estável', Queda: 'queda' } as const

/** Consumo do mestre com os filhos: 12 meses com média e tendência, 60 dias recentes e setores. */
export function ConsumptionTab({ sheet }: { sheet: ProductSheet }) {
  const { consumption: c, product } = sheet
  const unit = product.unit
  const amount = (value: number) => quantity(value, unit)
  const months: Column[] = c.months.map(m => ({ key: m.month, label: short(m.month), title: period(m.month), value: m.quantity, partial: !m.complete }))
  const at = (iso: string) => c.months.findIndex(m => m.month === iso)
  const trend = c.trend
  const trendText = trend && (trend.direction === 'Estavel' ? 'Tendência estável'
    : `Tendência de ${directions[trend.direction]}${trend.percent != null ? ` · ${percent(trend.percent, { fraction: true, sign: true })} ao mês` : ''}`)
  const daily: Column[] = c.days.map(d => ({ key: d.date, label: shortDay(d.date), title: shortDay(d.date) + '/' + d.date.slice(0, 4), value: d.quantity }))
  const recorded = c.days.filter(d => d.quantity != null).length
  const sectors = c.sectorFrom && c.sectorTo ? `${period(c.sectorFrom)} a ${period(c.sectorTo)}` : null
  return <div className="pd-stack">
    {sheet.kpis.shared && <p className="hd-notice" role="note"><EyeOff size={16} aria-hidden="true" />
      Este produto também está em estoque que você não vê. O consumo abaixo é do hospital inteiro.</p>}
    <SectionPanel className="hd-block" title="Consumo mensal em 12 meses"
      description="Mês em andamento em cor clara; mês sem relatório não é zero."
      action={<span className="hd-summary">{c.monthlyAverage == null ? 'Sem média' : amount(c.monthlyAverage)}<small>média dos meses fechados</small></span>}>
      <div className="hd-chart">
        {c.months.some(m => m.quantity != null)
          ? <ColumnChart label={`Consumo mensal de ${product.name}`} columns={months} format={amount} values="Ver consumo de cada mês"
            references={c.monthlyAverage != null && c.monthlyAverage > 0 ? [{ key: 'media', label: 'Média ' + amount(c.monthlyAverage), value: c.monthlyAverage }] : []}
            trend={trend && trendText && at(trend.from) >= 0 && at(trend.to) >= 0
              ? { from: at(trend.from), fromValue: trend.fromValue, to: at(trend.to), toValue: trend.toValue, label: trendText } : null}
            legend={<>
              {c.monthlyAverage != null && c.monthlyAverage > 0 && <li><i className="chart-key" data-line="true" aria-hidden="true" />Média mensal</li>}
              {trend && <li><i className="chart-key" data-line="trend" aria-hidden="true" />Tendência pelos meses fechados</li>}
            </>} />
          : <Empty icon={ChartColumn} title="Sem consumo mensal importado">Importe o relatório de consumo mensal na Atualização de dados para ver o histórico.</Empty>}
        {!trend && c.months.some(m => m.quantity != null) && <p className="hd-caption">A tendência aparece com pelo menos 6 meses fechados com registro.</p>}
      </div>
    </SectionPanel>
    <div className="pd-pair">
      <SectionPanel className="hd-block" title="Consumo diário recente"
        description={`Últimos ${c.days.length} dias, até ${c.days.length ? shortDay(c.days[c.days.length - 1].date) : 'hoje'}. ${recorded} com registro.`}
        action={<span className="hd-summary">{c.dailyAverage == null ? 'Sem média' : <Rate value={c.dailyAverage} unit={unit} />}<small>por dia no período</small></span>}>
        <div className="hd-chart">
          {recorded > 0
            ? <ColumnChart label={`Consumo diário de ${product.name}`} columns={daily} format={amount} every={7} height={170} values="Ver consumo de cada dia"
              references={c.dailyAverage != null && c.dailyAverage > 0 ? [{ key: 'media', label: 'Média ' + rate(c.dailyAverage, unit), value: c.dailyAverage }] : []}
              legend={c.dailyAverage != null && c.dailyAverage > 0 && <li><i className="chart-key" data-line="true" aria-hidden="true" />Média diária</li>} />
            : <Empty icon={CalendarDays} title="Sem consumo diário no período">O relatório diário não trouxe este produto nos últimos {c.days.length} dias.</Empty>}
        </div>
      </SectionPanel>
      <SectionPanel className="hd-block" title="Consumo por setor" description={sectors ? `De ${sectors}.` : undefined}>
        <div className="hd-chart">
          {c.sectors.length
            ? <BarList className="pd-sector-bars" label="Consumo por setor" bars={c.sectors.map(s => ({
              key: s.code, label: s.name, detail: `Setor ${s.code} · ${amount(s.quantity)}`, value: s.quantity,
              display: percent(s.share, { fraction: true }), description: `${s.name}: ${percent(s.share, { fraction: true })}, ${amount(s.quantity)}`,
            }))} />
            : <Empty icon={Building2} title="Consumo por setor não importado">
              {sectors ? 'Nenhum setor consumiu este produto no período importado.' : 'Reimporte o relatório financeiro por setor na Atualização de dados.'}</Empty>}
        </div>
      </SectionPanel>
    </div>
  </div>
}
