import type { ReactNode } from 'react'
import { Link } from 'react-router-dom'
import { ChevronRight } from 'lucide-react'
import { groups, homePage } from '@/modules'

export function Breadcrumb({ path, title, children }: { path: string; title: string; children?: ReactNode }) {
  const group = groups.find((item) => item.paths.includes(path))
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
      <ChevronRight size={13} />
      <span aria-current="page">{title}</span>
    </nav>
  )
}
