import { useMemo, useState, type ReactNode } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { ArrowRight, CalendarCheck, CalendarClock, PackageCheck, ShieldCheck } from 'lucide-react'
import type { HomePanel } from '@/api/dashboard'
import { useAccess } from '@/auth/SessionProvider'
import { SectionPanel } from '@/components/fiora/shared'
import { BarList, type Bar } from '@/components/shared/BarList'
import { Quantity } from '@/components/shared/Quantity'
import { ItemName, Table } from '@/features/stock/presentation'
import { count, days, money, moneyCompact, quantity } from '@/lib/format'
import { withScope } from '@/lib/productScope'
import { useProductScope } from '@/lib/useProductScope'
import { stockItemsPath } from '@/modules'
import { typeName } from './criticalReport'
import { day, Empty, Ends, EssentialNote, OpenOrders, plural, ScopedEmpty, shortDay, Usage } from './parts'
import { useScopedPanel } from './scope'

// Prévia de cada assunto do painel: poucas linhas, um gráfico que filtra e o caminho para a tela completa.
const ROWS = 8, BARS = 10

export const homeTabs = [
  { id: 'criticos', label: 'Críticos' }, { id: 'ruptura', label: 'Podem faltar' },
  { id: 'parados', label: 'Parados' }, { id: 'transferencias', label: 'Lugar errado' },
] as const
export type HomeTab = (typeof homeTabs)[number]['id']

/** A tela de destino abre com o mesmo tipo e a mesma espécie. */
function SeeAll({ to, where }: { to: string; where: string }) {
  const [params] = useSearchParams()
  if (!useAccess().opens(to)) return null
  return <Link className="text-link hd-see-all" to={withScope(to, params)}>Ver tudo<span className="sr-only"> em {where}</span><ArrowRight size={14} aria-hidden="true" /></Link>
}

/** Quanto da lista está na prévia, com o filtro do gráfico escrito e fácil de tirar. */
function Shown({ total, noun, filter, clear }: { total: number; noun: [string, string]; filter?: string | null; clear?: () => void }) {
  return <div className="hd-footer"><span role="status">{total > ROWS ? `${ROWS} de ${plural(total, noun[0], noun[1])}` : plural(total, noun[0], noun[1])}</span>
    {filter && <p className="hd-chip">{filter}<button type="button" className="stk-disclosure" onClick={clear}>Tirar filtro</button></p>}</div>
}

/** Conta as linhas de cada grupo, do maior para o menor, para o gráfico que filtra a lista ao lado. */
function groupBars<T>(rows: T[], group: (row: T) => string, noun: [string, string]): Bar[] {
  const totals = new Map<string, number>()
  for (const row of rows) totals.set(group(row), (totals.get(group(row)) ?? 0) + 1)
  return [...totals].sort((a, b) => b[1] - a[1] || a[0].localeCompare(b[0], 'pt-BR')).map(([key, value]) => ({
    key, label: <span title={key}>{key}</span>, value, display: count(value), description: `${key}: ${plural(value, noun[0], noun[1])}. Filtrar a lista.`,
  }))
}

function Filter({ title, label, className, bars, selected, onSelect }: {
  title: string; label: string; className?: string; bars: Bar[]; selected: string | null; onSelect: (key: string | null) => void
}) {
  return <SectionPanel className="hd-block" title={title}>
    <div className="hd-chart"><BarList className={className ?? 'hd-group-bars'} label={label} bars={bars} selected={selected} onSelect={onSelect} /></div>
  </SectionPanel>
}

const Split = ({ children }: { children: ReactNode }) => <div className="hd-split">{children}</div>

function Critical({ panel: { critical, rules } }: { panel: HomePanel }) {
  const scoped = useProductScope().active
  const [group, setGroup] = useState<string | null>(null)
  const bars = useMemo(() => groupBars(critical, typeName, ['produto', 'produtos']), [critical])
  // A ordem vem do servidor: criticidade Z primeiro, depois o que acaba antes.
  const rows = critical.filter(r => !group || typeName(r) === group)
  const all = <SeeAll to="/StockAnalysis?aba=criticos" where="Análise de estoque" />
  if (!critical.length) return <SectionPanel id="criticos" className="hd-block" title="Produtos com estoque crítico" action={all}>
    {scoped ? <ScopedEmpty /> : <Empty icon={ShieldCheck} title={`Nada acaba nos próximos ${rules.criticalDays} dias`}>
      Nenhum produto de uso recorrente nesse prazo, e nenhum dos que não podem faltar zerado ou abaixo do mínimo.</Empty>}</SectionPanel>
  return <Split>
    <SectionPanel id="criticos" className="hd-block" title="Produtos com estoque crítico" action={all}>
      <Table title="Produtos críticos" numeric={[1]} columns={['Produto', 'Estoque', 'Consumo', 'Quando acaba']}>
        {rows.slice(0, ROWS).map(r => <tr key={r.itemId}>
          <th scope="row"><ItemName name={r.name} code={r.code} /><EssentialNote row={r} /></th>
          <td className="numeric" data-label="Estoque"><Quantity value={r.stock} unit={r.unit} /></td>
          <td data-label="Consumo"><Usage row={r} brief /></td>
          <td data-label="Quando acaba"><Ends row={r} /></td>
        </tr>)}
      </Table>
      <Shown total={rows.length} noun={['produto', 'produtos']} filter={group} clear={() => setGroup(null)} />
    </SectionPanel>
    <Filter title="Por tipo" label="Produtos críticos por tipo. Escolha um para filtrar a lista." bars={bars} selected={group} onSelect={setGroup} />
  </Split>
}

