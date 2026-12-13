import { useEffect, useState } from 'react'

// Tempo exclusivo da demonstração local. Dados disponíveis em produção são exibidos imediatamente.
const previewDelay = 2500

export function usePreviewLoading() {
  const [request, setRequest] = useState(0)
  const [completed, setCompleted] = useState(-1)
  useEffect(() => {
    if (!import.meta.env.DEV) return
    const timer = window.setTimeout(() => setCompleted(request), previewDelay)
    return () => window.clearTimeout(timer)
  }, [request])
  return {
    loading: import.meta.env.DEV && request !== completed,
    initial: import.meta.env.DEV && completed < 0,
    reload: () => setRequest(previous => previous + 1),
  }
}
