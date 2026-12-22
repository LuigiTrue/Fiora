import type { ComponentProps, ReactNode } from 'react'
import { Dialog } from 'radix-ui'
import { ChevronRight, Search, X } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { step } from '@/api/productSettings'
import { count } from '@/lib/format'

export function SearchField({ label, value, change }: { label: string; value: string; change: (value:string)=>void }) {
  return <label className="cfg-search"><Search size={17} aria-hidden="true"/><Input type="search" aria-label={label} placeholder={label} value={value} onChange={e=>change(e.target.value)} /></label>
}
/** Painel lateral de edição. Escape fecha primeiro a lista da busca, quando ela está aberta. */
export function EditSheet({ name, detail, children, onClosed }: { name: string; detail: string; children: ReactNode; onClosed?: () => void }) {
  return <Dialog.Portal><Dialog.Overlay className="stk-overlay" /><Dialog.Content className="stk-sheet cfg-sheet" aria-describedby={undefined}
    onEscapeKeyDown={e => { if (document.activeElement?.getAttribute('aria-expanded') === 'true') e.preventDefault() }}
    onCloseAutoFocus={onClosed && (e => { e.preventDefault(); onClosed() })}>
    <header><div><p className="cfg-meta">{detail}</p><Dialog.Title>{name}</Dialog.Title></div>
      <Dialog.Close className="cfg-close" aria-label="Fechar edição"><X size={18} /></Dialog.Close></header>
    {children}
  </Dialog.Content></Dialog.Portal>
}

type EntryProps = { name: string; code: string; details: ReactNode; description: string; children: () => ReactNode; open: boolean; onOpenChange: (open: boolean) => void }
export function Entry({ name, code, details, description, children, open, onOpenChange }: EntryProps) {
  return <Dialog.Root open={open} onOpenChange={onOpenChange}><li><Dialog.Trigger asChild><EntryRow name={name} code={code}>{details}</EntryRow></Dialog.Trigger></li>
    <EditSheet name={name} detail={`${description} · ${code}`}>{children()}</EditSheet></Dialog.Root>
}
/** Linha que abre o painel de edição. */
export function EntryRow({ name, code, children, ...button }: { name: string; code: string; children: ReactNode } & ComponentProps<'button'>) {
  return <button type="button" className="cfg-entry" aria-label={'Editar ' + name} {...button}><span className="cfg-name"><strong>{name}</strong><small>{code}</small></span>
    {children}<ChevronRight className="cfg-chevron" size={18} aria-hidden="true" /></button>
}

/** Fim de uma lista carregada aos poucos: quanto está na tela e o botão que busca mais. No teto da API, a saída é a busca. */
export function More({ shown, total, limit, busy, more }: { shown: number; total: number; limit: number; busy: boolean; more: (limit: number) => void }) {
  if (shown >= total) return null
  const ceiling = limit >= maximum
  return <div className="cfg-more"><p className="cfg-meta" role="status">Mostrando {count(shown)} de {count(total)}.{ceiling && ' Use a busca para achar os outros.'}</p>
    {!ceiling && <Button type="button" variant="outline" size="sm" disabled={busy} onClick={() => more(Math.min(limit + step, maximum))}>{busy ? 'Buscando…' : 'Mostrar mais'}</Button>}</div>
}
const maximum = 1000

export function matches(query: string, ...fields: string[]) {
  const normalize = (text: string) => text.normalize('NFD').replace(/[\u0300-\u036f]/g,'').toLocaleLowerCase('pt-BR')
  return normalize(fields.join(' ')).includes(normalize(query.trim()))
}
