import { useEffect, useRef, useState } from 'react'
import { useSearchParams, Link } from 'react-router-dom'
import { Tabs } from 'radix-ui'
import { Activity, ArrowLeftRight, ArrowUpRight, Building2, CalendarClock, CalendarDays, CircleHelp, Database, Hourglass, PackageX, TriangleAlert, Warehouse } from 'lucide-react'
import { readPanel, type HomePanel } from '@/api/dashboard'
import { useAccess } from '@/auth/SessionProvider'
import { AccessLink } from '@/components/shared/AccessLink'
import { ProductScope } from '@/components/shared/ProductScope'
import { PageBanner } from '@/components/fiora/page-banner'
import { PageHeader, StatCard } from '@/components/fiora/shared'
import { Button } from '@/components/ui/button'
import { Card } from '@/components/ui/card'
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle, DialogTrigger } from '@/components/ui/dialog'
import { PageTabList } from '@/components/ui/PageTabList'
import { Skeleton } from '@/components/ui/skeleton'
import { period } from '@/features/stock/presentation'
import { count, moneyCompact, percent, stamp, money } from '@/lib/format'
import { useServiceRead } from '@/lib/useServiceRead'
import { keepScope, withScope } from '@/lib/productScope'
import { homePage, stockItemsPath } from '@/modules'
import { AreaCards } from './AreaCards'
import { CardsSkeleton, TabSkeleton } from './HomeSkeleton'
import { HomeTabContent, homeTabs, type HomeTab } from './HomeTabs'
import { day, plural } from './parts'

export function HomeHeader({ panel }: { panel?: HomePanel }) {
  return <PageHeader eyebrow={homePage.eyebrow} title="Visão geral" description={homePage.description}>
    {panel && <About panel={panel} />}
  </PageHeader>
}

function HomeBanner() {
  const { can } = useAccess()
  return <PageBanner icon={Warehouse} context="Gestão hospitalar integrada" title={<>O cuidado começa<br />no abastecimento.</>}
    description={<>Conecte estoque, compras e documentos.<br />Acompanhe toda a jornada dos seus suprimentos.</>} index="01 / FLUXO DE SUPRIMENTOS">
    {can('StockView') && <Button asChild><Link to={stockItemsPath}>Explorar estoque <ArrowUpRight aria-hidden="true" /></Link></Button>}
  </PageBanner>
}

function About({ panel: { rules } }: { panel: HomePanel }) {
  const share = percent(rules.concentration, { fraction: true }), months = Math.round(rules.coverageDays / 30)
  return <Dialog><DialogTrigger asChild><Button variant="outline" size="sm"><CircleHelp aria-hidden="true" />Sobre os dados</Button></DialogTrigger>
    <DialogContent className="hd-about"><DialogHeader><DialogTitle>Como o painel calcula</DialogTitle>
      <DialogDescription>Tudo sai do servidor, com os filhos somados no produto mestre.</DialogDescription></DialogHeader>
      <div className="connection-details"><Database size={30} aria-hidden="true" />
        <dl>
          <div><dt>Compras, notas e reposição</dt><dd>SCs dos últimos 3 meses com saldo a receber; notas na lista do Trello com algo faltando; produtos do 997 e do 998
            críticos ou sem saldo. Cada cartão abre a tela com os detalhes.</dd></div>
          <div><dt>Produtos com estoque crítico</dt><dd>Uso recorrente (saiu em pelo menos {rules.recurringWeeks} das últimas {Math.ceil(rules.windowDays / 7)} semanas) com cobertura
            abaixo de {rules.criticalDays} dias: estoque (lotes válidos em todos os locais) dividido pela maior média diária entre 30 dias e {months} meses; dia sem registro conta como
            zero. Abaixo de {rules.urgentDays} dias é urgente. Produto zerado só entra se saiu nos últimos {months} meses, com a média até a última saída. SC não entra na conta. Com menos de 30 dias de
            consumo diário, valem os 3 últimos meses fechados.</dd></div>
          <div><dt>Uso esporádico</dt><dd>Fica em Sob demanda, fora da contagem. Só é crítico o que não pode faltar (criticidade Z, item de carrinho ou maleta, ou com mínimo no
            cadastro), quando zera ou fica abaixo do mínimo, mesmo sem saída recente.</dd></div>
          <div><dt>O que pode faltar em {Math.round(rules.horizonDays / 30)} meses</dt><dd>Simulação dia a dia por {rules.horizonDays} dias: lotes vencem na validade,
            pedidos entram na data prevista e o consumo segue a maior média entre 30 e {rules.windowDays} dias de cada produto. Pedido com entrega vencida e produto de uso esporádico não entram.</dd></div>
          <div><dt>O que está parado</dt><dd>Saldo de lotes válidos em todos os locais com cobertura acima de {rules.slowCoverageDays} dias ou sem consumo
            em {rules.slowWindowDays} dias, pelo último preço de cada produto. O alerta de validade olha os próximos {rules.expiryDays} dias.</dd></div>
          <div><dt>O que está no lugar errado</dt><dd>Controlados e itens de abastecimento direto vão para o 997; quando um setor responde por {share} ou mais
            do consumo de 6 meses, o saldo vai para o estoque dele; hemodiálise, CME e nutrição enteral vão para o estoque do setor.</dd></div>
        </dl>
        <p>Valor indisponível não é zero: aparece como “Sem preço” ou “Sem registro”.</p>
      </div></DialogContent></Dialog>
}

