import { createContext, use, useState, type ReactNode } from 'react'
import { createPortal } from 'react-dom'

const Slot = createContext<{ slot: HTMLElement | null; setSlot: (element: HTMLElement | null) => void } | null>(null)

/** Guarda o espaço dos botões do cabeçalho, para a tela preencher sem escrever outro título. */
export function PageActionsProvider({ children }: { children: ReactNode }) {
  const [slot, setSlot] = useState<HTMLElement | null>(null)
  return <Slot value={{ slot, setSlot }}>{children}</Slot>
}

/** Lugar dos botões dentro do PageHeader. Só o Shell usa. */
export function PageActionsSlot() {
  return <div className="page-actions-slot" ref={use(Slot)?.setSlot} />
}

/** Botões da tela ao lado do título: <PageActions><Button>Novo pedido</Button></PageActions>. */
export function PageActions({ children }: { children: ReactNode }) {
  const slot = use(Slot)?.slot
  return slot ? createPortal(children, slot) : null
}
