import type { ReactNode } from 'react'
import type { LucideIcon } from 'lucide-react'
import { Card } from '@/components/ui/card'

export function PageHeader({
  eyebrow,
  title,
  description,
  children,
}: {
  eyebrow: string
  title: string
  description?: string
  children?: ReactNode
}) {
  return (
    <div className="page-heading">
      <div className="min-w-0">
        <p className="eyebrow">{eyebrow}</p>
        <h1>{title}</h1>
        {description && <p className="page-description">{description}</p>}
      </div>
      <div className="page-actions">{children}</div>
    </div>
  )
}

export function StatCard({
  title,
  value,
  description,
  icon: Icon,
}: {
  title: string
  value: string
  description: string
  icon: LucideIcon
}) {
  return (
    <Card className="stat-card">
      <div className="stat-top">
        <span>{title}</span>
        <Icon size={20} strokeWidth={1.7} />
      </div>
      <div className="stat-value">
        <span data-long={value.length > 10}>{value}</span>
      </div>
      <div className="stat-description">
        <span className="neutral-dot" />
        {description}
      </div>
    </Card>
  )
}

export function SectionPanel({
  title,
  description,
  action,
  children,
  className = '',
}: {
  title: string
  description?: string
  action?: ReactNode
  children: ReactNode
  className?: string
}) {
  return (
    <Card className={`section-panel ${className}`}>
      <div className="section-heading">
        <div className="min-w-0">
          <h2>{title}</h2>
          {description && <p>{description}</p>}
        </div>
        {action}
      </div>
      {children}
    </Card>
  )
}
