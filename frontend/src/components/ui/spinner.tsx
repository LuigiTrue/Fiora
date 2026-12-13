import type { ComponentProps } from 'react'
import { Loader2Icon } from 'lucide-react'
import { cn } from 'cn'

export function Spinner({ className, ...props }: ComponentProps<'svg'>) {
  return <Loader2Icon data-slot="spinner" aria-hidden="true"
    className={cn('size-4 motion-safe:animate-spin', className)} {...props} />
}
