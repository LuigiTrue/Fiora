import { useCallback, useState, type ReactNode } from 'react'
import { Tabs } from 'radix-ui'
import {
  Activity, Archive, CalendarClock, CalendarDays, CircleCheck, CircleHelp, CircleSlash, Coins, Database, Gauge, Hourglass, OctagonAlert,
  Clock3, PackageSearch, Receipt, Ruler, SearchX, TriangleAlert, Users, Warehouse,
} from 'lucide-react'
import { readSheet, type ProductSheet, type SheetStatus } from '@/api/products'
import { PageHeader, SectionPanel, StatCard } from '@/components/fiora/shared'
import { Button } from '@/components/ui/button'
import { Card } from '@/components/ui/card'
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle, DialogTrigger } from '@/components/ui/dialog'
import { PageTabList } from '@/components/ui/PageTabList'
import { Classes, Empty, between, day, plural } from '@/features/home-dashboard/parts'
import { days, money, quantity, rate } from '@/lib/format'
import { useServiceRead } from '@/lib/useServiceRead'
import { AlertList } from './Alerts'
import { ConsumptionTab } from './ConsumptionTab'
import { FamilyTab } from './FamilyTab'
import { ProductSearch } from './ProductSearch'
import { ProjectionChart } from './ProjectionChart'
import { PurchasesTab } from './PurchasesTab'
import { SheetSkeleton } from './SheetSkeleton'
import { StockTab } from './StockTab'
import '@/features/home-dashboard/home.css'
import './product.css'

const statuses: Record<SheetStatus, { label: string; tone: 'critical' | 'warning' | 'regular' | 'neutral'; icon: typeof Activity }> = {
  Urgente: { label: 'Urgente', tone: 'critical', icon: OctagonAlert },
  Critico: { label: 'Crítico', tone: 'warning', icon: TriangleAlert },
  Regular: { label: 'Regular', tone: 'regular', icon: CircleCheck },
  Excesso: { label: 'Excesso', tone: 'neutral', icon: Archive },
  SemConsumo: { label: 'Sem consumo', tone: 'neutral', icon: Hourglass },
  SemMovimento: { label: 'Sem estoque e sem consumo', tone: 'neutral', icon: CircleSlash },
  UnidadeDivergente: { label: 'Unidade divergente', tone: 'warning', icon: Ruler },
}

const tabs = [
  { id: 'resumo', label: 'Resumo' },
  { id: 'consumo', label: 'Consumo' },
  { id: 'estoque', label: 'Estoque e lotes' },
  { id: 'compras', label: 'Compras' },
  { id: 'familia', label: 'Família' },
] as const
type Tab = typeof tabs[number]['id']

const stamp = (iso: string | null) => iso
  ? new Date(iso).toLocaleString('pt-BR', { timeZone: 'America/Sao_Paulo', dateStyle: 'short', timeStyle: 'short' }) + ' (Brasília)'
  : null

/** Número e unidade separados para o StatCard ("75" e "AMP"), com a mesma regra de casas da formatação única. */
function split(text: string, unit: string) {
  const suffix = ' ' + unit.trim()
  return unit.trim() && text.endsWith(suffix) ? { value: text.slice(0, -suffix.length), unit: unit.trim() } : { value: text, unit: undefined }
}

/** Mantém a ficha anterior na tela enquanto ela recarrega depois de uma mudança de vínculo (sem piscar o Skeleton). */
function useLatest<T>(value: T | undefined) {
  const [latest, setLatest] = useState<T | undefined>(value)
  if (value !== undefined && value !== latest) setLatest(value)
  return value !== undefined ? value : latest
}

function StatusBadge({ sheet }: { sheet: ProductSheet }) {
  const { label, tone, icon: Icon } = statuses[sheet.status]
  const coverage = sheet.kpis.coverage
  const detail = sheet.status === 'UnidadeDivergente' ? 'consumo fora da unidade do cadastro'
    : coverage != null ? `cobre ${days(coverage)}` : null
  return <span className="pd-status" data-tone={tone}><Icon size={15} aria-hidden="true" />
    <span><strong>{label}</strong>{detail && ' · ' + detail}</span></span>
}

