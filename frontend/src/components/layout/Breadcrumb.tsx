import type { ReactNode } from 'react'
import { Link } from 'react-router-dom'
import { ArrowLeft, ChevronRight } from 'lucide-react'
import { groups, homePage, pageForPath } from '@/modules'

/** Filtros ligados na lista, encurtados com reticências quando não cabem; o texto inteiro fica no `title`. */
const Trail = ({ items, current }: { items: string[]; current?: boolean }) =>
  <span className="breadcrumb-trail" title={items.join(' · ')} aria-current={current ? 'page' : undefined}>{items.join(' · ')}</span>

/**
 * `back` vem de `?voltar=`: o caminho mostra a tela de origem como link, com os filtros dela, para o usuário voltar ao mesmo
 * lugar. `trail` são os filtros da própria tela; com eles, o nome da tela vira o link que limpa a lista.
 */
export function Breadcrumb({ path, title, back, trail = [], children }: {
  path: string
  title: string
  back?: { to: string; name: string; trail: string[] } | null
  trail?: string[]
  children?: ReactNode
}) {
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
            <span>{back.name}</span>
            {back.trail.length > 0 && <Trail items={back.trail} />}
          </Link>
        </>
      )}
      <ChevronRight size={13} />
      {trail.length > 0 ? (
        <>
          <Link className="breadcrumb-page" to={path} title="Limpar filtros">{title}</Link>
          <ChevronRight size={13} />
          <Trail items={trail} current />
        </>
      ) : <span aria-current="page">{title}</span>}
    </nav>
  )
}
