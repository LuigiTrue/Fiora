import { useEffect, useRef, useState } from 'react'
import { useLocation, useNavigate } from 'react-router-dom'
import { Tabs } from 'radix-ui'
import type { Session, SupplySite } from '@/api/client'
import {
  destinations, hubDays, loadAlerts, loadDailyPlan, loadHubPlan, loadIndicators, type Destination, type PickView, type ReplenishmentLot,
} from '@/api/replenishmentPlan'
import { ProductScope } from '@/components/shared/ProductScope'
import { PageTabList } from '@/components/ui/PageTabList'
import { AccessNotice } from '@/features/access/AccessNotice'
import { can } from '@/modules'
import { AlertsPanel, AlertsSkeleton } from './AlertsPanel'
import { CountsPanel, countSite, countSites } from './CountsPanel'
import { DailyPanel, PanelError, PanelSkeleton } from './DailyPanel'
import { HubPanel } from './HubPanel'
import { IndicatorsPanel, IndicatorsSkeleton } from './IndicatorsPanel'
import { applyPick } from './parts'
import { usePicks, usePlan } from './usePlan'
import './replenishment.css'

const tabs = [
  { id: 'separar', label: 'Separar' }, { id: 'solicitar', label: 'Solicitar' },
  { id: 'fracionamento', label: 'Fracionamento' }, { id: 'indicadores', label: 'Indicadores' }, { id: 'avisos', label: 'Avisos' },
  { id: 'contagens', label: 'Contagens' },
]
const hub = '1059'
const readDaily = (_: undefined, signal: AbortSignal) => loadDailyPlan(signal)
const readHub = (days: number, signal: AbortSignal) => loadHubPlan(days, signal)
const readIndicators = (_: undefined, signal: AbortSignal) => loadIndicators(signal)
const readAlerts = (_: undefined, signal: AbortSignal) => loadAlerts(signal)

/** Cada aba depende da funcionalidade e do estoque de que ela trata: sem o 1059 não há o que separar nem fracionar. */
function tabsFor(user: Session) {
  const stock = (code: string) => !user.stocks || user.stocks.includes(code)
  const plan = can(user, 'ReplenishmentView'), daily = plan && destinations.some(stock)
  const shown: Record<string, boolean> = {
    separar: daily && stock(hub), solicitar: daily, fracionamento: plan && stock(hub), indicadores: daily,
    avisos: plan && (destinations.some(stock) || stock(hub)), contagens: can(user, 'CountsView') && countSites(user).length > 0,
  }
  return tabs.filter(t => shown[t.id])
}

/** No celular abre na separação; no computador, na solicitação. `?aba=` escolhe a aba, entre as liberadas. */
function initialTab(user: Session, search: string) {
  const asked = new URLSearchParams(search).get('aba'), open = tabsFor(user)
  const first = window.matchMedia('(max-width: 640px)').matches ? 'separar' : 'solicitar'
  return (open.find(t => t.id === asked) ?? open.find(t => t.id === first) ?? open[0])?.id ?? first
}

/** `?dias=` guarda a cobertura do 1059; sem ele, ou fora de 1 a 30, vale a semana. */
function initialDays(search: string) {
  const text = new URLSearchParams(search).get('dias') ?? ''
  const days = Number(text)
  return /^\d{1,2}$/.test(text) && days >= hubDays.min && days <= hubDays.max ? days : hubDays.default
}

/** O que o filtro por tipo e espécie não muda em cada aba. */
const scopeNotes: Record<string, string> = {
  separar: '“Fora da lista” continua com todos os produtos.', solicitar: '“Fora da lista” continua com todos os produtos.',
  indicadores: 'Vale para Repor primeiro. Os cartões e os gráficos continuam com todos os produtos.',
}