function Freshness({ panel: { freshness: f, rules, kpis } }: { panel: HomePanel }) {
  const sectors = f.sectorFrom && f.sectorTo ? `${period(f.sectorFrom)} a ${period(f.sectorTo)}` : null
  return <>
    <ul className="hd-freshness" aria-label="Atualização dos dados">
      <li><CalendarDays size={15} aria-hidden="true" /><AccessLink to="/DataUpdates">Espelho de estoque</AccessLink> <strong>{stamp(f.mirrorAt, 'indisponível')}</strong></li>
      <li><Activity size={15} aria-hidden="true" />Consumo diário {f.consumptionThrough
        ? <><strong>até {day(f.consumptionThrough)}</strong><span>· {f.coveredDays} de {rules.windowDays} dias com registro</span></>
        : <strong>sem registro</strong>}</li>
      <li><Building2 size={15} aria-hidden="true" />Consumo por setor <strong>{sectors ?? 'não importado'}</strong></li>
    </ul>
    {(f.monthlyBasis || f.unitMismatch > 0 || kpis.shared > 0) && <div className="hd-notices">
      {f.monthlyBasis && <p className="hd-notice"><TriangleAlert size={16} aria-hidden="true" />
        <span>Menos de 30 dias de consumo diário nos últimos {rules.windowDays}: as médias usam os 3 últimos meses fechados.</span></p>}
      {f.unitMismatch > 0 && <p className="hd-notice"><TriangleAlert size={16} aria-hidden="true" />
        <span>{plural(f.unitMismatch, 'produto ficou', 'produtos ficaram')} fora de críticos e ruptura porque a unidade do relatório de consumo difere do cadastro. Confira a unidade na Atualização de dados.</span></p>}
      {kpis.shared > 0 && <p className="hd-notice"><TriangleAlert size={16} aria-hidden="true" />
        <span>{plural(kpis.shared, 'produto também está', 'produtos também estão')} em estoque que você não vê. O saldo mostrado é parcial, então {kpis.shared === 1 ? 'ele fica' : 'eles ficam'} fora de críticos, ruptura e parados.</span></p>}
    </div>}
  </>
}

const tabHref = (tab: HomeTab) => tab === 'criticos' ? homePage.path : `${homePage.path}?aba=${tab}`