function Rupture({ panel: { rupture, ruptureWindows: windows, rules } }: { panel: HomePanel }) {
  const scoped = useProductScope().active
  const [month, setMonth] = useState<string | null>(null)
  const months = Math.round(rules.horizonDays / 30)
  // A ordem vem do servidor: ruptura mais próxima primeiro.
  const rows = rupture.filter(r => !month || String(r.month) === month)
  const title = `Podem faltar em ${months} meses`
  const all = <SeeAll to={stockItemsPath + '?situacao=Ruptura&ordem=Ruptura'} where="Itens em estoque" />
  if (!rupture.length) return <SectionPanel id="ruptura" className="hd-block" title={title} action={all}>
    {scoped ? <ScopedEmpty /> : <Empty icon={CalendarCheck} title={`Nenhuma ruptura prevista em ${months} meses`}>
      Com o consumo atual e os pedidos no prazo, nenhum produto fora dos críticos fica sem estoque em {rules.horizonDays} dias.</Empty>}</SectionPanel>
  return <Split>
    <SectionPanel id="ruptura" className="hd-block" title={title} action={all}>
      <Table title={`Produtos com ruptura prevista em ${months} meses`} numeric={[1]} columns={['Produto', 'Estoque', 'Ruptura prevista', 'Pedido em aberto']}>
        {rows.slice(0, ROWS).map(r => <tr key={r.itemId}>
          <th scope="row"><ItemName name={r.name} code={r.code} /></th>
          <td className="numeric" data-label="Estoque"><Quantity value={r.stock} unit={r.unit} /></td>
          <td data-label="Ruptura prevista"><span className="hd-cell">{day(r.ruptureOn)}<small>em {plural(r.days, 'dia')}</small></span></td>
          <td data-label="Pedido em aberto"><OpenOrders incoming={r.incoming} late={r.lateQuantity} unit={r.unit} /></td>
        </tr>)}
      </Table>
      <Shown total={rows.length} noun={['produto', 'produtos']} filter={month && `Mês ${month}`} clear={() => setMonth(null)} />
    </SectionPanel>
    <Filter title="Por mês da ruptura" label="Produtos com ruptura prevista por mês. Escolha um mês para filtrar a lista." className="hd-rupture-bars"
      selected={month} onSelect={setMonth} bars={windows.map(w => ({
        key: String(w.month), label: `Mês ${w.month}`, detail: `${shortDay(w.from)} a ${shortDay(w.to)}`, value: w.products, display: count(w.products),
        description: `Mês ${w.month}, de ${day(w.from)} a ${day(w.to)}: ${plural(w.products, 'produto')}. Filtrar a lista.`,
      }))} />
  </Split>
}

