import type { ReactNode } from 'react'
import type { LucideIcon } from 'lucide-react'
import { LogisticsIllustration } from './logistics-illustration'

/**
 * Banner terracota de abertura, igual ao da Visão geral de referência. Vem logo abaixo do `PageHeader`, que guarda o `h1`,
 * e recebe no máximo um botão. `index` é só decoração e some no celular.
 */
export function PageBanner({ icon: Icon, context, title, description, index, children }: {
  icon: LucideIcon; context: string; title: ReactNode; description: ReactNode; index?: string; children?: ReactNode
}) {
  return (
    <section className="dashboard-banner">
      <div className="banner-copy">
        <div className="banner-context"><Icon size={16} strokeWidth={1.6} aria-hidden="true" /> {context}</div>
        <h2>{title}</h2>
        <p>{description}</p>
        {children}
      </div>
      <LogisticsIllustration />
      {index && <div className="banner-index" aria-hidden="true">{index}</div>}
    </section>
  )
}
