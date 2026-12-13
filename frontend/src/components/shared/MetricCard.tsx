import type { ReactNode } from 'react'
import { Card, CardContent } from '@/components/ui/card'

type MetricCardProps = {
  label: string
  value: number
  visualValue?: ReactNode
}

export function MetricCard({ label, value, visualValue }: MetricCardProps) {
  return (
    <Card>
      <CardContent>
        <dl>
          <dt className="text-sm text-muted-foreground">{label}</dt>
          <dd className="mt-2 text-5xl font-medium tracking-tight tabular-nums">
            {visualValue === undefined ? value : <>
              <span className="sr-only">{value}</span>
              <span aria-hidden="true">{visualValue}</span>
            </>}
          </dd>
        </dl>
      </CardContent>
    </Card>
  )
}
