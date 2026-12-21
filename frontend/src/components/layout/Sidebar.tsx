import { useEffect, useState, useRef, useLayoutEffect } from 'react'
import { Link } from 'react-router-dom'
import { modules, canCapture, capturePath, deliveriesPath, trackingPath } from '@/modules'
import type { Session } from '@/api/client'
import { Brand } from '@/brand/Brand'
import { moduleIcons } from './module-icons'
import {
  Boxes,
  ChevronRight,
  CircleHelp,
  LayoutDashboard,
  PanelLeftClose,
  PanelLeftOpen,
  Settings2,
  ShoppingCart,
  X,
  ArrowUpRight,
  Database,
  FileText,
  type LucideIcon,
} from 'lucide-react'

import { Input } from '@/components/ui/input'
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from '@/components/ui/dialog'

export function navigation(user: Pick<Session, 'canReadModules' | 'roles'>) {
  return [
    { to: '/Home', name: 'Visão geral', icon: LayoutDashboard, detail: 'Estoque, consumo e o que está acabando' },
    ...modules
      .filter(
        (m) =>
          !m.restricted ||
          (user.canReadModules && ((m.path !== capturePath && m.path !== trackingPath) || canCapture(user.roles))),
      )
      .map((m) => ({ to: m.path, name: m.name, detail: m.path, icon: moduleIcons[m.path] })),
  ]
}
/** `href` leva os filtros que a tela já tem; sem ele, o link é o caminho puro. */
type Items = (ReturnType<typeof navigation>[number] & { href?: string })[]

export function Sidebar({
  items,
  current: pathname,
  collapsed,
  mobile: mobileOpen,
  toggle,
  close,
  search,
}: {
  items: Items
  current: string
  collapsed: boolean
  mobile: boolean
  toggle: () => void
  close: () => void
  search: () => void
}) {
  const roots = [
    { name: 'Visão geral', paths: ['/Home'] },
    { name: 'Estoque', paths: ['/Estoque/Itens', '/StockAnalysis', '/DataUpdates'] },
    { name: 'Compras', paths: ['/PedidoCompras', deliveriesPath], icon: ShoppingCart },
    { name: 'Notas fiscais', paths: [trackingPath, capturePath], icon: FileText },
    { name: 'Reposição', paths: ['/Reposicao'] },
  ]
  const [expanded, expand] = useState<string>()
  const ref = useRef<HTMLElement>(null)
  useLayoutEffect(() => {
    if (mobileOpen) ref.current?.querySelector<HTMLButtonElement>('.mobile-close')?.focus()
  }, [mobileOpen])
  useEffect(() => {
    if (!mobileOpen) return
    function escape(event: KeyboardEvent) {
      if (event.key === 'Escape' && !document.querySelector('[role=dialog]')) close()
    }
    const desktop = matchMedia('(min-width: 641px)')
    window.addEventListener('keydown', escape)
    desktop.addEventListener('change', close)
    return () => {
      window.removeEventListener('keydown', escape)
      desktop.removeEventListener('change', close)
    }
  }, [mobileOpen, close])
  return (
    <>
      {mobileOpen && <button className="sidebar-scrim" aria-label="Fechar navegação" onClick={() => close()} />}
      <aside
        ref={ref}
        className={`app-sidebar ${mobileOpen ? 'mobile-open' : ''}`}
        aria-label="Navegação principal"
      >
        <div className="brand-row">
          <Link to="/Home" onClick={close} aria-label="Fiora — início">
            <Brand symbol={collapsed && !mobileOpen} />
          </Link>
          <button className="mobile-close icon-button" aria-label="Fechar menu" onClick={() => close()}>
            <X size={19} />
          </button>
        </div>
        <div className="workspace-label">
          <span className="workspace-icon">
            <Boxes size={18} />
          </span>
          <div>
            <strong>Almoxarifado</strong>
            <small>Menos labuta, menos sanhaço</small>
          </div>
        </div>
        <div className="sidebar-section-label">PRINCIPAL</div>
        <nav className="sidebar-nav">
          {roots.map(({ name, paths, icon }: { name: string; paths: string[]; icon?: LucideIcon }) => {
            const entries = paths.flatMap((path) => items.filter((item) => item.to === path))
            if (!entries.length) return null
            const { to } = entries[0]
            const Icon = icon ?? entries[0].icon
            const active = paths.includes(pathname)
            const visible = (expanded === undefined ? active : expanded === name) && (!collapsed || mobileOpen)
            const content = (
              <>
                <Icon size={19} strokeWidth={1.65} />
                <span>{name}</span>
                {to !== '/Home' && <ChevronRight className="nav-chevron" size={14} />}
              </>
            )
            const className = active ? 'nav-item is-active' : 'nav-item'
            return (
              <div className="nav-group" key={to}>
                {entries.length > 1 ? (
                  <button
                    type="button"
                    aria-expanded={visible}
                    aria-label={name}
                    className={className}
                    title={name}
                    onClick={() => {
                      if (collapsed && !mobileOpen) toggle()
                      expand(visible ? '' : name)
                    }}
                  >
                    {content}
                  </button>
                ) : (
                  <Link
                    to={to}
                    onClick={close}
                    aria-current={active ? 'page' : undefined}
                    aria-label={name}
                    title={name}
                    className={className}
                  >
                    {content}
                  </Link>
                )}
                {visible &&
                  entries.length > 1 &&
                  entries.map((item) => (
                    <Link
                      key={item.to}
                      to={item.href ?? item.to}
                      className="nav-child block"
                      aria-current={pathname === item.to ? 'page' : undefined}
                      onClick={() => {
                        expand(undefined)
                        close()
                      }}
                    >
                      <span />
                      {item.name}
                    </Link>
                  ))}
              </div>
            )
          })}
        </nav>
        <div className="sidebar-bottom">
          <div className="sidebar-section-label">SISTEMA</div>
          <Link
            to="/Configuracoes"
            onClick={close}
            className={`nav-item ${pathname === '/Configuracoes' ? 'is-active' : ''}`}
            title="Configurações"
          >
            <Settings2 size={19} strokeWidth={1.65} />
            <span>Configurações</span>
          </Link>
          <button
            className="nav-item"
            title="Ajuda e integração"
            onClick={() => {
              close()
              search()
            }}
          >
            <CircleHelp size={19} strokeWidth={1.65} />
            <span>Ajuda e navegação</span>
          </button>
          <div className="sidebar-note">
            <div className="note-heading">
              <Database size={15} /> Planilha solta, aqui não.
            </div>
            <p>Estoque, compras e notas num lugar só. A mágica agora é do Fiora.</p>
            <Link to="/Configuracoes" onClick={close}>
              Configurações <ArrowUpRight size={14} />
            </Link>
          </div>
          <button
            className="collapse-control"
            aria-label={collapsed ? 'Expandir navegação' : 'Recolher navegação'}
            onClick={() => toggle()}
          >
            {collapsed ? <PanelLeftOpen size={18} /> : <PanelLeftClose size={18} />}
            <span>Recolher menu</span>
          </button>
          <div className="sidebar-signature">Fiora · Almoxarifado</div>
        </div>
      </aside>
    </>
  )
}

