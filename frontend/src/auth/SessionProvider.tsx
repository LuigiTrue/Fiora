import { createContext, useCallback, useContext, useEffect, useRef, useState, type ReactNode } from 'react'
import { Brand } from '@/brand/Brand'
import { session, sessionRecheck, type Session } from '../api/client'

type SessionState = {
  user: Session | null
  refresh: () => Promise<void>
}
const SessionContext = createContext<SessionState | null>(null)

export function useSession() {
  const value = useContext(SessionContext)
  if (!value) throw new Error('Contexto de sessão indisponível.')
  return value
}

export function SessionProvider({ children }: { children: ReactNode }) {
  const [user, setUser] = useState<Session | null>(null)
  const [state, setState] = useState<'loading' | 'ready' | 'error'>('loading')
  const version = useRef(0)
  const refresh = useCallback(async () => {
    const current = ++version.current
    try {
      const next = await session()
      if (current === version.current) { setUser(next); setState('ready') }
    } catch {
      if (current === version.current) setState('error')
    }
  }, [])
  useEffect(() => {
    void refresh()
    window.addEventListener('focus', refresh)
    window.addEventListener(sessionRecheck, refresh)
    return () => {
      version.current++
      window.removeEventListener('focus', refresh)
      window.removeEventListener(sessionRecheck, refresh)
    }
  }, [refresh])

  if (state === 'loading') return <main className="fv-session fv-loading"><Brand /><p role="status">Verificando sessão…</p></main>
  if (state === 'error') return <main className="fv-session"><Brand /><p role="alert">Não deu pra confirmar sua sessão. Confere a conexão e tenta de novo.</p><button onClick={refresh}>Tentar novamente</button></main>
  return <SessionContext.Provider value={{ user, refresh }}>{children}</SessionContext.Provider>
}
