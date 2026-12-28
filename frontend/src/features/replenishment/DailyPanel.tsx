import { useMemo, type ReactNode } from 'react'
import { Ban, PackageCheck, PackagePlus, RefreshCw, Siren } from 'lucide-react'
import { AccessLink } from '@/components/shared/AccessLink'
import { siteLabel, type ConsumptionWindow, type DailyPlan, type Destination } from '@/api/replenishmentPlan'
import { StatCard } from '@/components/fiora/shared'
import { Button } from '@/components/ui/button'
import { Skeleton } from '@/components/ui/skeleton'
import { count as formatCount } from '@/lib/format'
import { useProductScope } from '@/lib/useProductScope'
import { toClassifyHref } from '@/modules'
import { PickList } from './PickList'
import { RequestList } from './RequestList'
import { moment, Note, plural, workload } from './parts'
import type { PickActions } from './usePlan'

const shortNames: Record<Destination, string> = { '997': 'Farmácia Central', '998': 'Centro Cirúrgico' }
const months = ['jan', 'fev', 'mar', 'abr', 'mai', 'jun', 'jul', 'ago', 'set', 'out', 'nov', 'dez']
const month = (iso: string) => `${months[Number(iso.slice(5, 7)) - 1]}/${iso.slice(0, 4)}`

/** "Espelho de 19/12, 09:00 · Consumo por setor de dez/2025 a nov/2026 (12 meses) · …" */
export function Context({ mirrorAt, consumption, extra }: { mirrorAt: string | null; consumption?: ConsumptionWindow; extra?: string }) {
  const parts = [mirrorAt ? `Espelho de ${moment(mirrorAt)}` : 'Sem espelho de estoque']
  if (consumption) parts.push(consumption.from && consumption.through
    ? `Consumo por setor de ${month(consumption.from)} a ${month(consumption.through)} (${plural(consumption.months, 'mês', 'meses')}${consumption.partialMonths ? `, ${plural(consumption.partialMonths, 'parcial', 'parciais')}` : ''})`
    : 'Sem consumo por setor')
  if (extra) parts.push(extra)
  return <p className="rp-context">{parts.join(' · ')}</p>
}

export function RefreshButton({ refreshing, onClick }: { refreshing: boolean; onClick: () => void }) {
  return <Button size="sm" variant="outline" disabled={refreshing} onClick={onClick}>
    <RefreshCw aria-hidden="true" className={refreshing ? 'rp-spin' : undefined} />{refreshing ? 'Atualizando…' : 'Atualizar'}
  </Button>
}

/** Avisos que valem para a sugestão diária e para o pedido do 1059: sem espelho, sem consumo e tipos a confirmar. */
export function PlanNotes({ mirrorAt, consumption, review }: { mirrorAt: string | null; consumption: ConsumptionWindow; review: number }) {
  return <>
    {!mirrorAt && <Note tone="warning">Sem espelho de estoque importado, a reposição não tem saldo para calcular.{' '}
      <AccessLink to="/DataUpdates">Importe o espelho em Atualização de dados</AccessLink>.</Note>}
    {mirrorAt && consumption.months === 0 && <Note tone="warning">Sem consumo por setor dos últimos 12 meses: a meta usa só o
      mínimo manual de cada produto. <AccessLink to="/DataUpdates">Importe o R_SAI_SETOR_ESP_CONSO em Atualização de dados</AccessLink>.</Note>}
    {review > 0 && <Note>{plural(review, 'produto desta lista está', 'produtos desta lista estão')} com o tipo sugerido pelo
      nome, e o tipo decide se o pedido vai à CAF ou ao Almoxarifado. <AccessLink to={toClassifyHref}>Confirme em Configurações</AccessLink>.</Note>}
  </>
}