export function ModuleSearch({
  items,
  searchOpen,
  setSearchOpen,
}: {
  items: Items
  searchOpen: boolean
  setSearchOpen: (open: boolean) => void
}) {
  const [query, setQuery] = useState('')
  useEffect(() => {
    function shortcut(event: KeyboardEvent) {
      if (
        document.querySelector('.mobile-open') ||
        event.key !== '/' ||
        event.ctrlKey ||
        event.metaKey ||
        event.altKey ||
        document.querySelector('[role=dialog]') ||
        (event.target instanceof HTMLElement &&
          (event.target.isContentEditable || event.target.matches('input,textarea,select')))
      )
        return
      event.preventDefault()
      setSearchOpen(true)
    }
    window.addEventListener('keydown', shortcut)
    return () => window.removeEventListener('keydown', shortcut)
  }, [setSearchOpen])
  const matches = items.filter((item) =>
    `${item.name} ${item.detail}`.toLocaleLowerCase('pt-BR').includes(query.toLocaleLowerCase('pt-BR')),
  )
  return (
    <Dialog open={searchOpen} onOpenChange={setSearchOpen}>
      <DialogContent className="fv-dialog-instant">
        <DialogHeader>
          <DialogTitle>Encontre seu caminho</DialogTitle>
          <DialogDescription>Busque um módulo ou uma área do Fiora.</DialogDescription>
        </DialogHeader>
        <Input
          aria-label="Buscar módulos"
          placeholder="Estoque, compras, documentos..."
          value={query}
          onChange={(event) => setQuery(event.target.value)}
        />
        <div className="module-results">
          {matches.map(({ to, name, detail, icon: Icon }) => (
            <Link key={to} to={to} onClick={() => setSearchOpen(false)}>
              <Icon size={20} />
              <div>
                <strong>{name}</strong>
                <small>{detail}</small>
              </div>
              <ArrowUpRight size={16} />
            </Link>
          ))}
          {matches.length === 0 && <p>Nenhum módulo com esse nome. Tenta “estoque”, “compras” ou “notas”.</p>}
        </div>
      </DialogContent>
    </Dialog>
  )
}
