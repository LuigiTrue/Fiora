import { useEffect, useRef, useState } from 'react'
import type { PDFDocumentProxy } from 'pdfjs-dist'
import { Copy, ExternalLink } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { ApiError } from '@/api/client'
import type { Person, Receipt } from '@/api/autentique'
import { checkSupporting, sendSupporting, supportingRegistered, type SupportingBox, type SupportingKind } from '@/api/supporting'
import { stamp } from '@/lib/format'

export type Sending = { key: string; sandbox: boolean; signer: Person; title: string }
export type Delivery = { receipt?: Receipt; error?: string; uncertain?: boolean }
const uncertainMessage = 'O envio ainda não foi confirmado. Use Conferir envio antes de tentar de novo.'

// Mensagem legível para falhas de rede, da API ou de leitura local.
export function failure(error: unknown, fallback: string) {
  if (error instanceof ApiError) return error.message
  if (error instanceof Error && error.constructor === Error) return error.message
  return fallback
}

// Uma operação por vez em cada seção, com cancelamento ao fechar e tempo limite.
export function useRun() {
  const active = useRef<AbortController | null>(null)
  const [busy, setBusy] = useState('')
  const [problem, setProblem] = useState('')
  useEffect(() => () => { active.current?.abort(); active.current = null }, [])
  async function run(title: string, work: (signal: AbortSignal) => Promise<void>, seconds = 90, fallback = 'A operação não foi concluída. Tente novamente.') {
    if (active.current) return false
    const controller = new AbortController()
    active.current = controller
    const signal = AbortSignal.any([controller.signal, AbortSignal.timeout(seconds * 1000)])
    setBusy(title)
    setProblem('')
    try { await work(signal); return true }
    catch (error) {
      if (controller.signal.aborted) return false
      setProblem(signal.aborted ? 'Tempo esgotado. Tente novamente.' : failure(error, fallback))
      return false
    } finally {
      if (active.current === controller) { active.current = null; setBusy('') }
    }
  }
  return { busy, setBusy, problem, setProblem, run }
}

export function usePdf(data?: Uint8Array<ArrayBuffer>) {
  const [doc, setDoc] = useState<PDFDocumentProxy>()
  const [error, setError] = useState('')
  useEffect(() => {
    setDoc(undefined)
    setError('')
    if (!data) return
    let active = true
    let opened: PDFDocumentProxy | undefined
    const controller = new AbortController()
    import('../attestation/pdf').then(({ openPdf }) => openPdf(data, controller.signal))
      .then(value => { opened = value.pdf; if (active) setDoc(value.pdf); else void value.pdf.destroy() })
      .catch(() => { if (active) setError('Não foi possível abrir o PDF para mostrar a página.') })
    return () => { active = false; controller.abort(); if (opened) void opened.destroy() }
  }, [data])
  return { doc, error }
}

// Envio com um só signatário. Conflito ou resposta incerta passam pela conferência do registro.
export async function deliver(kind: SupportingKind, pdf: Uint8Array<ArrayBuffer>, input: Sending, box: SupportingBox,
  signal: AbortSignal): Promise<Delivery> {
  try {
    const receipt = await sendSupporting(pdf, { kind, ...input, box }, signal)
    return receipt.status === 'sent' ? { receipt } : { receipt, error: uncertainMessage, uncertain: true }
  } catch (error) {
    if (error instanceof ApiError && error.status === 422) {
      const previous = await supportingRegistered(kind, input.key, signal).catch(() => undefined)
      if (previous?.status === 'sent' && previous.sandbox === input.sandbox) return { receipt: previous }
    }
    const definitive = error instanceof ApiError && [400, 401, 403, 413, 415, 422].includes(error.status)
    return { error: failure(error, uncertainMessage), uncertain: !definitive }
  }
}

export async function confirmDelivery(kind: SupportingKind, key: string, sandbox: boolean, signal: AbortSignal): Promise<Delivery> {
  try {
    const receipt = await checkSupporting(kind, key, sandbox, signal)
    return receipt.status === 'sent' ? { receipt } : { receipt, error: uncertainMessage, uncertain: true }
  } catch (error) {
    if (error instanceof ApiError && error.status === 404) return { error: 'Nenhum envio encontrado. Envie o documento novamente.' }
    return { error: failure(error, uncertainMessage), uncertain: true }
  }
}

export function ReceiptLine({ receipt }: { receipt: Receipt }) {
  const [message, setMessage] = useState('')
  const link = receipt.signers.find(s => s.link)?.link
  async function copy(text: string) {
    try { await navigator.clipboard.writeText(text); setMessage('Link copiado.') }
    catch { setMessage('O navegador bloqueou a cópia. Selecione o link e copie manualmente.') }
  }
  return <div className="grid min-w-0 gap-2 rounded-lg bg-muted px-3 py-2">
    <div className="grid min-w-0 gap-0.5 wrap-anywhere">
      <strong>Enviada para assinatura · {receipt.sandbox ? 'Sandbox' : 'Produção'}</strong>
      <span className="text-sm text-muted-foreground">{receipt.title} · ID {receipt.documentId} · {stamp(receipt.sentAt)}</span>
      {link && <span className="select-all text-xs text-(--action-ink)">{link}</span>}
    </div>
    <div className="flex flex-wrap gap-2">
      {link && <Button type="button" variant="outline" size="sm" onClick={() => void copy(link)}><Copy />Copiar link do recebimento</Button>}
      {receipt.documentUrl && <Button type="button" variant="ghost" size="sm" asChild>
        <a href={receipt.documentUrl} target="_blank" rel="noopener noreferrer"><ExternalLink />Documento no Autentique</a></Button>}
    </div>
    {message && <span role="status" className="text-sm text-muted-foreground">{message}</span>}
  </div>
}

export const pageList = (count: number) => Array.from({ length: count }, (_, i) => i + 1)
