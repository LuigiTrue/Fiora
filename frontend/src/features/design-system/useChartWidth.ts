import { useEffect, useRef, useState } from 'react'

export function useChartWidth() {
  const ref = useRef<HTMLDivElement>(null)
  const [width,setWidth] = useState(480)
  useEffect(() => {
    const el = ref.current
    if (!el) return
    const resize = new ResizeObserver(([entry]) => setWidth(Math.max(200, Math.floor(entry.contentRect.width))))
    resize.observe(el)
    return () => resize.disconnect()
  }, [])
  return { ref, width }
}
