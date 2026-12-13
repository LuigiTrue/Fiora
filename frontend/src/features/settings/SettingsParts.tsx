import { useState, type ReactNode } from 'react'
import { Dialog } from 'radix-ui'
import { ChevronRight, Search, X } from 'lucide-react'
import { Input } from '@/components/ui/input'

export function SearchField({ label, value, change }: { label: string; value: string; change: (value:string)=>void }) {
  return <label className="cfg-search"><Search size={17} aria-hidden="true"/><Input type="search" aria-label={label} placeholder={label} value={value} onChange={e=>change(e.target.value)} /></label>
}
type EntryProps = { name:string; code:string; details: ReactNode; description:string; children:(close:()=>void)=>ReactNode; open?:boolean; onOpenChange?:(open:boolean)=>void }
export function Entry({name,code,details,description,children,...control}:EntryProps) {
  const [own,setOwn]=useState(false)
  const open=control.open ?? own, setOpen=control.onOpenChange ?? setOwn
  return <Dialog.Root open={open} onOpenChange={setOpen}><li><Dialog.Trigger asChild>
    <button className="cfg-entry" aria-label={'Editar '+name}><span className="cfg-name"><strong>{name}</strong><small>{code}</small></span>
    {details}<ChevronRight className="cfg-chevron" size={18} aria-hidden="true"/></button></Dialog.Trigger></li>
    <Dialog.Portal><Dialog.Overlay className="stk-overlay"/><Dialog.Content className="stk-sheet cfg-sheet" aria-describedby={undefined}>
      <header><div><p className="cfg-meta">{description} · {code}</p><Dialog.Title>{name}</Dialog.Title></div>
      <Dialog.Close className="cfg-close" aria-label="Fechar edição"><X size={18}/></Dialog.Close></header>
      {children(()=>setOpen(false))}
    </Dialog.Content></Dialog.Portal></Dialog.Root>
}

export function matches(query: string, ...fields: string[]) {
  const normalize = (text: string) => text.normalize('NFD').replace(/[\u0300-\u036f]/g,'').toLocaleLowerCase('pt-BR')
  return normalize(fields.join(' ')).includes(normalize(query.trim()))
}
