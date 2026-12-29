import { useRef, type ReactNode } from 'react'
import { ArrowRight, FileUp } from 'lucide-react'
import type { OpmeKind } from '@/api/opme'
import { Button } from '@/components/ui/button'
import { kindLabels, plain } from './names'
import { OpenFile, Progress } from './parts'
import type { ProcessState } from './useProcess'
import '@/features/capture/supporting/supporting.css'

export type StepProps = { flow: ProcessState; username: string; next?: () => void }

/** Rodapé de uma etapa: seguir adiante nunca depende de terminar a atual. */
export function NextStep({ next, children, primary }: { next?: () => void; children: string; primary?: boolean }) {
  return next ? <div className="opme-actions" data-next><Button variant={primary ? 'default' : 'outline'} onClick={next}>{children}<ArrowRight aria-hidden="true" /></Button></div> : null
}

/** Moldura de um documento: título, situação, o que já está salvo e o arquivo que a pasta tem mas o processo ainda não registrou. */
export function DocumentSection({ kind, flow, busy, problem, note, open, setOpen, adopt, children, done, change = 'Trocar arquivo' }: {
  kind: OpmeKind; flow: ProcessState; busy?: string; problem?: string; note?: ReactNode; open: boolean; setOpen: (open: boolean) => void
  /** Usa o arquivo desta natureza que já está na pasta. */
  adopt?: (file: File) => void; children: ReactNode; done?: ReactNode; change?: string }) {
  const doc = flow.process?.documents.find(d => d.kind === kind && d.name)
  const file = doc && flow.opened?.files.find(f => plain(f.name) === plain(doc.name))
  const local = !doc && flow.opened?.files.find(f => f.kind === kind)
  const finished = !!doc || !!done
  return <section className="sd-section" aria-labelledby={'opme-' + kind} aria-busy={!!busy}>
    <h3 id={'opme-' + kind}>{kindLabels[kind]}<small data-state={finished ? 'done' : undefined}>{doc ? doc.attached ? 'No cartão' : 'Na pasta' : done ? 'Dados na descrição' : 'Pendente'}</small></h3>
    {doc && <div className="opme-done"><span><strong>{doc.name}</strong>{!file && <small data-warning>Não está mais na pasta do paciente</small>}</span>
      {file && <OpenFile file={file.file}>Ver PDF</OpenFile>}
      {!doc.sent && <Button type="button" size="sm" variant="ghost" disabled={!!busy} aria-expanded={open} onClick={() => setOpen(!open)}>{open ? 'Manter arquivo' : change}</Button>}</div>}
    {!doc && done}
    {local && !open && !busy && adopt && <div className="opme-done"><span><strong>{local.name}</strong><small>Já está na pasta do paciente. Confira se é o documento certo.</small></span>
      <OpenFile file={local.file}>Ver PDF</OpenFile>
      <Button type="button" size="sm" variant="outline" disabled={!!busy || !flow.key} onClick={() => adopt(local.file)}>Usar arquivo</Button></div>}
    {(open || !finished) && children}
    <Progress busy={busy} problem={problem} note={note} />
  </section>
}

/** Botão que abre o seletor de um PDF do computador. */
export function PickPdf({ pick, disabled, children = 'Escolher PDF', label }: { pick: (file: File) => void; disabled?: boolean; children?: string; label: string }) {
  const input = useRef<HTMLInputElement>(null)
  return <><Button type="button" variant="ghost" size="sm" disabled={disabled} aria-label={children + ' · ' + label} onClick={() => input.current?.click()}><FileUp aria-hidden="true" />{children}</Button>
    <input ref={input} type="file" accept="application/pdf,.pdf" className="sr-only" tabIndex={-1} aria-hidden="true"
      onChange={e => { const file = e.target.files?.[0]; e.target.value = ''; if (file) pick(file) }} /></>
}
