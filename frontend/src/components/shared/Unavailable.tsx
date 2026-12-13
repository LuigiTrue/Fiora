import type { ReactNode } from 'react'

/** Painel para recursos sem serviço no backend: informa a indisponibilidade em vez de exibir dados. */
export function Unavailable({ title, children }: { title?: string; children: ReactNode }) {
  return <section className="stk-panel">{title && <h2>{title}</h2>}<p className="stk-caption">{children}</p></section>
}
