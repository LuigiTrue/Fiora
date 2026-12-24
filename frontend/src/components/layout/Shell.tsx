import { useState, useRef } from 'react'
import { Navigate, Outlet, useLocation, Link } from 'react-router-dom'
import { ApiError, logout, type Session } from '@/api/client'
import { useSession } from '@/auth/SessionProvider'
import { playLogoutSound } from '@/lib/errorSound'
import { NotificationBell, NotificationsProvider, useNotifications } from './Notifications'
import { Breadcrumb } from './Breadcrumb'
import { Sidebar, ModuleSearch, navigation } from './Sidebar'
import { PageHeader } from '@/components/fiora/shared'
import { PageActionsProvider, PageActionsSlot } from './PageActions'
import { Menu, Search, ChevronDown, LogOut } from 'lucide-react'
import { useProfile } from '@/features/settings/preferences'
import { activeFilters } from '@/lib/stockFilters'
import { useStockItemsReturn } from '@/lib/useProductHref'
import { homePage, modulesFor, pageForPath, productPath, returnTarget, stockItemsPath } from '@/modules'
import { PasswordPage } from '@/pages/PasswordPage'
import { NoProducts } from '@/features/access/AccessNotice'

export function Shell() {
  const { user } = useSession()
  const location = useLocation()
  if (!user) return <Navigate replace to="/Login" state={{ from: location.pathname + location.search }} />
  if (user.mustChangePassword) return <PasswordPage user={user} />
  return (
    <NotificationsProvider key={user.username}>
      <PageActionsProvider>
        <AuthenticatedShell user={user} />
      </PageActionsProvider>
    </NotificationsProvider>
  )
}

function AuthenticatedShell({ user }: { user: Session }) {
  const { refresh } = useSession()
  const { notify } = useNotifications()
  const { pathname, search: query } = useLocation()
  const found = pageForPath(pathname)
  // Quem só tem as SCs vê a tela de compras com o nome delas.
  const page = { ...found, name: modulesFor(user).find(m => m.path === found.path)?.name ?? found.name }
  const back = returnTarget(query)
  const trail = page.path === stockItemsPath ? activeFilters(query).map(f => f.label) : undefined
  const stockItems = useStockItemsReturn()
  const [collapsed, collapse] = useState(false)
  const [mobile, open] = useState(false)
  const menu = useRef<HTMLButtonElement>(null)
  function closeMenu() {
    if (!mobile) return
    open(false)
    requestAnimationFrame(() => menu.current?.focus())
  }
  const [search, find] = useState(false)
  const profile = useProfile(user.username, user.name)
  // Dentro de Itens em estoque (e na Ficha aberta por ela) o menu não apaga os filtros; ir a outra seção, sim.
  const items = navigation(user).map(item => item.to === stockItemsPath && stockItems ? { ...item, href: stockItems } : item)
  const home = page.path === homePage.path
  // A ficha do produto escreve o próprio cabeçalho, com o nome do produto no título.
  const ownHeader = home || page.path === productPath
  const [busy, setBusy] = useState(false)
  async function leave() {
    setBusy(true)
    try {
      await logout()
      playLogoutSound()
      await refresh()
    } catch (e) {
      if (e instanceof ApiError && e.status === 401) await refresh()
      else notify('A sessão continua aberta. Tenta sair de novo.')
    } finally {
      setBusy(false)
    }
  }
  return (
    <div className={collapsed ? 'app-shell sidebar-collapsed' : 'app-shell'}>
      <a className="skip-link" href="#main-content">
        Ir para o conteúdo
      </a>
      <Sidebar
        items={items}
        current={page.path}
        collapsed={collapsed}
        mobile={mobile}
        toggle={() => collapse(!collapsed)}
        close={closeMenu}
        search={() => find(true)}
      />
      <div className="app-workspace" inert={mobile}>
        <header className="app-topbar">
          <Breadcrumb path={page.path} title={home ? 'Visão geral' : page.name} back={back} trail={trail}>
            <button
              ref={menu}
              className="mobile-menu icon-button"
              aria-label="Abrir menu"
              aria-expanded={mobile}
              onClick={() => open(true)}
            >
              <Menu size={20} />
            </button>
          </Breadcrumb>
          <div className="topbar-actions">
            <button className="search-trigger" aria-label="Buscar no Fiora" onClick={() => find(true)}>
              <Search size={16} />
              <span>Buscar no Fiora</span>
              <kbd>/</kbd>
            </button>
            <span className="topbar-divider" />
            <NotificationBell />
            <Link
              to="/Configuracoes"
              className="profile-link"
              title={profile.name}
              aria-label={'Configurações de ' + profile.name}
            >
              <span className="profile-avatar">
                {profile.photo ? (
                  <img className="size-full object-cover" src={profile.photo} alt="" />
                ) : (
                  profile.name.slice(0, 1).toUpperCase()
                )}
              </span>
              <ChevronDown size={13} />
            </Link>
            <button className="icon-button" aria-label="Sair" title="Sair" onClick={leave} disabled={busy}>
              <LogOut size={16} />
            </button>
          </div>
        </header>
        <main id="main-content" className="main-content">
          {!ownHeader && (
            <PageHeader
              eyebrow={page.eyebrow ?? 'FIORA'}
              title={page.name}
              description={page.description ?? ''}
            >
              <PageActionsSlot />
            </PageHeader>
          )}
          {user.features.length > 0 && !user.seesProducts && <NoProducts />}
          <Outlet />
        </main>
        <footer className="app-footer">
          <span>Fiora. Se não tá no sistema, não saiu do almoxarifado.</span>
          <span>Feito por quem já contou seringa de madrugada</span>
        </footer>
      </div>
      <ModuleSearch items={items} searchOpen={search} setSearchOpen={find} />
    </div>
  )
}
