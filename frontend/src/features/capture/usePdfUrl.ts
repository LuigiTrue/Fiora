import { useEffect, useState } from 'react'
import type { Documents } from './documents'

/** Endereço local de um PDF em memória, liberado quando o arquivo muda ou a tela fecha. */
export function usePdfUrl(data?: Documents['pdf']) {
  const [preview, setPreview] = useState<{ data: Documents['pdf']; url: string }>()
  useEffect(() => {
    if (!data) {
      setPreview(undefined)
      return
    }
    const url = URL.createObjectURL(new Blob([data], { type: 'application/pdf' }))
    setPreview({ data, url })
    return () => URL.revokeObjectURL(url)
  }, [data])
  return preview && preview.data === data ? preview.url : undefined
}