/** Sugestão diária do 997 e do 998: separar no celular (`pick`) ou solicitar no computador (`request`). */
export function DailyPanel({ mode, plan: all, site, setSite, refreshing, refresh, me, busy, actions, openRequests }: {
  mode: 'pick' | 'request'; plan: DailyPlan; site: Destination; setSite: (site: Destination) => void; refreshing: boolean
  refresh: () => void; me: string; busy: ReadonlySet<string>; actions: PickActions; openRequests: () => void
}) {
  // Os cartões, a separação, a cópia e a impressão valem só para o que o filtro geral mostra.
  const { active, has } = useProductScope()
  const plan = useMemo(() => active ? { ...all, sites: all.sites.map(s => ({ ...s, products: s.products.filter(p => has(p.code)) })) } : all, [all, active, has])
  const load = workload(plan, site)
  // O plano só traz os estoques liberados.
  const sites = plan.sites.map(s => s.code as Destination)
  const counts = Object.fromEntries(sites.map(code => [code, workload(plan, code).open]))
  const excluded = plan.controlled + plan.direct
  const common = { site, products: load.products, editable: plan.editable, me, busy, mark: actions.mark, undo: actions.undo }
  return <div className="rp-tab" aria-busy={refreshing}>
    <div className="rp-header">
      <div className="rp-sites" role="group" aria-label="Estoque que recebe a reposição">
        {sites.map(code => <Button key={code} size="sm" variant={site === code ? 'secondary' : 'outline'} aria-pressed={site === code}
          onClick={() => setSite(code)}>
          <span>{shortNames[code]} <strong>{code}</strong></span>
          <span className="rp-count" aria-hidden="true">{counts[code]}</span><span className="sr-only">, {plural(counts[code], 'produto', 'produtos')} a repor</span>
        </Button>)}
      </div>
      <RefreshButton refreshing={refreshing} onClick={refresh} />
    </div>
    <Context mirrorAt={plan.mirrorAt} consumption={plan.consumption} extra={`Meta: ${plural(plan.coverageDays, 'dia', 'dias')} (${plan.coverageDays * 2} plantões)`} />
    <PlanNotes mirrorAt={plan.mirrorAt} consumption={plan.consumption} review={load.review} />
    <div className="stats-grid rp-stats">
      <StatCard title="A repor" value={formatCount(load.open)} unit={load.open === 1 ? 'produto' : 'produtos'} icon={PackagePlus}
        tone={load.open ? 'warning' : 'regular'} description={`Para ${plural(plan.coverageDays, 'dia', 'dias')} no ${siteLabel(site)}`} />
      <StatCard title="Sem saldo nas origens" value={formatCount(load.shortage)} unit={load.shortage === 1 ? 'produto' : 'produtos'}
        icon={Siren} tone={load.shortage ? 'critical' : 'regular'} description={load.shortage ? 'Nem o 1059 nem a CAF ou o Almoxarifado cobrem' : active ? 'Nenhuma falta sem origem no filtro' : 'Todas as faltas têm origem'} />
      <StatCard title="Separados" value={formatCount(load.separated)} unit={load.separated === 1 ? 'produto' : 'produtos'}
        icon={PackageCheck} tone="regular" description="Saem da lista até o próximo espelho" />
      <StatCard title="Fora da lista" value={formatCount(excluded)} unit={excluded === 1 ? 'produto' : 'produtos'} icon={Ban}
        description={`${plural(plan.controlled, 'controlado', 'controlados')} · ${plural(plan.direct, 'direto no 997', 'diretos no 997')}`} />
    </div>
    {mode === 'pick'
      ? <PickList {...common} openRequests={openRequests} />
      : <RequestList {...common} markAll={actions.markAll} today={plan.today} />}
  </div>
}

/** Estrutura de uma aba da reposição enquanto carrega: barra de controles, linha de contexto, indicadores e linhas. */
export function PanelSkeleton({ label, controls = 'rp-sk-sites', stats = 4, children }: {
  label: string; controls?: string; stats?: number; children?: ReactNode
}) {
  return <div className="rp-tab" role="status">
    <span className="sr-only">{label}</span>
    <div aria-hidden="true" className="rp-loading">
      <div className="rp-header"><Skeleton className={controls} /><Skeleton className="rp-sk-button" /></div>
      <Skeleton className="rp-sk-line" />
      {stats > 0 && <div className="stats-grid rp-stats">{Array.from({ length: stats }, (_, i) => <div className="rp-sk-card" key={i}><Skeleton /><Skeleton /><Skeleton /></div>)}</div>}
      {children ?? <div className="rp-panel">{[0, 1, 2, 3].map(i => <div className="rp-sk-row" key={i}><Skeleton /><Skeleton /><Skeleton /></div>)}</div>}
    </div>
  </div>
}

export function PanelError({ message, retry }: { message: string; retry: () => void }) {
  return <section className="stk-panel rp-error" role="alert">
    <p>{message}</p>
    <Button onClick={retry}>Tentar novamente</Button>
  </section>
}