function About({ sheet: { thresholds: t } }: { sheet: ProductSheet }) {
  return <Dialog><DialogTrigger asChild><Button variant="outline" size="sm"><CircleHelp aria-hidden="true" />Como a ficha calcula</Button></DialogTrigger>
    <DialogContent className="hd-about"><DialogHeader><DialogTitle>Como a ficha calcula</DialogTitle>
      <DialogDescription>As mesmas regras do painel do Início, com os filhos somados no mestre.</DialogDescription></DialogHeader>
      <div className="connection-details"><Database size={30} aria-hidden="true" />
        <dl>
          <div><dt>Estoque e cobertura</dt><dd>Estoque total soma os lotes válidos de todos os locais, onde quer que estejam guardados;
            a cobertura divide esse total pela média diária de {Math.round(t.coverageDays / 30)} meses, com dia sem registro contando como zero. Abaixo de {t.criticalDays} dias é crítico;
            abaixo de {t.urgentDays}, urgente. Utilizável é a parte nos estoques do pedido de compras, só para referência.</dd></div>
          <div><dt>Projeção</dt><dd>Simulação dia a dia por {t.horizonDays} dias: o consumo segue a maior média entre 30 e {t.windowDays} dias, os lotes vencem na
            validade e os pedidos no prazo entram na data prevista. Pedido com entrega vencida fica de fora.</dd></div>
          <div><dt>Valor e preço</dt><dd>Valor em estoque usa o último preço de cada produto. O preço médio pondera pela quantidade as notas de 12 meses
            na unidade do cadastro. Em produto de mL, a nota por embalagem (“FR 500ML”) entra convertida pelo volume; sem volume conhecido, fica de fora.</dd></div>
          <div><dt>Família</dt><dd>Filhos confirmados somam no mestre. Lote, validade e reposição continuam no código de cada produto.</dd></div>
        </dl>
        <p>Valor indisponível não é zero: aparece como “Sem preço” ou “Sem registro”.</p>
      </div></DialogContent></Dialog>
}

function Kpis({ sheet }: { sheet: ProductSheet }) {
  const { kpis: k, product: { unit }, thresholds: t, projection, today } = sheet
  const total = split(quantity(k.total, unit), unit)
  const average = split(rate(k.average90, unit), unit)
  const coverage = split(days(k.coverage, 'Sem consumo'), 'dias')
  const coverageTone = sheet.status === 'Urgente' ? 'critical' : sheet.status === 'Critico' ? 'warning' : sheet.status === 'Regular' ? 'regular' : undefined
  const soon = k.ruptureOn != null && between(today, k.ruptureOn) <= 30
  return <div className="stats-grid pd-kpis" role="list" aria-label="Números do produto">
    <div role="listitem"><StatCard icon={Warehouse} title="Estoque total" value={total.value} unit={total.unit}
      description={`${quantity(k.usable, unit)} utilizável nos estoques do pedido`} /></div>
    <div role="listitem"><StatCard icon={Activity} title="Consumo médio por dia" value={k.average90 > 0 ? average.value : 'Sem consumo'} unit={k.average90 > 0 ? average.unit : undefined}
      description={k.monthlyBasis ? 'Pelos 6 meses fechados: pouco consumo diário registrado' : `${t.windowDays} dias · nos últimos 30: ${rate(k.average30, unit)}`} /></div>
    <div role="listitem"><StatCard icon={Gauge} title="Cobertura" value={coverage.value} unit={k.coverage != null ? coverage.unit : undefined} tone={coverageTone}
      description={k.coverage == null ? 'Sem média de consumo para calcular' : `Crítico abaixo de ${t.criticalDays} dias, urgente abaixo de ${t.urgentDays}`} /></div>
    <div role="listitem"><StatCard icon={CalendarClock} title="Ruptura prevista" tone={soon ? 'warning' : undefined}
      value={!projection.available ? 'Sem projeção' : k.ruptureOn ? day(k.ruptureOn) : 'Não acaba'}
      description={!projection.available ? 'Sem consumo compatível para projetar'
        : k.ruptureOn ? `Em ${plural(between(today, k.ruptureOn), 'dia')}, com os pedidos no prazo` : `Nos próximos ${t.horizonDays} dias, com os pedidos no prazo`} /></div>
    <div role="listitem"><StatCard icon={Coins} title="Valor em estoque" value={money(k.value)}
      description={k.partialValue ? 'Parcial: há lote sem preço' : 'Lotes válidos pelo último preço'} /></div>
    <div role="listitem"><StatCard icon={Receipt} title="Último preço de compra" value={k.lastPurchase ? money(k.lastPurchase.unitPrice) : 'Sem compra'}
      unit={k.lastPurchase ? 'por ' + k.lastPurchase.unit : undefined}
      description={k.lastPurchase ? `NF de ${day(k.lastPurchase.on)}${k.lastPurchase.supplier ? ' · ' + k.lastPurchase.supplier : ''}` : 'Nenhuma nota de entrada em 24 meses'} /></div>
  </div>
}

