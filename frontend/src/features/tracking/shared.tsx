import type { ReactNode } from 'react'
import { ApiError } from '@/api/client'
import { Dialog, DialogContent, DialogDescription, DialogTitle } from '@/components/ui/dialog'
import { stamp as formatStamp } from '@/lib/format'

export const date = (s?: string | null) => s ? s.slice(0,10).split('-').reverse().join('/') : '—'
export const stamp = (s?: string | null) => formatStamp(s, 'Ainda não realizada')
export const problem = (e: unknown) => e instanceof ApiError ? e.message : 'Aiiiim luiginho… o servidor não respondeu. Confere a conexão e tenta de novo.'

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
