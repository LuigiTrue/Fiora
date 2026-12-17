import type { ReactNode } from 'react'
import { Link } from 'react-router-dom'
import { ArrowLeft, ChevronRight } from 'lucide-react'
import { groups, homePage, pageForPath } from '@/modules'

/** `back` vem de `?voltar=`: o caminho mostra a tela de origem como link, para o usuário voltar a ela ao terminar. */
export function Breadcrumb({ path, title, back, children }: { path: string; title: string; back?: { to: string; name: string; label: string } | null; children?: ReactNode }) {
  const group = groups.find((item) => item.paths.includes(back ? pageForPath(back.to.split(/[?#]/)[0]).path : path))
  return (
    <nav className="breadcrumbs" aria-label="Caminho de navegação">
      {children}
      <Link className="breadcrumb-root" to={homePage.path}>
        Fiora
      </Link>
      {group && (
        <>
          <ChevronRight size={13} />
          <span className="breadcrumb-root">{group.label}</span>
        </>
      )}
      {back && (
        <>
          <ChevronRight size={13} />
          <Link className="breadcrumb-back" to={back.to}>
            <ArrowLeft size={14} aria-hidden="true" />
            {back.name}
          </Link>
        </>
      )}
      <ChevronRight size={13} />
      <span aria-current="page">{title}</span>
    </nav>
  )
}
