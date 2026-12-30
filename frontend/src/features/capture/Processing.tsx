import { Dialog, DialogContent, DialogDescription, DialogTitle } from '@/components/ui/dialog'
import './processing.css'

export function Working({ title }: { title: string }) {
  return <div className="nf-working" role="status"><strong>{title}</strong></div>
}

export function Processing({ title }: { title: string }) {
  return <Dialog open><DialogContent showCloseButton={false} onEscapeKeyDown={e => e.preventDefault()}
    onInteractOutside={e => e.preventDefault()}>
    <DialogTitle className="sr-only">Processamento documental</DialogTitle>
    <DialogDescription className="sr-only">{title}</DialogDescription>
    <Working title={title} />
  </DialogContent></Dialog>
}
