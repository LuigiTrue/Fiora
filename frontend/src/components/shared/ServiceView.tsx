import { lazy, Suspense, type ReactNode } from 'react'
import { Link, useLocation } from 'react-router-dom'
import { useSession } from '@/auth/SessionProvider'
import { ImportSkeleton } from '@/features/imports/History'

const Preview = import.meta.env.DEV ? lazy(() => import('@/features/previews/ModulePreview')) : null

export function ServiceView({ name, children }: { name: string; children: ReactNode }) {
  const { user } = useSession()
  const { pathname, search } = useLocation()
  if (Preview && user && new URLSearchParams(search).get('demonstracao') === '1') {
    return <><aside className="stk-tools"><strong>Demonstração local · Dados fictícios</strong>
      <Link to={pathname}>Voltar aos dados do serviço</Link></aside>
      <Suspense fallback={<ImportSkeleton />}><Preview name={name} user={user} /></Suspense></>
  }
  return <>{children}{Preview && <footer className="stk-reference"><Link to={pathname + '?demonstracao=1'}>
    Abrir demonstração com dados fictícios</Link></footer>}</>
}
