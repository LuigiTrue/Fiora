import type { MouseEvent } from 'react'
import { Activity, ArrowLeftRight, Building2, CalendarClock, CalendarDays, CircleHelp, Database, Hourglass, PackageX, TriangleAlert } from 'lucide-react'
import { readPanel, type HomePanel } from '@/api/dashboard'
import { PageHeader, StatCard } from '@/components/fiora/shared'
import { Button } from '@/components/ui/button'
import { Card } from '@/components/ui/card'
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle, DialogTrigger } from '@/components/ui/dialog'
import { Skeleton } from '@/components/ui/skeleton'
import { period } from '@/features/stock/presentation'
import { count, moneyCompact, percent } from '@/lib/format'
import { useServiceRead } from '@/lib/useServiceRead'
import { CriticalBlock } from './CriticalBlock'
import { day, plural } from './parts'
import { RuptureBlock } from './RuptureBlock'
import { SlowBlock } from './SlowBlock'
import { TransferBlock } from './TransferBlock'

const stamp = (iso: string | null) => iso
  ? new Date(iso).toLocaleString('pt-BR', { timeZone: 'America/Sao_Paulo', dateStyle: 'short', timeStyle: 'short' }) + ' (Brasília)'
  : null

/** O atalho do KPI rola até o bloco e leva o foco ao título, sem animar quando o sistema pede menos movimento. */
function jump(event: MouseEvent<HTMLAnchorElement>) {
  const target = document.getElementById(event.currentTarget.hash.slice(1))
  if (!target) return
  event.preventDefault()
  const calm = window.matchMedia('(prefers-reduced-motion: reduce)').matches
  target.scrollIntoView({ behavior: calm ? 'auto' : 'smooth', block: 'start' })
  document.getElementById(target.id + '-title')?.focus({ preventScroll: true })
}

export function HomeHeader({ panel }: { panel?: HomePanel }) {
  return <PageHeader eyebrow="ALMOXARIFADO" title="Visão geral" description="O que acaba, o que pode faltar, o que está parado e o que está guardado no lugar errado.">
    {panel && <About panel={panel} />}
  </PageHeader>
}

function About({ panel: { rules } }: { panel: HomePanel }) {
  const share = percent(rules.concentration, { fraction: true })
  return <Dialog><DialogTrigger asChild><Button variant="outline" size="sm"><CircleHelp aria-hidden="true" />Sobre os dados</Button></DialogTrigger>
    <DialogContent className="hd-about"><DialogHeader><DialogTitle>Como o painel calcula</DialogTitle>
      <DialogDescription>Tudo sai do servidor, com os filhos somados no produto mestre.</DialogDescription></DialogHeader>
      <div className="connection-details"><Database size={30} aria-hidden="true" />
        <dl>
          <div><dt>Produtos com estoque crítico</dt><dd>Cobertura abaixo de {rules.criticalDays} dias: estoque (lotes válidos em todos os locais) dividido pela média
            diária de {Math.round(rules.coverageDays / 30)} meses; dia sem registro conta como zero. Produto sem estoque e com consumo nesse período também entra. Com menos de 30 dias de consumo diário, a média usa os últimos 6 meses fechados.
            Abaixo de {rules.urgentDays} dias é urgente.</dd></div>
          <div><dt>O que pode faltar em {Math.round(rules.horizonDays / 30)} meses</dt><dd>Simulação dia a dia por {rules.horizonDays} dias: lotes vencem na validade,
            pedidos entram na data prevista e o consumo segue a maior média entre 30 e {rules.windowDays} dias (sem consumo nesse prazo, a de {Math.round(rules.coverageDays / 30)} meses). Pedido com entrega vencida não entra.</dd></div>
          <div><dt>O que está parado</dt><dd>Saldo de lotes válidos em todos os locais com cobertura acima de {rules.slowCoverageDays} dias ou sem consumo
            em {rules.slowWindowDays} dias, pelo último preço de cada produto. O alerta de validade olha os próximos {rules.expiryDays} dias.</dd></div>
          <div><dt>O que está no lugar errado</dt><dd>Controlados e itens de abastecimento direto vão para o 997; quando um setor responde por {share} ou mais
            do consumo de 6 meses, o saldo vai para o estoque dele; hemodiálise, CME e nutrição enteral vão para o estoque do setor.</dd></div>
        </dl>
        <p>Valor indisponível não é zero: aparece como “Sem preço” ou “Sem registro”.</p>
      </div></DialogContent></Dialog>
}

function Freshness({ panel: { freshness: f, rules } }: { panel: HomePanel }) {
  const sectors = f.sectorFrom && f.sectorTo ? `${period(f.sectorFrom)} a ${period(f.sectorTo)}` : null
  return <>
    <ul className="hd-freshness" aria-label="Atualização dos dados">
      <li><CalendarDays size={15} aria-hidden="true" />Espelho de estoque <strong>{stamp(f.mirrorAt) ?? 'indisponível'}</strong></li>
      <li><Activity size={15} aria-hidden="true" />Consumo diário {f.consumptionThrough
        ? <><strong>até {day(f.consumptionThrough)}</strong><span>· {f.coveredDays} de {rules.windowDays} dias com registro</span></>
        : <strong>sem registro</strong>}</li>
      <li><Building2 size={15} aria-hidden="true" />Consumo por setor <strong>{sectors ?? 'não importado'}</strong></li>
    </ul>
    {(f.monthlyBasis || f.unitMismatch > 0) && <div className="hd-notices">
      {f.monthlyBasis && <p className="hd-notice"><TriangleAlert size={16} aria-hidden="true" />
        <span>Menos de 30 dias de consumo diário nos últimos {rules.windowDays}: as médias usam os últimos 6 meses fechados.</span></p>}
      {f.unitMismatch > 0 && <p className="hd-notice"><TriangleAlert size={16} aria-hidden="true" />
        <span>{plural(f.unitMismatch, 'produto ficou', 'produtos ficaram')} fora de críticos e ruptura porque a unidade do relatório de consumo difere do cadastro. Confira a unidade na Atualização de dados.</span></p>}
    </div>}
  </>
}

