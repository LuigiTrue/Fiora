import { createContext, use, useCallback, useEffect, useState, type ReactNode } from 'react'
import { useLocation, useNavigationType } from 'react-router-dom'
import type { Session } from '@/api/client'
import { filterTrail } from '@/lib/stockFilters'
import { readTrail, rename, screenFor, visit, writeTrail, type Stop } from '@/lib/trail'
import { modulesFor, opens, stockItemsPath } from '@/modules'
import type { Crumb } from './Breadcrumb'

const Rename = createContext<((href: string, name: string) => void) | null>(null)

/** Acompanha a navegação e guarda o caminho no navegador. Só o Shell usa. */
export function useTrail(username: string) {
  const { pathname, search, key: entry } = useLocation()
  const replaced = useNavigationType() === 'REPLACE'
  const href = pathname + search
  const [state, setState] = useState(() => ({ entry, trail: visit(readTrail(username), href) }))
  // Ajuste durante o desenho, e não em efeito: o caminho muda junto com a tela, sem piscar o anterior.
  const current = state.entry === entry ? state : { entry, trail: visit(state.trail, href, replaced) }
  if (current !== state) setState(current)
  const { trail } = current
  useEffect(() => writeTrail(username, trail), [username, trail])
  const named = useCallback((at: string, name: string) => setState(old => {
    const next = rename(old.trail, at, name)
    return next === old.trail ? old : { ...old, trail: next }
  }), [])
  return { trail, named }
}

export function TrailNames({ named, children }: { named: (href: string, name: string) => void; children: ReactNode }) {
  return <Rename value={named}>{children}</Rename>
}

/**
 * Nome desta tela no caminho de navegação, quando ele depende dos dados: produto, pedido, número da NF. Não use nome de paciente:
 * o caminho fica guardado no navegador.
 */
export function useScreenName(name?: string | null) {
  const named = use(Rename)
  const { pathname, search } = useLocation()
  useEffect(() => { if (name) named?.(pathname + search, name) }, [named, name, pathname, search])
}

/** Caminho pronto para a tela: só o que a pessoa ainda pode abrir, com o nome e os filtros de cada parada. */
export function crumbsOf(trail: Stop[], user: Session): Crumb[] {
  const names = new Map<string, string>(modulesFor(user).map(m => [m.path, m.name]))
  return trail.filter(({ href }, i) => i === trail.length - 1 || opens(user, href)).map(({ href, name }) => {
    const screen = screenFor(href)
    return { href, name: name ?? names.get(screen.key) ?? screen.name, filters: screen.key === stockItemsPath ? filterTrail(href.split('?')[1] ?? '') : [] }
  })
}
