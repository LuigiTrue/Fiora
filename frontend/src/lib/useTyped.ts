import { useEffect, useRef, useState } from 'react'

/** Campo de texto que espera a digitação parar antes de mudar o endereço, e acompanha a limpeza feita por fora. */
export function useTyped(value: string, commit: (value: string) => void) {
  const [text, setText] = useState(value)
  const sent = useRef(value)
  const latest = useRef(commit)
  useEffect(() => { latest.current = commit })
  useEffect(() => {
    if (value === sent.current) return
    sent.current = value
    setText(value)
  }, [value])
  useEffect(() => {
    const next = text.trim()
    if (next === sent.current) return
    const timer = window.setTimeout(() => {
      sent.current = next
      latest.current(next)
    }, 300)
    return () => window.clearTimeout(timer)
  }, [text])
  return [text, setText] as const
}