function Idle({ panel: { slow, rules } }: { panel: HomePanel }) {
  const scoped = useProductScope().active
  // A ordem vem do servidor: maior valor parado primeiro; sem preço no fim, por saldo.
  const top = slow.filter(r => r.value != null && r.value > 0).slice(0, BARS)
  const expiring = useMemo(() => slow.filter(r => r.expiringQuantity > 0).sort((a, b) => (a.nextExpiry ?? '').localeCompare(b.nextExpiry ?? '')), [slow])
  const all = <SeeAll to={stockItemsPath + '?situacao=Parado&ordem=Valor%3Adesc'} where="Itens em estoque" />
  if (!slow.length) return <SectionPanel id="parados" className="hd-block" title="Maior valor parado" action={all}>
    {scoped ? <ScopedEmpty /> : <Empty icon={PackageCheck} title="Nenhum produto parado">Tudo que tem saldo teve consumo em {rules.slowWindowDays} dias e cobre até {rules.slowCoverageDays} dias.</Empty>}</SectionPanel>
  return <Split>
    <SectionPanel id="parados" className="hd-block" title="Maior valor parado" action={all}>
      {top.length ? <div className="hd-chart"><BarList className="hd-top-bars" label={`Maior valor parado, até ${BARS} produtos`} bars={top.map(r => ({
        key: String(r.itemId), label: <ItemName name={r.name} code={r.code} />, value: r.value ?? 0, display: moneyCompact(r.value),
        detail: `${quantity(r.stock, r.unit)} · ${r.coverage == null ? 'sem consumo' : days(r.coverage) + ' de cobertura'}`, description: `${r.name}: ${money(r.value)}`,
      }))} /></div> : <p className="hd-filtered">Nenhum dos {plural(slow.length, 'produto parado', 'produtos parados')} tem preço registrado.</p>}
    </SectionPanel>
    <SectionPanel className="hd-block" title={`Parados que vencem em ${rules.expiryDays} dias`}>
      {expiring.length ? <><Table title={`Produtos parados que vencem em ${rules.expiryDays} dias`} columns={['Produto', 'Vence']}>
        {expiring.slice(0, ROWS).map(r => <tr key={r.itemId}>
          <th scope="row"><ItemName name={r.name} code={r.code} /></th>
          <td data-label="Vence"><span className="hd-cell"><span className="hd-expiry"><CalendarClock size={13} aria-hidden="true" />{day(r.nextExpiry)}</span>
            <small><Quantity value={r.expiringQuantity} unit={r.unit} />{r.expiringValue != null && ' · ' + money(r.expiringValue)}</small></span></td>
        </tr>)}
      </Table><Shown total={expiring.length} noun={['produto', 'produtos']} /></>
        : <p className="hd-filtered">Nenhum produto parado vence nesse prazo.</p>}
    </SectionPanel>
  </Split>
}

function Misplaced({ panel: { transfers, freshness } }: { panel: HomePanel }) {
  const scoped = useProductScope().active
  const { can } = useAccess()
  const [rule, setRule] = useState<string | null>(null)
  const bars = useMemo(() => groupBars(transfers, t => t.rule, ['sugestão', 'sugestões']), [transfers])
  const rows = transfers.filter(t => !rule || t.rule === rule)
  const all = <SeeAll to="/StockAnalysis?aba=transferencias" where="Análise de estoque" />
  const note = !freshness.sectorTo && <p className="hd-filtered">Sem o consumo por setor, a regra de consumo concentrado fica de fora. {can('ImportsEdit') && <Link to="/DataUpdates">Importar relatório</Link>}</p>
  if (!transfers.length) return <SectionPanel id="transferencias" className="hd-block" title="Fora do estoque indicado" action={all}>
    {scoped ? <ScopedEmpty /> : <Empty icon={PackageCheck} title="Tudo guardado no lugar certo">Sem novidade por aqui: nenhum saldo fora do estoque indicado.</Empty>}{note}</SectionPanel>
  return <Split>
    <SectionPanel id="transferencias" className="hd-block" title="Fora do estoque indicado" action={all}>
      <Table title="Sugestões de transferência" numeric={[1]} columns={['Produto', 'Quantidade', 'Onde está', 'Destino sugerido']}>
        {rows.slice(0, ROWS).map(t => <tr key={t.itemId + '-' + t.fromCode}>
          <th scope="row"><ItemName name={t.name} code={t.code} /></th>
          <td className="numeric" data-label="Quantidade"><Quantity value={t.quantity} unit={t.unit} /></td>
          <td data-label="Onde está"><span className="hd-cell">{t.fromCode}<small>{t.fromName}</small></span></td>
          <td data-label="Destino sugerido"><span className="hd-destination"><ArrowRight size={14} aria-hidden="true" /><span className="hd-cell">{t.toCode}<small>{t.toName}</small></span></span></td>
        </tr>)}
      </Table>
      <Shown total={rows.length} noun={['sugestão', 'sugestões']} filter={rule} clear={() => setRule(null)} />
      {note}
    </SectionPanel>
    <Filter title="Por motivo" label="Sugestões por motivo. Escolha um para filtrar a lista." bars={bars} selected={rule} onSelect={setRule} />
  </Split>
}

export function HomeTabContent({ tab, panel: all }: { tab: HomeTab; panel: HomePanel }) {
  const { key } = useProductScope()
  const panel = useScopedPanel(all)
  // Com outro tipo ou espécie, o filtro escolhido no gráfico pode não existir mais: a aba recomeça.
  return tab === 'criticos' ? <Critical key={key} panel={panel} /> : tab === 'ruptura' ? <Rupture key={key} panel={panel} />
    : tab === 'parados' ? <Idle key={key} panel={panel} /> : <Misplaced key={key} panel={panel} />
}
