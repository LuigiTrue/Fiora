import { lazy, Suspense, type ReactNode } from 'react'
import { Navigate, useLocation } from 'react-router-dom'
import type { Session } from '@/api/client'
import { useSession } from '@/auth/SessionProvider'
import { ImportSkeleton } from '@/features/imports/History'
import { StockItemsSkeleton } from '@/features/stock-items/StockItemsSkeleton'
import { AccessNotice } from '@/features/access/AccessNotice'
import { can, captureTitle, deliveriesTitle, opens, opmeTitle, purchasingPath, trackingTitle } from '@/modules'
import { DeliveriesSkeleton } from '@/features/purchasing/DeliveriesSkeleton'
import { CaptureSkeleton } from '@/features/capture/CaptureSkeleton'
import { TrackingSkeleton } from '@/features/tracking/cardParts'
import { OpmeSkeleton } from '@/features/opme/OpmeSkeleton'

const TrackingPage = lazy(() => import('@/features/tracking/TrackingPage'))
const CapturePage = lazy(() => import('@/features/capture/CapturePage'))
const OpmePage = lazy(() => import('@/features/opme/OpmePage'))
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

/** Pedido de compras junta todos os setores: não abre com acesso parcial, mesmo com a funcionalidade marcada. */
function PurchasingClosed() {
  return <AccessNotice title="Pedidos de compras não está liberado para você">
    Esta tela abre só para quem tem a funcionalidade e todos os estoques e tipos de produto liberados. Procure quem administra o Fiora.</AccessNotice>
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

export function ModulePage({ name, path }: { name: string; path: string }) {
  const { user } = useSession()
  const { search } = useLocation()
  if (!user || !opens(user, path)) return name === 'Pedidos de compras' ? <PurchasingClosed /> : <Navigate replace to="/acesso-negado" />
  // Atalho para um pedido, aberto por quem só tem as SCs.
  if (path === purchasingPath && new URLSearchParams(search).has('pedido') && !can(user, 'PurchasingView')) return <PurchasingClosed />
  if (name === trackingTitle) return <Suspense fallback={<TrackingSkeleton />}><TrackingPage key={user.username} username={user.username} admin={user.admin} edit={can(user, 'InvoicesEdit')} /></Suspense>
  if (name === captureTitle) return <Suspense fallback={<CaptureSkeleton />}><CapturePage key={user.username} username={user.username} /></Suspense>
  if (name === opmeTitle) return <Suspense fallback={<OpmeSkeleton />}><OpmePage key={user.username} username={user.username} /></Suspense>
  return <Suspense fallback={name === 'Itens em estoque' ? <StockItemsSkeleton /> : name === deliveriesTitle ? <DeliveriesSkeleton /> : <ImportSkeleton />}><ModuleContent key={name} name={name} user={user} /></Suspense>
}
