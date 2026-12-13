import './skeleton.css'

export function Skeleton({ className = '' }: { className?: string }) {
  return <span aria-hidden="true" className={'fv-skeleton rounded-md bg-primary/10 ' + className} />
}
