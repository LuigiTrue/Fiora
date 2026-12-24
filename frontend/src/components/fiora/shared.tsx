import type { MouseEvent, ReactNode } from 'react'
import type { LucideIcon } from 'lucide-react'
import { Link } from 'react-router-dom'
import { useAccess } from '@/auth/SessionProvider'
import { Card } from '@/components/ui/card'

/** Cabeçalho das telas, igual ao da referência: sobretítulo, título e uma linha de descrição; ações à direita, uma embaixo da outra. */
export function PageHeader({ eyebrow, title, description, children }: { eyebrow: string; title: string; description: string; children?: ReactNode }) {
  return (
    <div className="page-heading">
      <div className="min-w-0">
        <p className="eyebrow">{eyebrow}</p>
        <h1>{title}</h1>
        <p className="page-description">{description}</p>
      </div>
      <div className="page-actions">{children}</div>
    </div>
  )
}

export function StatCard({
  title,
  value,
  exact,
  unit,
  description,
  icon: Icon,
  tone,
  href,
  onNavigate,
}: {
  title: string
  value: string
  /** Valor completo no title, quando o número do cartão está abreviado. */
  exact?: string
  /** Unidade ao lado do número, como na referência ("12 produtos"). */
  unit?: ReactNode
  description: string
  icon: LucideIcon
  /** Ponto de estado na legenda; o texto continua dizendo o estado. */
  tone?: 'critical' | 'warning' | 'regular'
  /** Com href, o cartão vira atalho para o bloco (`#âncora`) ou a tela que detalha o número; sem acesso à tela, fica só o número. */
  href?: string
  onNavigate?: (event: MouseEvent<HTMLAnchorElement>) => void
}) {
  const { opens } = useAccess()
  const card = (
    <Card className="stat-card">
      <div className="stat-top">
        <span>{title}</span>
        <Icon size={20} strokeWidth={1.7} aria-hidden="true" />
      </div>
      <div className="stat-value">
        <span data-long={value.length > 10} title={exact}>{value}</span>
        {unit && <small>{unit}</small>}
      </div>
      <div className="stat-description">
        <span className="neutral-dot" data-tone={tone} />
        {description}
      </div>
    </Card>
  )
  if (!href || !opens(href)) return card
  return href.startsWith('#') ? <a className="stat-link" href={href} onClick={onNavigate}>{card}</a>
    : <Link className="stat-link" to={href} onClick={onNavigate}>{card}</Link>
}

export function SectionPanel({
  id,
  title,
  description,
  action,
  children,
  className = '',
}: {
  /** Âncora do bloco: o título recebe `${id}-title` e aceita foco programático (atalhos que levam ao bloco). */
  id?: string
  title: string
  description?: string
  action?: ReactNode
  children: ReactNode
  className?: string
}) {
  return (
    <Card id={id} role={id ? 'region' : undefined} aria-labelledby={id && id + '-title'} className={`section-panel ${className}`}>
      <div className="section-heading">
        <div className="min-w-0">
          <h2 id={id && id + '-title'} tabIndex={id ? -1 : undefined}>{title}</h2>
          {description && <p>{description}</p>}
        </div>
        {action}
      </div>
      {children}
    </Card>
  )
}
