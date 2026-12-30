import type { ReactNode } from 'react'
import { Link } from 'react-router-dom'
import { ArrowLeft, CircleCheck, CircleDashed, ExternalLink, FolderOpen, Hourglass, LockKeyholeOpen, PenLine, type LucideIcon } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { Spinner } from '@/components/ui/spinner'
import { Empty } from '@/features/home-dashboard/parts'
import type { Status } from './rows'
import type { FolderState } from './useFolder'
import '@/features/product/status.css'
import './opme.css'

export const statuses: Record<Status, { label: string; tone: 'neutral' | 'warning' | 'regular' | 'progress'; icon: LucideIcon }> = {
  naoiniciado: { label: 'Não iniciado', tone: 'neutral', icon: CircleDashed },
  andamento: { label: 'Em andamento', tone: 'warning', icon: PenLine },
  aguardando: { label: 'Aguardando assinaturas', tone: 'progress', icon: Hourglass },
  finalizado: { label: 'Finalizado', tone: 'regular', icon: CircleCheck },
}
export const statusOrder: Status[] = ['naoiniciado', 'andamento', 'aguardando', 'finalizado']

export function StatusTag({ status, count }: { status: Status; count?: string }) {
  const { label, tone, icon: Icon } = statuses[status]
  return <span className="pd-status" data-tone={tone} data-size="sm"><Icon size={13} aria-hidden="true" />
    <span>{count && <strong>{count} </strong>}{count ? label.toLowerCase() : <strong>{label}</strong>}</span></span>
}

export function BackLink({ to, children }: { to: string; children: ReactNode }) {
  return <Link className="opme-back" to={to}><ArrowLeft size={15} aria-hidden="true" />{children}</Link>
}

export type Stage = { id: string; label: string; text: string; tone: 'done' | 'part' | 'none'; Icon: LucideIcon }
/** Faixa com o ponto em que está cada documento da nota, no OPME e na Captura. */
export function StageList({ label, stages }: { label: string; stages: Stage[] }) {
  return <ul className="opme-docs" aria-label={label}>{stages.map(({ id, label, text, tone, Icon }) =>
    <li key={id} data-tone={tone}><Icon size={16} aria-hidden="true" /><span><strong>{label}</strong><small>{text}</small></span></li>)}</ul>
}

/** Mensagem de andamento ou de problema de uma seção; o leitor de tela anuncia as duas. */
export function Progress({ busy, problem, note }: { busy?: string; problem?: string; note?: ReactNode }) {
  if (!busy && !problem && !note) return null
  return <p role={problem && !busy ? 'alert' : 'status'} className="opme-progress" data-problem={(!!problem && !busy) || undefined}>
    {busy && <Spinner />}<span>{busy || problem || note}</span></p>
}

/** Abre um PDF local em outra aba, sem enviar nada. */
export function OpenFile({ file, children }: { file: Blob; children: ReactNode }) {
  return <Button type="button" size="sm" variant="ghost" onClick={() => {
    const url = URL.createObjectURL(file.type === 'application/pdf' ? file : new Blob([file], { type: 'application/pdf' }))
    window.open(url, '_blank', 'noopener')
    setTimeout(() => URL.revokeObjectURL(url), 60_000)
  }}><ExternalLink aria-hidden="true" />{children}</Button>
}

/** Escolha ou autorização da pasta do OPME. Sem ela, as telas mostram só o que o Fiora já registrou. */
export function FolderNotice({ state, purpose }: { state: FolderState; purpose: string }) {
  if (state.access === 'pronta' || state.access === 'verificando') return null
  const locked = state.access === 'bloqueada'
  return <section className="stk-panel opme-folder" aria-label="Pasta do OPME">
    <Empty icon={locked ? LockKeyholeOpen : FolderOpen}
      title={state.access === 'indisponivel' ? 'Este navegador não abre pastas do computador' : locked ? 'Libere a pasta ' + state.folder?.name : 'Escolha a pasta do OPME'}>
      {state.access === 'indisponivel' ? 'Abra o Fiora no Chrome ou no Edge, em HTTPS, para ler e gravar os documentos.' : locked ? 'O navegador pede a autorização de novo a cada sessão.' : purpose}</Empty>
    {state.access !== 'indisponivel' && <div className="opme-actions" data-align="center">
      {locked && <Button onClick={() => void state.authorize()}><LockKeyholeOpen aria-hidden="true" />Autorizar pasta</Button>}
      <Button variant={locked ? 'outline' : 'default'} onClick={() => void state.choose()}><FolderOpen aria-hidden="true" />{locked ? 'Trocar pasta' : 'Selecionar pasta'}</Button>
    </div>}
    <Progress problem={state.problem} />
  </section>
}
