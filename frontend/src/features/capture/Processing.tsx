import { Circle, CircleAlert, CircleCheck, Clock, LockKeyhole, SkipForward } from 'lucide-react'
import { Spinner } from '@/components/ui/spinner'
import { Dialog, DialogContent, DialogDescription, DialogTitle } from '@/components/ui/dialog'
import { stages, type Result, type Stage, type Status } from './workflow'
import './processing.css'

const states = {
  pending: ['Pendente', Circle], running: ['Em processamento', Spinner], waiting: ['Aguardando confirmação', Clock],
  done: ['Concluída', CircleCheck], error: ['Erro', CircleAlert], skipped: ['Ignorada', SkipForward],
  unavailable: ['Ainda não disponível', LockKeyhole],
} as const

export function Steps({ result, capture }: { result?: Result; capture?: Status }) {
  return <ol aria-label="Processamento documental" className="nf-steps">
    {(Object.keys(stages) as Stage[]).map(id => {
      const status = (id === 'capture' && capture) || result?.steps[id].status ||
        (id !== 'quotes' ? 'pending' : 'unavailable')
      const [label, Icon] = states[status]
      return <li key={id} data-state={status}><Icon aria-hidden className="size-4" />
        <span>{stages[id]}<small>{label}</small></span></li>
    })}
  </ol>
}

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
