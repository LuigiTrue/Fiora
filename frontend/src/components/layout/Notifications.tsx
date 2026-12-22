import { createContext, useCallback, useContext, useRef, useState, type ReactNode } from 'react'
import { Popover, Toast } from 'radix-ui'
import { Bell, CircleAlert, X } from 'lucide-react'
import { playErrorSound } from '@/lib/errorSound'

type NoticeTone = 'info' | 'error'
type Notice = { id: number; message: string; tone: NoticeTone; at: Date }
type Notifications = {
  notices: Notice[]
  markRead: () => void
  read: number
  notify: (message: string, tone?: NoticeTone) => void
}
const NotificationsContext = createContext<Notifications | null>(null)

export function useNotifications() {
  const value = useContext(NotificationsContext)
  if (!value) throw new Error('Central de notificações indisponível.')
  return value
}

export function NotificationsProvider({ children }: { children: ReactNode }) {
  const [notices, setNotices] = useState<Notice[]>([])
  const sequence = useRef(0)
  const latest = notices[0]
  const [read, setRead] = useState(0)
  const markRead = () => setRead(sequence.current)
  const notify = useCallback((message: string, tone: NoticeTone = 'info') => {
    const notice = { id: ++sequence.current, message, tone, at: new Date() }
    setNotices(previous => [notice, ...previous].slice(0, 12))
    if (tone === 'error') playErrorSound()
  }, [])
  const Icon = latest?.tone === 'error' ? CircleAlert : Bell
  return <NotificationsContext.Provider value={{ notices, notify, read, markRead }}>
    <Toast.Provider label="Notificação" swipeDirection="right">{children}
      {latest && latest.id > read && <Toast.Root key={latest.id} className="fv-notice-toast" data-tone={latest.tone} duration={latest.tone === 'error' ? 6500 : 4000}>
        <Icon size={16} aria-hidden="true" /><Toast.Title>{latest.tone === 'error' && <strong>Erro. </strong>}{latest.message}</Toast.Title>
        <Toast.Close aria-label="Fechar notificação"><X size={15} /></Toast.Close>
      </Toast.Root>}
      <Toast.Viewport className="fv-notice-viewport" label="Notificações recentes ({hotkey})" />
    </Toast.Provider>
  </NotificationsContext.Provider>
}

export function NotificationBell() {
  const { notices, read, markRead } = useNotifications()
  const unread = notices.filter(n => n.id > read).length
  return <Popover.Root onOpenChange={open => { if (open) markRead() }}>
    <Popover.Trigger asChild><button className="fv-bell icon-button" aria-label={unread ? 'Notificações, ' + unread + ' não lidas' : 'Notificações'} title="Notificações">
      <Bell size={16} aria-hidden="true" />{unread > 0 && <span aria-hidden="true" />}
    </button></Popover.Trigger>
    <Popover.Portal><Popover.Content className="fv-notice-panel" align="end" sideOffset={8} collisionPadding={12} aria-label="Notificações da sessão">
      <header><h2>Notificações</h2><Popover.Close aria-label="Fechar central de notificações"><X size={16} /></Popover.Close></header>
      {notices.length ? <ul>{notices.map(n => <li key={n.id}><span>{n.message}</span>
        <time dateTime={n.at.toISOString()}>{n.at.toLocaleTimeString('pt-BR', {hour:'2-digit', minute:'2-digit'})}</time></li>)}</ul> : <p>Sem novidade por aqui.</p>}
    </Popover.Content></Popover.Portal>
  </Popover.Root>
}
