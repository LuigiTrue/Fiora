import { useMemo, useState } from 'react'
import { Link, useLocation, useSearchParams } from 'react-router-dom'
import { Activity, Boxes, CalendarClock, CalendarDays, CalendarOff, OctagonAlert, ShieldCheck, SlidersHorizontal, TrendingUp, TriangleAlert, type LucideIcon } from 'lucide-react'
import { useAccess } from '@/auth/SessionProvider'
import { readAttention, type AttentionKind, type AttentionReport, type AttentionRow } from '@/api/stockAlerts'
import { SectionPanel } from '@/components/fiora/shared'
import { Quantity } from '@/components/shared/Quantity'
import { Button } from '@/components/ui/button'
import { between, Classes, day, Empty, ExportButtons, matches, ScopedEmpty, SearchField, TableFooter, usePaged } from '@/features/home-dashboard/parts'
import { categoryNames } from '@/lib/categories'
import { count, days, percent, plural, rate, stamp, unitPrice } from '@/lib/format'
import { unitLabel } from '@/lib/units'
import { keepScope } from '@/lib/productScope'
import { useProductScope, useScoped } from '@/lib/useProductScope'
import { useServiceRead } from '@/lib/useServiceRead'
import { deliveriesHref, withReturn } from '@/modules'
import { ItemName, period, Table } from './presentation'
import { StockLoading } from './StockLoading'
import { StockSelect } from './StockSelect'
import './stock-alerts.css'

const kinds: Record<AttentionKind, { label: string; icon: LucideIcon; band: 'urgent' | 'attention' | 'neutral' }> = {
  CriticoSemSc: { label: 'Crítico sem SC', icon: OctagonAlert, band: 'urgent' },
  AcabaAntes: { label: 'Acaba antes da entrega', icon: CalendarClock, band: 'attention' },
  SemPrazo: { label: 'SC sem prazo', icon: CalendarOff, band: 'attention' },
  Preco: { label: 'Aumento de preço', icon: TrendingUp, band: 'neutral' },
  Excesso: { label: 'Estoque alto', icon: Boxes, band: 'neutral' },
}
const real = (value: number) => '+' + percent(value, { fraction: true })

/** O que gerou o alerta, em uma frase curta com os números do produto. */
function reason(kind: AttentionKind, { delivery: d, price, coverage }: AttentionRow, today: string) {
  switch (kind) {
    case 'CriticoSemSc': return 'Nenhuma SC aberta'
    case 'AcabaAntes': return d!.expected! < today ? `SC ${d!.number} atrasada desde ${day(d!.expected)}` : `SC ${d!.number} prevista para ${day(d!.expected)}`
    case 'SemPrazo': return `SC ${d!.number} sem data prevista de entrega`
    case 'Preco': return `${real(price!.increase)} acima do IPCA: ${unitPrice(price!.current)} contra média de ${unitPrice(price!.average)}`
    case 'Excesso': return coverage == null ? 'Nenhum consumo em 180 dias' : coverage > 365 ? 'Dura mais de 1 ano' : `Dura ${days(coverage)}`
  }
}

function Occurrences({ row, today }: { row: AttentionRow; today: string }) {
  const { can } = useAccess()
  const { pathname, search } = useLocation()
  return <ul className="sa-occurrences">{row.kinds.map(kind => {
    const { label, icon: Icon, band } = kinds[kind]
    return <li key={kind}><span className="hd-band" data-band={band}><Icon size={14} aria-hidden="true" />{label}</span><small>{reason(kind, row, today)}</small>
      {kind === 'SemPrazo' && can('SolicitationsEdit') && <Link className="sa-term" to={withReturn(deliveriesHref({ sc: row.delivery!.number }), pathname + search)}>Informar prazo</Link>}</li>
  })}</ul>
}

