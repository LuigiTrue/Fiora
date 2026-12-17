import { useCallback, useState } from 'react'
import { useSession } from '@/auth/SessionProvider'

/**
 * Rascunhos do que foi digitado e ainda não foi confirmado, por usuário, neste navegador.
 * Cobrem a troca de tela no meio de um trabalho longo, como a revisão do pedido de compras. Expiram em 30 dias.
 */
const prefix = 'fiora:rascunho:'
const maxAge = 30 * 86_400_000
const keyOf = (username: string, name: string) => prefix + encodeURIComponent(username) + ':' + name
let purged = false

function purge() {
  if (purged) return
  purged = true
  for (let i = localStorage.length - 1; i >= 0; i--) {
    const key = localStorage.key(i)
    if (!key?.startsWith(prefix)) continue
    try {
      const { at } = JSON.parse(localStorage.getItem(key) ?? 'null') ?? {}
      if (typeof at !== 'number' || Date.now() - at > maxAge) localStorage.removeItem(key)
    } catch { localStorage.removeItem(key) }
  }
}

export function readDraft<T>(username: string, name: string): T | null {
  try {
    purge()
    const stored = JSON.parse(localStorage.getItem(keyOf(username, name)) ?? 'null')
    return stored && typeof stored.at === 'number' && Date.now() - stored.at <= maxAge ? stored.value as T : null
  } catch { return null }
}

export function writeDraft(username: string, name: string, value: unknown) {
  try { localStorage.setItem(keyOf(username, name), JSON.stringify({ at: Date.now(), value })) }
  catch { /* Sem espaço ou armazenamento bloqueado: o formulário segue em memória enquanto a tela estiver aberta. */ }
}

export function clearDraft(username: string, name: string) {
  try { localStorage.removeItem(keyOf(username, name)) } catch { /* Nada guardado. */ }
}

/**
 * Estado de formulário guardado como rascunho a cada alteração. `restored` indica que o formulário voltou de um rascunho;
 * `clear` apaga o rascunho depois de confirmar (ou descartar) e volta ao valor inicial.
 */
export function useDraft<T>(name: string, initial: T | (() => T)) {
  const username = useSession().user?.username ?? ''
  const [state, setState] = useState(() => {
    const stored = username ? readDraft<T>(username, name) : null
    return { value: stored ?? (typeof initial === 'function' ? (initial as () => T)() : initial), restored: stored != null }
  })
  const set = useCallback((next: T | ((current: T) => T)) => setState(current => {
    const value = typeof next === 'function' ? (next as (current: T) => T)(current.value) : next
    if (username) writeDraft(username, name, value)
    return { ...current, value }
  }), [username, name])
  const clear = useCallback((value: T) => {
    if (username) clearDraft(username, name)
    setState({ value, restored: false })
  }, [username, name])
  return { value: state.value, set, restored: state.restored, clear }
}