/** Cada cartão abre a aba que detalha o número. */
function Kpis({ panel: { kpis, rules, ruptureWindows }, open }: { panel: HomePanel; open: (tab: HomeTab) => void }) {
  const [params] = useSearchParams()
  const soon = ruptureWindows.find(w => w.month === 1)?.products ?? 0
  const months = Math.round(rules.horizonDays / 30)
  return <nav className="stats-grid hd-kpis" aria-label="Estoque">
    <StatCard href={withScope(tabHref('criticos'), params)} onNavigate={() => open('criticos')} icon={PackageX} title="Estoque crítico" value={count(kpis.critical)}
      unit={kpis.critical === 1 ? 'produto' : 'produtos'} tone={kpis.urgent > 0 ? 'critical' : kpis.critical > 0 ? 'warning' : 'regular'}
      description={kpis.urgent > 0 ? `${plural(kpis.urgent, 'urgente')}, com menos de ${rules.urgentDays} dias` : kpis.critical ? `Nenhum com menos de ${rules.urgentDays} dias` : 'Sem produto crítico'} />
    <StatCard href={withScope(tabHref('ruptura'), params)} onNavigate={() => open('ruptura')} icon={CalendarClock} title={`Podem faltar em ${months} meses`} value={count(kpis.rupture)}
      unit={kpis.rupture === 1 ? 'produto' : 'produtos'} tone={soon > 0 ? 'warning' : undefined}
      description={soon > 0 ? `${count(soon)} já no primeiro mês` : 'Nenhum no primeiro mês'} />
    <StatCard href={withScope(tabHref('parados'), params)} onNavigate={() => open('parados')} icon={Hourglass} title="Parado em baixo giro" value={moneyCompact(kpis.idleValue, kpis.idleItems ? 'Sem preço' : 'R$ 0,00')} exact={money(kpis.idleValue)}
      description={kpis.idleItems ? `${plural(kpis.idleItems, 'produto')}${kpis.idleUnpriced ? ` · ${count(kpis.idleUnpriced)} sem preço` : ''}` : 'Nenhum produto parado'} />
    <StatCard href={withScope(tabHref('transferencias'), params)} onNavigate={() => open('transferencias')} icon={ArrowLeftRight} title="Transferências sugeridas" value={count(kpis.transfers)}
      unit={kpis.transfers === 1 ? 'sugestão' : 'sugestões'}
      description={kpis.transferProducts ? `${plural(kpis.transferProducts, 'produto')} fora do estoque indicado` : 'Tudo no estoque indicado'} />
  </nav>
}

function StampSkeleton() {
  return <div className="hd-freshness" aria-hidden="true"><Skeleton className="hd-sk-stamp" /><Skeleton className="hd-sk-stamp" /><Skeleton className="hd-sk-stamp" /></div>
}

export function HomeDashboard() {
  const { data, loading, error, retry } = useServiceRead(readPanel)
  const [params, setParams] = useSearchParams()
  const tab = homeTabs.find(t => t.id === params.get('aba'))?.id ?? homeTabs[0].id
  // Vindo de um cartão, a página desce até a aba e o foco vai para o título dela, sem animar quando o sistema pede menos movimento.
  const target = useRef<HomeTab | null>(null)
  const [asked, setAsked] = useState(0)
  useEffect(() => {
    if (target.current !== tab) return
    target.current = null
    const calm = window.matchMedia('(prefers-reduced-motion: reduce)').matches
    // O conteúdo da aba entra na página logo depois da troca: espera o próximo quadro para achar o título.
    requestAnimationFrame(() => {
      document.getElementById('hd-tabs')?.scrollIntoView({ behavior: calm ? 'auto' : 'smooth', block: 'start' })
      document.getElementById(tab + '-title')?.focus({ preventScroll: true })
    })
  }, [tab, asked])
  const open = (next: HomeTab) => { target.current = next; setAsked(n => n + 1) }
  const choose = (next: string) => setParams(keepScope(params, next === homeTabs[0].id ? {} : { aba: next }), { replace: true })
  // Mensagem do servidor em português aparece; erro técnico do navegador ("Failed to fetch") vira instrução.
  const detail = error && !/fetch|network|abort/i.test(error) ? error : 'Confere a conexão e tenta de novo em alguns segundos.'
  const failed = !loading && (error || !data)
  return <><HomeHeader panel={data} /><HomeBanner />
    <div className="hd-page" aria-busy={loading || undefined}>
      <span className="sr-only" role="status">{loading ? 'Juntando as planilhas soltas…' : data ? 'Painel carregado.' : ''}</span>
      {loading ? <><StampSkeleton /><CardsSkeleton /></> : data && <><Freshness panel={data} /><Kpis panel={data} open={open} /></>}
      <AreaCards />
      {failed ? <Card className="section-panel hd-error"><div className="section-heading"><div>
        <h2>O painel de estoque não carregou</h2>
        <p role="alert">Aiiiim luiginho… {detail}</p></div>
        <Button variant="outline" onClick={retry}>Tentar de novo</Button></div></Card>
        : <ProductScope note="Vale para as listas abaixo. Os indicadores do alto continuam com todos os produtos.">
          <Tabs.Root id="hd-tabs" className="hd-tabs" value={tab} onValueChange={choose}>
            <PageTabList label="Assuntos do estoque" tabs={homeTabs} />
            {homeTabs.map(t => <Tabs.Content key={t.id} value={t.id}>{data ? <HomeTabContent tab={t.id} panel={data} /> : <TabSkeleton />}</Tabs.Content>)}
          </Tabs.Root></ProductScope>}
    </div></>
}
