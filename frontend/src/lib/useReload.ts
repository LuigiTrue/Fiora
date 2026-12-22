import { useEffect, useState } from 'react'
import { useLatest } from './useLatest'
import { useServiceRead } from './useServiceRead'

/**
 * Leitura de lista que muda de recorte ou é refeita depois de gravar: o resultado anterior fica na tela até o novo chegar,
 * e `reload` termina só quando ele chega. Como em `useServiceRead`, `read` fica estável enquanto o recorte for o mesmo.
 */
export function useReload<T>(read: (signal: AbortSignal) => Promise<T>) {
  const { data, error, loading, retry } = useServiceRead(read)
  const [fresh, setFresh] = useState<{ read: typeof read; data: T }>()
  const value = useLatest(fresh?.read === read ? fresh.data : data)
  async function reload() {
    try {
      const next = await read(new AbortController().signal)
      setFresh({ read, data: next })
    } catch {
      setFresh(undefined)
      retry()
    }
  }
  return { value, error, loading, retry, reload }
}

/** O texto digitado, entregue quando a digitação para. Vazio vale na hora. */
export function useSettled(text: string, delay = 250) {
  const [settled, setSettled] = useState(text)
  useEffect(() => {
    const timer = window.setTimeout(() => setSettled(text), text ? delay : 0)
    return () => window.clearTimeout(timer)
  }, [text, delay])
  return settled
}
