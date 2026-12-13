import { lazy, Suspense } from 'react'
import type { Session } from '@/api/client'
import { ImportSkeleton } from '@/features/imports/History'

const Items = lazy(() => import('@/features/stock/StockItems'))

export default function ModulePreview({ name, user }: { name: string; user: Session }) {
  const panels = { 'Itens em estoque': <Items username={user.username} /> }
  const panel = panels[name as keyof typeof panels]
  return panel ? <Suspense fallback={<ImportSkeleton />}>{panel}</Suspense> : <p className="stk-caption">Não há demonstração para este módulo.</p>
}