function StockTable({ rows, report: { today } }: { rows: AttentionRow[]; report: AttentionReport }) {
  return <Table title="Produtos que pedem atenção" numeric={[2, 3]} columns={['Produto', 'Ocorrências', 'Estoque', 'Cobertura', 'Acaba em', 'ABC · XYZ']}>
    {rows.map(r => <tr key={r.itemId}>
      <th scope="row"><ItemName name={r.name} code={r.code} unit={r.unit} /></th>
      <td data-label="Ocorrências"><Occurrences row={r} today={today} /></td>
      <td className="numeric" data-label="Estoque"><Quantity value={r.stock} unit={r.unit} /></td>
      <td className="numeric" data-label="Cobertura">{days(r.coverage)}</td>
      <td data-label="Acaba em">{r.ruptureOn
        ? <span className="hd-cell">{day(r.ruptureOn)}<small>em {plural(Math.max(0, between(today, r.ruptureOn)), 'dia')}</small></span> : <span className="hd-muted">—</span>}</td>
      <td data-label="ABC · XYZ"><Classes abc={r.abc} xyz={r.xyz} /></td>
    </tr>)}
  </Table>
}

function PriceTable({ rows }: { rows: AttentionRow[] }) {
  return <Table title="Produtos com aumento real de preço" numeric={[1, 2, 3, 4]}
    columns={['Produto', 'Média corrigida', 'Preço atual', 'Aumento real', 'Compra anterior', 'Fornecedor']}>
    {rows.map(({ price, ...r }) => price && <tr key={r.itemId}>
      <th scope="row"><ItemName name={r.name} code={r.code} unit={r.unit} /></th>
      <td className="numeric" data-label="Média corrigida"><span className="hd-cell">{unitPrice(price.average)}<small>{plural(price.purchases, 'compra')} em 12 meses</small></span></td>
      <td className="numeric" data-label="Preço atual"><span className="hd-cell">{unitPrice(price.current)}<small>{day(price.currentOn)}</small></span></td>
      <td className="numeric" data-label="Aumento real"><strong>{real(price.increase)}</strong></td>
      <td className="numeric" data-label="Compra anterior"><span className="hd-cell">{unitPrice(price.previousCorrected)}<small>{unitPrice(price.previous)} em {day(price.previousOn)}</small></span></td>
      <td data-label="Fornecedor">{price.supplier || <span className="hd-muted">Não informado</span>}</td>
    </tr>)}
  </Table>
}

const nothing: AttentionRow[] = []