function Rules({ sheet: { rules: r, product } }: { sheet: ProductSheet }) {
  const none = <span className="hd-muted">não definido</span>
  return <dl className="pd-rules" aria-label="Regras do cadastro">
    <div><dt>Estoque padrão</dt><dd>{r.defaultStock ? `${r.defaultStock}${r.defaultStockName ? ' · ' + r.defaultStockName : ''}` : none}</dd></div>
    {r.stocks.length > 1 && <div><dt>Também em</dt><dd>{r.stocks.filter(s => s.code !== r.defaultStock).map(s => s.name ? `${s.code} · ${s.name}` : s.code).join('; ')}</dd></div>}
    <div><dt>Etapa do pedido</dt><dd>{r.section}</dd></div>
    <div><dt>Mínimo</dt><dd>{r.minimum != null ? quantity(r.minimum, product.unit) + (r.minimumStock ? ' no ' + r.minimumStock : '') : none}</dd></div>
    <div><dt>Máximo</dt><dd>{r.maximum != null ? quantity(r.maximum, product.unit) : none}</dd></div>
    <div><dt>Embalagem</dt><dd>{r.pack != null ? quantity(r.pack, product.unit) : none}</dd></div>
    {r.sourceUnit && <div><dt>Conversão do espelho</dt><dd>1 {r.sourceUnit} = {quantity(r.factor, r.targetUnit ?? product.unit)}</dd></div>}
    {r.milliliters != null && <div><dt>Volume</dt><dd>{quantity(r.milliliters, 'mL')}</dd></div>}
    {r.directTo997 && <div><dt>Abastecimento</dt><dd>direto no 997</dd></div>}
  </dl>
}

function Freshness({ sheet: { freshness: f, today } }: { sheet: ProductSheet }) {
  return <ul className="hd-freshness" aria-label="Atualização dos dados">
    <li><CalendarDays size={15} aria-hidden="true" />Espelho de estoque <strong>{stamp(f.mirrorAt) ?? 'indisponível'}</strong></li>
    <li><Activity size={15} aria-hidden="true" />Consumo diário {f.consumptionThrough ? <strong>até {day(f.consumptionThrough)}</strong> : <strong>sem registro</strong>}</li>
    <li><Clock3 size={15} aria-hidden="true" />Calculado em <strong>{day(today)}</strong></li>
  </ul>
}

function Sheet({ sheet, reload, refreshing, failure }: { sheet: ProductSheet; reload: () => void; refreshing: boolean; failure?: string }) {
  const [tab, setTab] = useState<Tab>('resumo')
  const { product, family, highlight } = sheet
  const opened = highlight ? family.members.find(m => m.code === highlight) : undefined
  const children = family.members.length - 1
  function open(next: Tab) {
    setTab(next)
    requestAnimationFrame(() => {
      const list = document.getElementById('pd-tabs')
      list?.scrollIntoView({ behavior: window.matchMedia('(prefers-reduced-motion: reduce)').matches ? 'auto' : 'smooth', block: 'start' })
      list?.querySelector<HTMLElement>('[role=tab][data-state=active]')?.focus({ preventScroll: true })
    })
  }
  return <div className="pd-page" aria-busy={refreshing || undefined}>
    <div className="pd-top"><ProductSearch /></div>
    <PageHeader eyebrow="FICHA DO PRODUTO" title={product.name} description={`Código ${product.code} · ${product.unit} · ${product.category}`}>
      <About sheet={sheet} />
    </PageHeader>
    <div className="pd-identity">
      <StatusBadge sheet={sheet} />
      <span className="pd-chip"><span>ABC/XYZ</span><Classes abc={sheet.product.abc} xyz={sheet.product.xyz} /></span>
      <button type="button" className="pd-chip pd-chip-button" onClick={() => open('familia')}>
        <Users size={14} aria-hidden="true" />{children > 0 ? `Família com ${plural(children, 'filho')}` : 'Sem filhos vinculados'}
        {family.suggestions.length > 0 && <span className="pd-chip-count">{plural(family.suggestions.length, 'sugestão', 'sugestões')}</span>}
      </button>
      {!product.active && <span className="stk-tag">Inativo</span>}
    </div>
    <Freshness sheet={sheet} />
    {opened && <p className="hd-notice pd-opened-notice" role="status"><Users size={16} aria-hidden="true" />
      <span>Você abriu <strong>{opened.code} · {opened.name}</strong>, filho deste mestre. A ficha mostra a família somada; o código aberto fica destacado na aba Família.</span>
      <Button variant="outline" size="sm" onClick={() => open('familia')}>Ver família</Button></p>}
    {failure && <p className="hd-notice" role="alert"><TriangleAlert size={16} aria-hidden="true" />
      <span>A ficha não atualizou: {failure} Os números abaixo são da última leitura.</span>
      <Button variant="outline" size="sm" onClick={reload}>Tentar de novo</Button></p>}
    <Kpis sheet={sheet} />
    <Rules sheet={sheet} />
    <Tabs.Root className="pd-tabs" value={tab} onValueChange={value => setTab(value as Tab)}>
      <div id="pd-tabs"><PageTabList label="Seções da ficha do produto" tabs={tabs} /></div>
      <Tabs.Content value="resumo" className="pd-stack">
        <SectionPanel className="hd-block" title="O que pede atenção" description="Do mais grave ao informativo: estoque, entregas e lugar primeiro; qualidade dos dados por último.">
          <div className="pd-panel-body"><AlertList sheet={sheet} onFamily={() => open('familia')} /></div>
        </SectionPanel>
        <SectionPanel className="hd-block" title={`Estoque projetado em ${Math.round(sheet.thresholds.horizonDays / 30)} meses`}
          description="Saldo no fim de cada dia em todos os locais: consumo médio, lotes vencendo na validade e pedidos no prazo entrando na data prevista.">
          <div className="hd-chart">{sheet.projection.available && sheet.projection.points.length
            ? <ProjectionChart projection={sheet.projection} unit={product.unit} criticalDays={sheet.thresholds.criticalDays} />
            : <Empty icon={CalendarClock} title="Sem projeção para este produto">
              {sheet.status === 'UnidadeDivergente' ? 'A unidade do relatório de consumo difere do cadastro. A projeção volta quando a unidade bater.'
                : 'Sem consumo registrado: não há o que projetar.'}</Empty>}</div>
        </SectionPanel>
      </Tabs.Content>
      <Tabs.Content value="consumo"><ConsumptionTab sheet={sheet} /></Tabs.Content>
      <Tabs.Content value="estoque"><StockTab sheet={sheet} /></Tabs.Content>
      <Tabs.Content value="compras"><PurchasesTab sheet={sheet} /></Tabs.Content>
      <Tabs.Content value="familia"><FamilyTab sheet={sheet} reload={reload} /></Tabs.Content>
    </Tabs.Root>
    <p className="hd-caption hd-footnote">Calculado em {day(sheet.today)}. Produtos filhos entram somados no produto mestre.</p>
    {refreshing && <span className="sr-only" role="status">Atualizando a ficha…</span>}
  </div>
}

