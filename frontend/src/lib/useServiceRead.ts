import { useEffect, useState } from 'react'

/** O chamador mantém a função estável enquanto os parâmetros da consulta forem os mesmos. */
export function useServiceRead<T>(read: (signal: AbortSignal) => Promise<T>, enabled = true) {
  const [revision, setRevision] = useState(0)
  const [result, setResult] = useState<{ read: typeof read; revision: number; data?: T; error?: string }>()
  useEffect(() => {
    if (!enabled) return
    const controller = new AbortController()
    read(controller.signal).then(data => {
      if (!controller.signal.aborted) setResult({ read, revision, data })
    }).catch(error => {
      if (!controller.signal.aborted) setResult({ read, revision, error: error instanceof Error ? error.message : 'Falha na consulta.' })
    })
    return () => controller.abort()
  }, [read, revision, enabled])
  const current = result?.read === read && result.revision === revision ? result : undefined
  return { loading: !current, data: current?.data, error: current?.error, retry: () => setRevision(n => n + 1) }
}
