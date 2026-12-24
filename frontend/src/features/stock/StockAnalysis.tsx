import { useCallback } from 'react'
import { useLocation, useSearchParams } from 'react-router-dom'
import { Tabs } from 'radix-ui'
import { CalendarClock, CircleDollarSign, PackageX } from 'lucide-react'
import { readPanel, type HomePanel } from '@/api/dashboard'
import { readIndicators } from '@/api/indicators'
import { useAccess } from '@/auth/SessionProvider'
import { Button } from '@/components/ui/button'
import { ProductScope } from '@/components/shared/ProductScope'
import { Unavailable } from '@/components/shared/Unavailable'
import { PageTabList } from '@/components/ui/PageTabList'
import { TransferBlock } from '@/features/home-dashboard/TransferBlock'
import { useScopedPanel } from '@/features/home-dashboard/scope'
import { keepScope } from '@/lib/productScope'
import { useServiceRead } from '@/lib/useServiceRead'
import { plural } from '@/lib/format'
import { AbcPanel, CriticalityPanel, useAbcXyz } from './AbcXyz'
import { AttentionPanel } from './AttentionPanel'
import { CriticalPanel } from './CriticalPanel'
import { KitsPanel } from './KitsPanel'
import { AccuracyPanel } from './AccuracyPanel'
import { brl, date, Metric, qty } from './presentation'
import { StockLoading } from './StockLoading'

const tabs = [
  { id: 'criticos', label: 'Críticos' },
  { id: 'atencao', label: 'Atenção' },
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
    {data.sharedLots > 0 && <p className="stk-caption" role="note">{plural(data.sharedLots, 'lote ficou', 'lotes ficaram')} fora do cálculo: o produto também está em estoque que você não vê, e o consumo é do hospital inteiro.</p>}
    <Unavailable title="Risco por vencimento">A lista de lotes com validade, saldo, uso projetado e quantidade em risco ainda está indisponível para consulta.</Unavailable></>
}

// Sugestões por produto e estoque, calculadas pelo mesmo serviço do Início.
function Transfers() {
  const { data, loading, error, retry } = useServiceRead(readPanel)
  if (loading) return <StockLoading section="transferencias" />
  if (error || !data) return <section className="stk-panel"><p role="alert">Aiiiim luiginho… as sugestões de transferência não carregaram. {error}</p><Button onClick={retry}>Tentar de novo</Button></section>
  return <ScopedTransfers panel={data} />
}
function ScopedTransfers({ panel }: { panel: HomePanel }) {
  return <TransferBlock panel={useScopedPanel(panel)} />
}

/** O que o filtro por tipo e espécie não muda em cada aba. */
const scopeNotes: Record<string, string> = {
  abc: 'As classes e a participação continuam calculadas com todos os produtos.',
  carrinhos: 'Vale para a troca programada. As composições continuam inteiras.',
}
/** Abas sem lista de produtos: sem o que filtrar, a barra fica desligada e o filtro espera no endereço. */
const withoutProducts = ['validade', 'acuracia']

/** A aba fica no endereço (`?aba=`): recarregar, compartilhar e voltar da Ficha abrem a mesma análise. */
export default function StockAnalysis() {
  const { pathname } = useLocation()
  const [params, setParams] = useSearchParams()
  const asked = params.get('aba')
  const starting = pathname.toLowerCase().replace(/\/$/, '').endsWith('/curvaabc') ? 'abc' : 'criticos'
  const { opens } = useAccess()
  const shown = tabs.filter(t => opens('/StockAnalysis?aba=' + t.id))
  const tab = (shown.find(t => t.id === asked) ?? shown.find(t => t.id === starting) ?? shown[0]).id
  const abc = useAbcXyz(tab === 'abc' || tab === 'xyz')
  return <div className="stk-page"><ProductScope idle={withoutProducts.includes(tab)} note={scopeNotes[tab]}>
    <Tabs.Root value={tab} onValueChange={next => setParams(keepScope(params, { aba: next }), { replace: true })}>
    <PageTabList label="Análises de estoque" tabs={shown} />
    <Tabs.Content value="criticos"><CriticalPanel /></Tabs.Content>
    <Tabs.Content value="atencao"><AttentionPanel /></Tabs.Content>
    <Tabs.Content value="abc"><AbcPanel analysis={abc} /></Tabs.Content>
    <Tabs.Content value="xyz"><CriticalityPanel analysis={abc} /></Tabs.Content>
    <Tabs.Content value="validade"><Expiry /></Tabs.Content>
    <Tabs.Content value="carrinhos"><KitsPanel /></Tabs.Content>
    <Tabs.Content value="acuracia"><AccuracyPanel /></Tabs.Content>
    <Tabs.Content value="transferencias"><Transfers /></Tabs.Content>
  </Tabs.Root></ProductScope></div>
}