function Landing() {
  return <div className="pd-page">
    <PageHeader eyebrow="ESTOQUE" title="Ficha do produto" description="Estoque, consumo, projeção, compras e família de um produto numa tela só." />
    <Card className="section-panel pd-landing">
      <PackageSearch size={28} aria-hidden="true" />
      <div>
        <h2>Qual produto você quer ver?</h2>
        <p>Busque pelo código, com ou sem zeros à esquerda, ou por palavras do nome. Nas outras telas, o nome do produto também abre a ficha.</p>
        <ProductSearch autoFocus />
      </div>
    </Card>
  </div>
}

function Problem({ code, title, children, retry }: { code: string; title: string; children: ReactNode; retry?: () => void }) {
  return <div className="pd-page">
    <div className="pd-top"><ProductSearch /></div>
    <PageHeader eyebrow="FICHA DO PRODUTO" title={`Código ${code}`} />
    <Card className="section-panel hd-error"><div className="section-heading"><div><h2>{title}</h2>{children}</div>
      {retry && <Button variant="outline" onClick={retry}>Tentar de novo</Button>}</div></Card>
  </div>
}

function Loaded({ code }: { code: string }) {
  const read = useCallback((signal: AbortSignal) => readSheet(code, signal), [code])
  const { data, loading, error, retry } = useServiceRead(read)
  const sheet = useLatest(data)
  // Mensagem do servidor em português aparece; erro técnico do navegador ("Failed to fetch") vira instrução.
  const detail = error && !/fetch|network|abort/i.test(error) ? error : 'Confere a conexão e tenta de novo em alguns segundos.'
  if (sheet === undefined) return error
    ? <Problem code={code} title="A ficha não carregou" retry={retry}><p role="alert">Aiiiim luiginho… {detail}</p></Problem>
    : <SheetSkeleton />
  if (sheet === null) return <Problem code={code} title="Produto não encontrado">
    <p role="alert">Nenhum produto com o código {code} no cadastro. Confira os zeros à esquerda ou busque pelo nome no campo acima.</p>
    <span className="pd-notfound"><SearchX size={16} aria-hidden="true" />O código pode ter mudado na última importação do cadastro.</span></Problem>
  return <Sheet sheet={sheet} reload={retry} refreshing={loading} failure={error ? detail : undefined} />
}

/** Ficha do produto: o código abre o mestre da família; sem código, só a busca. */
export default function ProductSheetPage({ code }: { code: string }) {
  return code ? <Loaded code={code} /> : <Landing />
}