/** Atenção: um produto por linha, com todas as ocorrências dele. O tipo escolhido fica no endereço (`?tipo=`). */
export function AttentionPanel() {
  const { can } = useAccess()
  const { data, error, retry } = useServiceRead(readAttention)
  const scope = useProductScope()
  const all = useScoped(data?.rows ?? nothing)
  const [params, setParams] = useSearchParams()
  const [search, setSearch] = useState('')
  const [askedGroup, setGroup] = useState('')
  const asked = params.get('tipo')
  const kind = asked && Object.hasOwn(kinds, asked) ? asked as AttentionKind : null
  const groups = useMemo(() => [...new Set(all.map(r => r.group))].sort((a, b) => a - b), [all])
  // O grupo escolhido pode sair da lista com o filtro geral: aí valem todos.
  const group = groups.some(g => String(g) === askedGroup) ? askedGroup : ''
  const rows = useMemo(() => {
    const found = all.filter(r => (!kind || r.kinds.includes(kind)) && (!group || r.group === Number(group)) && matches(r, search))
    // No filtro de preço, o maior aumento primeiro; nos outros vale a ordem do servidor.
    return kind === 'Preco' ? found.sort((a, b) => b.price!.increase - a.price!.increase) : found
  }, [all, kind, group, search])
  const paged = usePaged(rows)
  if (!data) return error
    ? <section className="stk-panel"><p role="alert">A lista de atenção não carregou. {error}</p><Button onClick={retry}>Tentar de novo</Button></section>
    : <StockLoading section="atencao" />
  const { freshness: f, limits, ipcaThrough, today } = data
  const choose = (next: AttentionKind | null) => {
    paged.reset()
    setParams(keepScope(params, next ? { aba: 'atencao', tipo: next } : { aba: 'atencao' }), { replace: true })
  }
  return <div className="hd-page">
    <ul className="hd-freshness" aria-label="Atualização dos dados">
      <li><CalendarDays size={15} aria-hidden="true" />Espelho de estoque <strong>{stamp(f.mirrorAt, 'indisponível')}</strong></li>
      <li><Activity size={15} aria-hidden="true" />Consumo diário <strong>{f.consumptionThrough ? 'até ' + day(f.consumptionThrough) : 'sem registro'}</strong></li>
      <li><TrendingUp size={15} aria-hidden="true" />IPCA <strong>{ipcaThrough ? 'até ' + period(ipcaThrough) : 'ainda não carregado'}</strong></li>
    </ul>
    <SectionPanel className="hd-block" title="Produtos que pedem atenção" action={<div className="sa-limits">
      <span>Estoque alto: mais de {plural(limits.coverageDays, 'dia')}<br />Preço: mais de {percent(limits.priceIncrease)} acima do IPCA</span>
      {can('CatalogView') && <Button asChild variant="outline" size="sm"><Link to={withReturn('/Configuracoes?aba=alerts', '/StockAnalysis?' + params)}><SlidersHorizontal aria-hidden="true" />Ajustar limites</Link></Button>}</div>}>
      <div className="hd-tools" role="group" aria-label="Tipo de ocorrência">
        <Button size="sm" variant={kind ? 'outline' : 'secondary'} aria-pressed={!kind} onClick={() => choose(null)}>Todas<span className="sa-count">{count(all.length)}</span></Button>
        {data.counts.map(({ kind: k }) => <Button key={k} size="sm" variant={kind === k ? 'secondary' : 'outline'} aria-pressed={kind === k}
          onClick={() => choose(k)}>{kinds[k].label}<span className="sa-count">{count(all.filter(r => r.kinds.includes(k)).length)}</span></Button>)}
      </div>
      <div className="hd-tools">
        <SearchField label="Buscar código ou produto" value={search} onChange={v => { setSearch(v); paged.reset() }} />
        <StockSelect label="Grupo do produto" value={group} onChange={v => { setGroup(v); paged.reset() }}
          options={[{ value: '', label: 'Todos os grupos' }, ...groups.map(g => ({ value: String(g), label: categoryNames[g] ?? 'Grupo ' + g }))]} />
      </div>
      {!ipcaThrough && <p className="hd-notice" role="note"><TriangleAlert size={16} aria-hidden="true" />
        O índice do IPCA ainda não foi carregado. A comparação de preços começa assim que ele chegar.</p>}
      {rows.length > 0 ? kind === 'Preco' ? <PriceTable rows={paged.rows} /> : <StockTable rows={paged.rows} report={data} />
        : scope.active && !all.length ? <ScopedEmpty /> : <Empty icon={ShieldCheck} title={data.rows.length ? 'Nenhum produto com esses filtros' : 'Nenhum produto pede atenção'}>
          {data.rows.length ? 'Escolhe outro tipo de ocorrência ou limpa a busca.' : 'Estoque, entregas e preços estão dentro dos limites.'}</Empty>}
      <TableFooter total={rows.length} noun={['produto', 'produtos']} paged={paged}>
        <ExportButtons disabled={!rows.length} build={() => ({
          filename: 'atencao-' + today, title: 'Produtos que pedem atenção', sheet: 'Atenção',
          reference: `Espelho de estoque: ${stamp(f.mirrorAt, 'indisponível')} | IPCA até ${ipcaThrough ? period(ipcaThrough) : 'indisponível'} | ${kind ? kinds[kind].label : 'Todas as ocorrências'}${scope.label && ' | ' + scope.label}`,
          columns: [
            { header: 'Código', width: 12 }, { header: 'Produto', width: 48 }, { header: 'Unidade', width: 10 }, { header: 'Ocorrências', width: 60 },
            { header: 'Estoque', width: 14 }, { header: 'Média/dia', width: 12, format: v => rate(v) }, { header: 'Cobertura (dias)', width: 16, format: v => days(v) },
            { header: 'Acaba em', width: 14 }, { header: 'Média corrigida', width: 16, format: v => unitPrice(v) }, { header: 'Preço atual', width: 14, format: v => unitPrice(v) },
            { header: 'Aumento real (%)', width: 16, format: v => percent(v) }, { header: 'ABC', width: 6 }, { header: 'XYZ', width: 6 },
          ],
          rows: rows.map(r => [r.code, r.name, unitLabel(r.unit), r.kinds.map(k => `${kinds[k].label}: ${reason(k, r, today)}`).join('; '), r.stock, r.dailyAverage,
            r.coverage, day(r.ruptureOn, ''), r.price?.average ?? null, r.price?.current ?? null, r.price ? Math.round(r.price.increase * 1000) / 10 : null,
            r.abc ?? '', r.xyz == null ? '' : 'XYZ'[r.xyz]]),
        })} />
      </TableFooter>
    </SectionPanel>
  </div>
}
