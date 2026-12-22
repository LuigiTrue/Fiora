import { lazy, Suspense, type ReactNode } from 'react'
import { Navigate } from 'react-router-dom'
import type { Session } from '@/api/client'
import { useSession } from '@/auth/SessionProvider'
import { ImportSkeleton } from '@/features/imports/History'
import { StockItemsSkeleton } from '@/features/stock-items/StockItemsSkeleton'
import { canCapture, captureTitle, deliveriesTitle, trackingTitle } from '@/modules'
import { DeliveriesSkeleton } from '@/features/purchasing/DeliveriesSkeleton'
import { CaptureSkeleton } from '@/features/capture/CaptureSkeleton'

const TrackingPage = lazy(() => import('@/features/tracking/TrackingPage'))
const CapturePage = lazy(() => import('@/features/capture/CapturePage'))
const DataUpdates = lazy(() => import('@/features/imports/DataUpdatesPage'))
const StockItemsPage = lazy(() => import('@/features/stock-items/StockItemsPage'))
const StockAnalysis = lazy(() => import('@/features/stock/StockAnalysis'))
const PurchasingPage = lazy(() => import('@/features/purchasing/PurchasingPage'))
const DeliveriesPage = lazy(() => import('@/features/purchasing/DeliveriesPage'))
const ReplenishmentPage = lazy(() => import('@/features/replenishment/ReplenishmentPage'))
const SettingsPage = lazy(() => import('@/features/settings/SettingsPage'))

function Notice({ children }: { children: ReactNode }) {
  return <section className="stk-panel"><p className="stk-caption">{children}</p></section>
}

function ModuleContent({ name, user }: { name: string; user: Session }) {
  switch (name) {
    case 'Análise de estoque': return <StockAnalysis />
    case 'Itens em estoque': return <StockItemsPage />
    case 'Atualização de dados': return <DataUpdates user={user} />
    case 'Pedidos de compras': return <PurchasingPage />
    case deliveriesTitle: return <DeliveriesPage />
    case 'Reposição': return <ReplenishmentPage user={user} />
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
  return <Suspense fallback={name === 'Itens em estoque' ? <StockItemsSkeleton /> : name === deliveriesTitle ? <DeliveriesSkeleton /> : <ImportSkeleton />}><ModuleContent key={name} name={name} user={user} /></Suspense>
}
