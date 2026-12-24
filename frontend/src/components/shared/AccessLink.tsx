import type { ComponentProps } from 'react'
import { Link } from 'react-router-dom'
import { useAccess } from '@/auth/SessionProvider'

/** Link interno que vira texto quando o usuário não abre o destino. Botão que leva a outra tela some inteiro: use `useAccess().opens`. */
export function AccessLink({ to, className, children, ...props }: Omit<ComponentProps<typeof Link>, 'to'> & { to: string }) {
  return useAccess().opens(to) ? <Link to={to} className={className} {...props}>{children}</Link> : <span>{children}</span>
}
