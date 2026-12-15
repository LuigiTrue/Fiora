import { useState, type ReactNode } from 'react'
import { ApiError } from '@/api/client'
import { Button } from '@/components/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogTitle } from '@/components/ui/dialog'
import { Skeleton } from '@/components/ui/skeleton'

export const money = (n?: number | null) => n == null ? 'A conferir' : n.toLocaleString('pt-BR',{ style: 'currency', currency: 'BRL' })
export const date = (s?: string | null) => s ? s.slice(0,10).split('-').reverse().join('/') : '—'
export const stamp = (s?: string | null) => s ? new Date(s).toLocaleString('pt-BR',{dateStyle:'short', timeStyle:'short'}) : 'Ainda não realizada'
export const problem = (e: unknown) => e instanceof ApiError ? e.message : 'Aiiiim luiginho… o servidor não respondeu. Confere a conexão e tenta de novo.'
export const priorities = ['Vencida','Crítica','Alta','Moderada','Normal','Indeterminada']
export const kinds = ['NF assinada','Contrato','Número da cotação','Cotação','Pagamento','Boleto','Cartão','Identificação','Situação fiscal']

export function Select({label,options,value,onChange,placeholder}: {
  label:string; options:string[]; value?:string|null; onChange:(v:string)=>void; placeholder?:string
}) {
  return <label>{label}<select value={value ?? ''} onChange={e=>onChange(e.target.value)}>
    {placeholder && <option value="">{placeholder}</option>}
    {options.map(v=><option key={v}>{v}</option>)}
  </select></label>
}

export function Modal({title,description,close,children,busy=false}: {
  title:string; description:string; close:()=>void; children:ReactNode; busy?:boolean
}) {
  return <Dialog open onOpenChange={open=>{ if (!open && !busy) close() }}>
    <DialogContent showCloseButton={!busy} onInteractOutside={e=>e.preventDefault()}
      className="track grid max-h-[93dvh] grid-cols-[minmax(0,1fr)] grid-rows-[auto_minmax(0,1fr)] gap-0 overflow-hidden p-0 sm:max-w-3xl">
      <header className="border-b border-border px-5 py-4 pr-12">
        <DialogTitle>{title}</DialogTitle>
        <DialogDescription className="mt-1 mb-0 wrap-anywhere">{description}</DialogDescription>
      </header>
      <div className="grid min-w-0 gap-4 overflow-auto p-5" aria-busy={busy}>{children}</div>
    </DialogContent>
  </Dialog>
}

export function Loading() {
  return <div className="grid gap-3" role="status" aria-label="Juntando os cartões do Trello…">
    <Skeleton className="h-10 w-1/2"/><div className="grid grid-cols-2 gap-3 md:grid-cols-4">
      {[1,2,3,4].map(i=><Skeleton key={i} className="h-24"/>)}</div>
    <Skeleton className="h-60"/>
  </div>
}

export function Share({text,close}:{text:string; close:()=>void}) {
  const [feedback,setFeedback]=useState('')
  return <Modal title="Lista do que falta" description="Pronta pra colar no Trello ou no grupo. Dá uma lida antes de mandar." close={close}>
    {text ? <><textarea aria-label="Lista do que falta" readOnly rows={12} value={text}/>
      <div className="flex flex-wrap items-center justify-end gap-3"><span role="status">{feedback}</span>
        <Button onClick={async()=>{try { await navigator.clipboard.writeText(text); setFeedback('Copiado. Agora é com o Trello.') }
          catch {setFeedback('O navegador não deixou copiar. Seleciona o texto e copia na mão.')} }}>Copiar texto</Button></div></> : 'Sem novidade: nada faltando nos filtros atuais.'}
  </Modal>
}