export default function ReplenishmentPage({ user }: { user: Session }) {
  const { search } = useLocation()
  const navigate = useNavigate()
  const [tab, setTab] = useState(() => initialTab(user, search))
  // Cada aba carrega na primeira vez que abre e guarda os dados ao trocar de aba.
  const [visited, setVisited] = useState<ReadonlySet<string>>(() => new Set([tab]))
  const [site, setSite] = useState<Destination>(() => destinations.find(code => !user.stocks || user.stocks.includes(code)) ?? '997')
  const [counting, setCounting] = useState(() => countSite(user, search))
  const [firstDays] = useState(() => initialDays(search))
  const available = tabsFor(user)
  // Uma aba só consulta a API quando já abriu e está liberada.
  const shows = (...ids: string[]) => ids.some(id => visited.has(id) && available.some(t => t.id === id))
  const daily = usePlan(readDaily, undefined, shows('separar', 'solicitar'),
    'A lista não carregou. Confere a conexão e tenta de novo.')
  const hubPlan = usePlan(readHub, firstDays, shows('fracionamento'), 'O pedido do 1059 não carregou. Confere a conexão e tenta de novo.')
  const indicators = usePlan(readIndicators, undefined, shows('indicadores'), 'Os indicadores não carregaram. Confere a conexão e tenta de novo.')
  const alerts = usePlan(readAlerts, undefined, shows('avisos'), 'Os avisos não carregaram. Confere a conexão e tenta de novo.')
  const shownDays = hubPlan.plan?.coverageDays
  const focusRequests = useRef(false)
  const focusCounts = useRef(false)

  // A lista de Solicitar pode ainda estar carregando (vindo dos indicadores): o foco espera na aba e segue para o título quando
  // a lista chega, se ninguém o levou para outro lugar.
  const dailyReady = daily.plan != null
  useEffect(() => {
    if (!focusRequests.current || tab !== 'solicitar') return
    const trigger = document.querySelector<HTMLElement>('.rp-page [role=tab][aria-selected=true]')
    const title = document.getElementById('rp-request-title')
    if (!title) return trigger?.focus()
    focusRequests.current = false
    const active = document.activeElement
    if (!active || active === document.body || active === trigger) title.focus()
  }, [tab, dailyReady])

  // O endereço guarda a cobertura do pedido na tela (sem `dias` na semana), para recarregar ou mandar o link.
  useEffect(() => {
    if (shownDays == null) return
    const params = new URLSearchParams(window.location.search)
    const days = shownDays === hubDays.default ? null : String(shownDays)
    if (params.get('dias') === days) return
    if (days == null) params.delete('dias')
    else params.set('dias', days)
    navigate({ search: params.toString() }, { replace: true })
  }, [shownDays, navigate])

  function apply(destination: string, itemId: number, source: string, pick: PickView, lots: ReplenishmentLot[]) {
    if (destination === hub) hubPlan.setPlan(plan => plan && {
      ...plan, products: plan.products.map(p => p.itemId === itemId ? applyPick(p, source, pick, lots) : p),
    })
    else daily.setPlan(plan => plan && {
      ...plan, sites: plan.sites.map(s => s.code !== destination ? s : {
        ...s, products: s.products.map(p => p.itemId === itemId ? applyPick(p, source, pick, lots) : p),
      }),
    })
  }
  // Toda marcação mexe nas origens: a lista do dia, o pedido do 1059 e os indicadores recalculam (os que já abriram).
  function changed() {
    daily.later()
    hubPlan.later()
    indicators.later()
  }
  async function reload(destination: string) {
    const own = destination === hub ? hubPlan : daily
    for (const other of destination === hub ? [daily, indicators] : [hubPlan, indicators]) other.later()
    await own.refresh()
  }
  const picks = usePicks(user.username, apply, changed, reload)

  function choose(value: string, stock?: SupplySite) {
    setTab(value)
    setVisited(previous => previous.has(value) ? previous : new Set([...previous, value]))
    const params = new URLSearchParams(window.location.search)
    params.set('aba', value)
    // O estoque só vale para as contagens; nas outras abas ele sairia do contexto.
    if (value === 'contagens') params.set('estoque', stock ?? counting)
    else params.delete('estoque')
    navigate({ search: params.toString() }, { replace: true })
  }
  /** O botão que abre Solicitar some com a aba de origem; o foco vai para o título da lista. */
  function openRequests(destination: Destination = site) {
    setSite(destination)
    choose('solicitar')
    focusRequests.current = true
  }
  function openCounts(stock: SupplySite) {
    setCounting(stock)
    choose('contagens', stock)
  }
  /** A escolha aparece na hora; o pedido muda quando o cálculo responde e a escolha volta se ele falhar. */
  function chooseDays(days: number) {
    if (days !== hubPlan.query) void hubPlan.refresh(days)
  }

  if (!available.length) return <AccessNotice title="Nenhum estoque da reposição liberado para você">
    A Reposição trata do 997, do 998 e do 1059. Procure quem administra o Fiora para liberar um deles.</AccessNotice>
  return <div className="stk-page rp-page">
    <ProductScope note={scopeNotes[tab]}><Tabs.Root value={tab} onValueChange={value => choose(value)}>
      <PageTabList label="Reposição" tabs={available} />
      {(['separar', 'solicitar'] as const).map(id => <Tabs.Content key={id} value={id}>
        {daily.error ? <PanelError message={daily.error} retry={daily.retry} />
          : !daily.plan ? <PanelSkeleton label="Contando ampolas no 1059…" />
          : <DailyPanel mode={id === 'separar' ? 'pick' : 'request'} plan={daily.plan} site={site} setSite={setSite} refreshing={daily.refreshing}
              refresh={() => void daily.refresh()} me={user.username} busy={picks.busy} actions={picks.actions(site)}
              openRequests={() => openRequests()} />}
      </Tabs.Content>)}
      <Tabs.Content value="fracionamento">
        {hubPlan.error ? <PanelError message={hubPlan.error} retry={hubPlan.retry} />
          : !hubPlan.plan ? <PanelSkeleton label="Somando a semana do 997 e do 998…" controls="rp-sk-coverage" />
          : <HubPanel plan={hubPlan.plan} days={hubPlan.query} choose={chooseDays} refreshing={hubPlan.refreshing}
              refresh={() => void hubPlan.refresh()} me={user.username} busy={picks.busy} actions={picks.actions(hub)} />}
      </Tabs.Content>
      <Tabs.Content value="indicadores">
        {indicators.error ? <PanelError message={indicators.error} retry={indicators.retry} />
          : !indicators.plan ? <IndicatorsSkeleton />
          : <IndicatorsPanel data={indicators.plan} refreshing={indicators.refreshing} refresh={() => void indicators.refresh()}
              open={destination => openRequests(destination)} />}
      </Tabs.Content>
      <Tabs.Content value="avisos">
        {alerts.error ? <PanelError message={alerts.error} retry={alerts.retry} />
          : !alerts.plan ? <AlertsSkeleton />
          : <AlertsPanel data={alerts.plan} refreshing={alerts.refreshing} refresh={() => void alerts.refresh()}
              openCounts={available.some(t => t.id === 'contagens') ? stock => { focusCounts.current = true; openCounts(stock) } : undefined} />}
      </Tabs.Content>
      <Tabs.Content value="contagens"><CountsPanel user={user} site={counting} choose={openCounts} focusTitle={focusCounts} /></Tabs.Content>
    </Tabs.Root></ProductScope>
    <p className="sr-only" role="status" aria-live="polite">{picks.announcement}</p>
  </div>
}
