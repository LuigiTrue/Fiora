import { useState } from 'react'

/** Mantém o último resultado na tela enquanto a consulta seguinte não chega, sem piscar o Skeleton. */
export function useLatest<T>(value: T | undefined) {
  const [latest, setLatest] = useState<T | undefined>(value)
  if (value !== undefined && value !== latest) setLatest(value)
  return value !== undefined ? value : latest
}
