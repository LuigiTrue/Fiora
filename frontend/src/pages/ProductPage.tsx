import { lazy, Suspense, useLayoutEffect } from 'react'
import { Navigate, useParams } from 'react-router-dom'
import { useSession } from '@/auth/SessionProvider'
import { can } from '@/modules'
import { SheetSkeleton } from '@/features/product/SheetSkeleton'

const ProductSheetPage = lazy(() => import('@/features/product/ProductSheetPage'))

/** Rota da ficha: /Estoque/Produto/:codigo. Sem código, a tela abre só com a busca. */
export function ProductPage() {
  const { user } = useSession()
  const { codigo = '' } = useParams()
  // Trocar de produto pela busca ou pela família abre a nova ficha do topo, não na altura em que a anterior estava.
  useLayoutEffect(() => { window.scrollTo(0, 0) }, [codigo])
  if (!can(user, 'StockView')) return <Navigate replace to="/acesso-negado" />
  return <Suspense fallback={<SheetSkeleton />}><ProductSheetPage key={codigo} code={codigo.trim()} /></Suspense>
}
