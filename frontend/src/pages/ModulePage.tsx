import { lazy, Suspense, type ReactNode } from 'react'
import { Navigate } from 'react-router-dom'
import { Tabs } from 'radix-ui'
import type { Session } from '@/api/client'
import { useSession } from '@/auth/SessionProvider'
import { ServiceView } from '@/components/shared/ServiceView'
import { PageTabList } from '@/components/ui/PageTabList'
import { ImportSkeleton } from '@/features/imports/History'
import { ConsumptionPanel } from '@/features/stock/ConsumptionPanel'
import { canCapture, captureTitle, trackingTitle } from '@/modules'
import { CaptureSkeleton } from '@/features/capture/CaptureSkeleton'

const TrackingPage = lazy(() => import('@/features/tracking/TrackingPage'))
const CapturePage = lazy(() => import('@/features/capture/CapturePage'))
const DataUpdates = lazy(() => import('@/features/imports/DataUpdatesPage'))
const StockAnalysis = lazy(() => import('@/features/stock/StockAnalysis'))
const PurchasingPage = lazy(() => import('@/features/purchasing/PurchasingPage'))
const OperationsPage = lazy(() => import('@/features/operations/OperationsPage'))
const ReplenishmentPage = lazy(() => import('@/features/replenishment/ReplenishmentPage'))
const SettingsPage = lazy(() => import('@/features/settings/SettingsPage'))

function Sections({ label, tabs, initial }: { label: string; tabs: { id: string; label: string; content: ReactNode }[]; initial?: string }) {
  return <Tabs.Root className="stk-page" defaultValue={initial ?? tabs[0].id}>
    <PageTabList label={label} tabs={tabs} />
    {tabs.map(t => <Tabs.Content key={t.id} value={t.id}>{t.content}</Tabs.Content>)}
  </Tabs.Root>
}

function Notice({ children }: { children: ReactNode }) {
  return <section className="stk-panel"><p className="stk-caption">{children}</p></section>
}

function ModuleContent({ name, user }: { name: string; user: Session }) {
  switch (name) {
    case 'Análise de estoque': return <StockAnalysis />
    case 'Itens em estoque':
      return <Sections label={name} tabs={[
        { id: 'products', label: 'Produtos com consumo', content: <ConsumptionPanel view="products" /> },
        // Suspense próprio: sem ele, carregar a aba esconde a página inteira e o foco do teclado cai no body.
        { id: 'position', label: 'Posição de estoque', content: <><Notice>Importe o espelho para atualizar a posição. A consulta de saldos por produto e lote ainda está indisponível.</Notice><Suspense fallback={<ImportSkeleton />}><DataUpdates user={user} only="PDF" /></Suspense></> },
        { id: 'pending', label: 'Produtos não lançados no sistema', content: <Notice>A conciliação de produtos com notas fiscais ainda está indisponível.</Notice> },
      ]} />
    case 'Atualização de dados': return <DataUpdates user={user} />
    case 'Pedidos de compras': return <PurchasingPage />
    case 'Reposição': return <ReplenishmentPage user={user} />
    case 'Operacional': return <OperationsPage user={user} />
    case 'Configurações': return <SettingsPage user={user} />
    default: return <Notice>Esse módulo ainda não saiu do almoxarifado. Volta pelo menu.</Notice>
  }
}

export function ModulePage({ name, restricted }: { name: string; restricted: boolean }) {
  const { user } = useSession()
  if (!user || (restricted && !user.canReadModules)) return <Navigate replace to="/acesso-negado" />
  if (name === trackingTitle) return canCapture(user.roles)
    ? <Suspense fallback={<ImportSkeleton />}><TrackingPage key={user.username} username={user.username} admin={user.roles.includes('Admin')} /></Suspense>
    : <Navigate replace to="/acesso-negado" />
  if (name === captureTitle) return canCapture(user.roles)
    ? <Suspense fallback={<CaptureSkeleton />}><CapturePage key={user.username} username={user.username} /></Suspense>
    : <Navigate replace to="/acesso-negado" />
  const content = <Suspense fallback={<ImportSkeleton />}><ModuleContent key={name} name={name} user={user} /></Suspense>
  return name === 'Itens em estoque' ? <ServiceView name={name}>{content}</ServiceView> : content
}
