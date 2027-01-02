import { useState, type ReactNode } from 'react'
import { Link } from 'react-router-dom'
import { Popover } from 'radix-ui'
import { ArrowLeft, ChevronRight, Ellipsis } from 'lucide-react'
import { homePage, homeTitle } from '@/modules'

/** Uma tela do caminho. `filters` são os filtros ligados nela, mostrados ao lado do nome. */
export type Crumb = { href: string; name: string; filters?: string[] }

/** Nome da tela com os filtros dela. O que não cabe sai com reticências, e o texto inteiro fica no `title`. */
const label = ({ name, filters = [] }: Crumb) => name + (filters.length ? ': ' + filters.join(' · ') : '')
/** Nome que pode encurtar na barra: sobra o bastante para reconhecer a tela. */
const long = (crumb: Crumb) => label(crumb).length > 20

/**
 * Caminho de navegação: as telas por onde a pessoa passou, da mais antiga à atual. Cada uma é um link para o endereço em que ela
 * ficou, com aba e filtros. O que não cabe na largura sai da barra e continua no menu “…”, que traz o caminho inteiro.
 */
export function Breadcrumb({ crumbs, children }: { crumbs: Crumb[]; children?: ReactNode }) {
  const previous = crumbs.slice(0, -1), current = crumbs[crumbs.length - 1]
  const filters = current.filters ?? []
  // A primeira parada é sempre o Início. Ela aparece com o nome do sistema, como na referência.
  const [home = { href: homePage.path, name: homeTitle }, ...stops] = previous
  return (
    <nav className="breadcrumbs" aria-label="Caminho de navegação">
      {children}
      <ol>
        <li className="breadcrumb-root">
          <Link to={home.href} title={homeTitle}>Fiora</Link>
        </li>
        {previous.length > 1 && (
          // Quantas paradas a barra esconde depende da largura: o CSS mostra o menu só quando falta alguma.
          <li className="breadcrumb-more" data-stops={stops.length}>
            <ChevronRight size={13} aria-hidden="true" />
            <PreviousScreens crumbs={previous} />
          </li>
        )}
        {previous.slice(stops.length ? 1 : 0).map((crumb, i, { length }) => (
          <li key={crumb.href} className={stops.length ? 'breadcrumb-stop' : 'breadcrumb-stop breadcrumb-home'} data-back={length - i} data-long={long(crumb)}>
            <ChevronRight size={13} aria-hidden="true" />
            <Link to={crumb.href} title={label(crumb)}>
              <ArrowLeft size={14} aria-hidden="true" />
              <span>{label(crumb)}</span>
            </Link>
          </li>
        ))}
        <li className="breadcrumb-current" data-long={long(current)}>
          <ChevronRight size={13} aria-hidden="true" />
          {filters.length > 0 ? (
            <>
              <Link to={current.href.split('?')[0]} title="Limpar filtros">{current.name}</Link>
              <ChevronRight size={13} aria-hidden="true" />
              <span aria-current="page" title={filters.join(' · ')}>{filters.join(' · ')}</span>
            </>
          ) : <span aria-current="page" title={current.name}>{current.name}</span>}
        </li>
      </ol>
    </nav>
  )
}

function PreviousScreens({ crumbs }: { crumbs: Crumb[] }) {
  const [open, setOpen] = useState(false)
  return (
    <Popover.Root open={open} onOpenChange={setOpen}>
      <Popover.Trigger className="icon-button" aria-label="Telas anteriores" title="Telas anteriores">
        <Ellipsis size={16} aria-hidden="true" />
      </Popover.Trigger>
      <Popover.Portal>
        <Popover.Content className="breadcrumb-menu" align="start" sideOffset={6} collisionPadding={12} aria-label="Telas anteriores">
          <ol>
            {crumbs.map((crumb) => (
              <li key={crumb.href}>
                <Link to={crumb.href} onClick={() => setOpen(false)}>
                  {crumb.name}
                  {!!crumb.filters?.length && <small>{crumb.filters.join(' · ')}</small>}
                </Link>
              </li>
            ))}
          </ol>
        </Popover.Content>
      </Popover.Portal>
    </Popover.Root>
  )
}
