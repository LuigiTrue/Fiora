import { identity } from './appearance'

export function Brand({ symbol = false, full = false, inverse = false }: { symbol?: boolean; full?: boolean; inverse?: boolean }) {
  return <span className={inverse ? 'wordmark inverse' : 'wordmark'} role="img"
    aria-label={full ? identity.name + ' · ' + identity.descriptor : identity.name}>
    {symbol ? 'f' : 'fiora'}<span>.</span>
  </span>
}
