import { useState, type FormEvent, type ReactNode } from 'react'
import { Button } from '@/components/ui/button'
import { Dialog, DialogClose, DialogContent, DialogDescription, DialogTitle, DialogTrigger } from '@/components/ui/dialog'
import { Input } from '@/components/ui/input'

/**
 * Envio do PDF da SC, igual na aba de SCs, no grid das não importadas e em Vincular SC.
 * `send` rejeita com a mensagem que aparece no formulário; o diálogo fecha quando ele termina.
 */
export function SolicitationUpload({ trigger, title, description, submit = 'Ler e guardar', send }: {
  trigger: ReactNode; title: string; description: string; submit?: string; send: (file: File, quotation: string) => Promise<void>
}) {
  const [open, setOpen] = useState(false)
  const [file, setFile] = useState<File>()
  const [quotation, setQuotation] = useState('')
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)
  async function upload(event: FormEvent) {
    event.preventDefault()
    if (!file) return
    setBusy(true)
    setError('')
    try {
      await send(file, quotation)
      setOpen(false)
    } catch (e) { setError(e instanceof Error ? e.message : 'O PDF não foi lido. Tente de novo.') }
    finally { setBusy(false) }
  }
  return <Dialog open={open} onOpenChange={next => { if (busy) return; setOpen(next); if (next) { setFile(undefined); setQuotation(''); setError('') } }}>
    <DialogTrigger asChild>{trigger}</DialogTrigger>
    <DialogContent className="kit-dialog"><DialogTitle>{title}</DialogTitle>
      <DialogDescription>{description}</DialogDescription>
      <form className="kit-form" onSubmit={upload}><fieldset disabled={busy} className="poc-form">
        <label className="kit-field">Arquivo PDF<Input required type="file" accept="application/pdf,.pdf" onChange={e => setFile(e.target.files?.[0])} /></label>
        <label className="kit-field">Cotação (opcional)<Input inputMode="numeric" maxLength={7} pattern="[0-9]{7}" placeholder="7 dígitos" value={quotation}
          onChange={e => setQuotation(e.target.value.replace(/[^0-9]/g, ''))} aria-describedby="sol-quote-help" />
          <small id="sol-quote-help" className="po-caption">Se a SC já foi cotada, informe: a conferência da NF usa este número.</small></label>
        {error && <p role="alert" className="kit-error">{error}</p>}
        <footer className="kit-actions"><DialogClose asChild><Button type="button" variant="outline">Cancelar</Button></DialogClose>
          <Button type="submit" disabled={!file}>{busy ? 'Lendo o PDF…' : submit}</Button></footer>
      </fieldset></form>
    </DialogContent></Dialog>
}