function Kpis({ panel: { kpis, rules, ruptureWindows } }: { panel: HomePanel }) {
  const soon = ruptureWindows.find(w => w.month === 1)?.products ?? 0
  const months = Math.round(rules.horizonDays / 30)
  return <nav className="stats-grid hd-kpis" aria-label="Resumo do painel">
    <StatCard href="#criticos" onNavigate={jump} icon={PackageX} title={`Acabam em ${rules.criticalDays} dias`} value={count(kpis.critical)}
      unit={kpis.critical === 1 ? 'produto' : 'produtos'} tone={kpis.urgent > 0 ? 'critical' : kpis.critical > 0 ? 'warning' : 'regular'}
      description={kpis.urgent > 0 ? `${plural(kpis.urgent, 'acaba', 'acabam')} em menos de ${rules.urgentDays} dias` : kpis.critical ? `Nenhum abaixo de ${rules.urgentDays} dias` : 'Sem produto crítico'} />
    <StatCard href="#ruptura" onNavigate={jump} icon={CalendarClock} title={`Podem faltar em ${months} meses`} value={count(kpis.rupture)}
      unit={kpis.rupture === 1 ? 'produto' : 'produtos'} tone={soon > 0 ? 'warning' : undefined}
      description={soon > 0 ? `${count(soon)} já no primeiro mês` : 'Nenhum no primeiro mês'} />
    <StatCard href="#baixo-giro" onNavigate={jump} icon={Hourglass} title="Parado em baixo giro" value={moneyCompact(kpis.idleValue, kpis.idleItems ? 'Sem preço' : 'R$ 0,00')}
      description={kpis.idleItems ? `${plural(kpis.idleItems, 'produto')}${kpis.idleUnpriced ? ` · ${count(kpis.idleUnpriced)} sem preço` : ''}` : 'Nenhum produto parado'} />
    <StatCard href="#transferencias" onNavigate={jump} icon={ArrowLeftRight} title="Transferências sugeridas" value={count(kpis.transfers)}
      unit={kpis.transfers === 1 ? 'sugestão' : 'sugestões'}
      description={kpis.transferProducts ? `${plural(kpis.transferProducts, 'produto')} fora do estoque indicado` : 'Tudo no estoque indicado'} />
  </nav>
}

function BlockSkeleton({ chart = false }: { chart?: boolean }) {
  return <Card className="section-panel hd-block hd-skeleton" aria-hidden="true">
    <div className="section-heading"><div className="hd-skeleton-heading"><Skeleton className="hd-sk-title" /><Skeleton className="hd-sk-text" /></div></div>
    {chart && <div className="hd-chart">{Array.from({ length: 6 }, (_, i) => <div key={i} className="hd-sk-bar"><Skeleton /><Skeleton /></div>)}</div>}
    <div className="hd-tools"><Skeleton className="hd-sk-search" /><Skeleton className="hd-sk-filter" /></div>
    <div className="hd-sk-rows">{Array.from({ length: 5 }, (_, i) => <div key={i}><Skeleton /><Skeleton /><Skeleton /><Skeleton /></div>)}</div>
  </Card>
}

export function HomeSkeleton() {
  return <div className="hd-page" aria-busy="true">
    <span className="sr-only" role="status">Juntando as planilhas soltas…</span>
    <div className="hd-freshness" aria-hidden="true"><Skeleton className="hd-sk-stamp" /><Skeleton className="hd-sk-stamp" /><Skeleton className="hd-sk-stamp" /></div>
    <div className="stats-grid hd-kpis" aria-hidden="true">{Array.from({ length: 4 }, (_, i) => <Card key={i} className="stat-card hd-skeleton">
      <Skeleton className="hd-sk-text" /><Skeleton className="hd-sk-value" /><Skeleton className="hd-sk-text" /></Card>)}</div>
    <BlockSkeleton /><BlockSkeleton chart /><BlockSkeleton chart /><BlockSkeleton />
  </div>
}

export function HomeDashboard() {
  const { data, loading, error, retry } = useServiceRead(readPanel)
  if (loading) return <><HomeHeader /><HomeSkeleton /></>
  if (error || !data) {
    // Mensagem do servidor em português aparece; erro técnico do navegador ("Failed to fetch") vira instrução.
    const detail = error && !/fetch|network|abort/i.test(error) ? error : 'Confere a conexão e tenta de novo em alguns segundos.'
    return <><HomeHeader />
      <Card className="section-panel hd-error"><div className="section-heading"><div>
        <h2>O painel não carregou</h2>
        <p role="alert">Aiiiim luiginho… {detail}</p></div>
        <Button variant="outline" onClick={retry}>Tentar de novo</Button></div></Card></>
  }
  return <><HomeHeader panel={data} />
    <div className="hd-page">
      <span className="sr-only" role="status">Painel carregado.</span>
      <Freshness panel={data} />
      <Kpis panel={data} />
      <CriticalBlock panel={data} />
      <RuptureBlock panel={data} />
      <SlowBlock panel={data} />
      <TransferBlock panel={data} />
      <p className="hd-caption hd-footnote">Calculado em {day(data.today)}. Produtos filhos entram somados no produto mestre.</p>
    </div></>
}
