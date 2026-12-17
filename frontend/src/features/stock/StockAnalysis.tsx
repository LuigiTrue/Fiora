import { useCallback, useState } from 'react'
import { useLocation } from 'react-router-dom'
import { Tabs } from 'radix-ui'
import { CalendarClock, CircleDollarSign, PackageX } from 'lucide-react'
import { readPanel } from '@/api/dashboard'
import { readIndicators } from '@/api/indicators'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { Unavailable } from '@/components/shared/Unavailable'
import { PageTabList } from '@/components/ui/PageTabList'
import { TransferBlock } from '@/features/home-dashboard/TransferBlock'
import { IndicatorGrid } from '@/features/inventory-dashboard/IndicatorGrid'
import { useServiceRead } from '@/lib/useServiceRead'
import { AbcPanel, CriticalityPanel, useAbcXyz } from './AbcXyz'
import { ConsumptionPanel } from './ConsumptionPanel'
import { KitsPanel } from './KitsPanel'
import { AccuracyPanel } from './AccuracyPanel'
import { brl, date, Metric, qty } from './presentation'
import { StockLoading } from './StockLoading'

const tabs = [
  { id: 'consumo', label: 'Consumo' },
  { id: 'locais', label: 'Cobertura por local' },
  { id: 'abc', label: 'Curva ABC' },
  { id: 'xyz', label: 'Criticidade XYZ' },
  { id: 'validade', label: 'Vencimentos' },
  { id: 'carrinhos', label: 'Carrinhos e maletas' },
  { id: 'acuracia', label: 'Acurácia' },
  { id: 'transferencias', label: 'Transferências' },
] as const

function Expiry() {
  const read = useCallback((signal: AbortSignal) => readIndicators('', signal), [])
  const { data, loading, error, retry } = useServiceRead(read)
  if (loading) return <StockLoading section="validade" />
  if (error || !data) return <section className="stk-panel"><p role="alert">Falha ao consultar o risco de vencimento. {error}</p><Button onClick={retry}>Tentar novamente</Button></section>
  return <><div className="stk-metrics">
    <Metric icon={CalendarClock} label="Lotes em risco" value={qty(data.riskLots)} detail="Próximos 90 dias" />
    <Metric icon={CircleDollarSign} label="Valor conhecido em risco" value={data.risk == null ? 'Indisponível' : brl(data.risk)} detail={'Calculado em ' + date(data.today)} />
    <Metric icon={PackageX} label="Lotes sem preço" value={qty(data.unpricedLots)} />
  </div>
    <Unavailable title="Risco por vencimento">A lista de lotes com validade, saldo, uso projetado e quantidade em risco ainda está indisponível para consulta.</Unavailable></>
}

// A grade de estoque por item e local saiu do Início (Fase 3) e mantém aqui a competência da curva ABC.
function Locations() {
  const [month, setMonth] = useState('')
  const read = useCallback((signal: AbortSignal) => readIndicators(month, signal), [month])
  const { data, loading, error, retry } = useServiceRead(read)
  if (loading) return <StockLoading section="items" />
  if (error || !data) return <section className="stk-panel"><p role="alert">Aiiiim luiginho… a grade de estoque não carregou. {error}</p><Button onClick={retry}>Tentar de novo</Button></section>
  return <><label className="ind-month">Competência da curva ABC<Input type="month" min="1900-01" max={data.today.slice(0, 7)}
    value={month || data.month.slice(0, 7)} onChange={e => { if (e.target.validity.valid) setMonth(e.target.value) }} /></label>
    <IndicatorGrid data={data} /></>
}

// Sugestões por produto e estoque, calculadas pelo mesmo serviço do Início.
function Transfers() {
  const { data, loading, error, retry } = useServiceRead(readPanel)
  if (loading) return <StockLoading section="transferencias" />
  if (error || !data) return <section className="stk-panel"><p role="alert">Aiiiim luiginho… as sugestões de transferência não carregaram. {error}</p><Button onClick={retry}>Tentar de novo</Button></section>
  return <TransferBlock panel={data} />
}

function Analysis({ startingTab }: { startingTab: string }) {
  const [tab, setTab] = useState(startingTab)
  const abc = useAbcXyz(tab === 'abc' || tab === 'xyz')
  return <Tabs.Root value={tab} onValueChange={setTab}>
      <PageTabList label="Análises de estoque" tabs={tabs} />
      <Tabs.Content value="consumo"><ConsumptionPanel view="analysis" /></Tabs.Content>
      <Tabs.Content value="locais"><Locations /></Tabs.Content>
      <Tabs.Content value="abc"><AbcPanel analysis={abc} /></Tabs.Content>
      <Tabs.Content value="xyz"><CriticalityPanel analysis={abc} /></Tabs.Content>
      <Tabs.Content value="validade"><Expiry /></Tabs.Content>
      <Tabs.Content value="carrinhos"><KitsPanel /></Tabs.Content>
      <Tabs.Content value="acuracia"><AccuracyPanel /></Tabs.Content>
      <Tabs.Content value="transferencias"><Transfers /></Tabs.Content>
    </Tabs.Root>
}

export default function StockAnalysis() {
  const { pathname, search } = useLocation()
  // ?aba=carrinhos abre direto a aba pedida.
  const asked = new URLSearchParams(search).get('aba')
  const startingTab = tabs.some(t => t.id === asked) ? asked! : pathname.toLowerCase().replace(/\/$/, '').endsWith('/curvaabc') ? 'abc' : 'consumo'
  return <div className="stk-page"><Analysis key={pathname} startingTab={startingTab} /></div>
}
