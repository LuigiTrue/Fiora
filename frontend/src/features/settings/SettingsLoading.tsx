import { Skeleton } from '@/components/ui/skeleton'
import './settings.css'

export function SettingsLoading({ kind }: { kind: 'catalog' | 'account' | 'editor' | 'rows' | 'products' }) {
  const account = kind === 'account'
  const count = account ? 3 : 6
  return <div className={account ? 'cfg-account' : undefined} role="status">
    <span className="sr-only">Abrindo o armário das configurações…</span>
    {kind === 'products' && <div className="cat-stats" aria-hidden="true">{Array.from({ length: 3 }, (_, index) => <Skeleton className="cat-sk-stat" key={index} />)}</div>}
    <div className={'cfg-loading cfg-loading-' + kind} aria-hidden="true">
      {kind !== 'rows' && <Skeleton className="cfg-sk-heading" />}
      {account ? <Skeleton className="cfg-sk-photo" /> : kind !== 'rows' && <Skeleton />}
      {Array.from({ length: count }, (_, index) => <div className="cfg-sk-row" key={index}><Skeleton /><Skeleton /></div>)}
    </div>
  </div>
}
