import { useState } from 'react'
import { logout, type Session } from '@/api/client'
import { useSession } from '@/auth/SessionProvider'
import { identity } from '@/brand/appearance'
import { Brand } from '@/brand/Brand'
import { Button } from '@/components/ui/button'
import { PasswordForm } from '@/features/access/PasswordForm'
import '@/features/access/access.css'

/** Primeira entrada e senha redefinida: nada abre até a pessoa trocar a senha provisória. A API recusa todo o resto. */
export function PasswordPage({ user }: { user: Session }) {
  const { refresh } = useSession()
  const [error, setError] = useState('')
  async function leave() {
    try { await logout() } catch { setError('A sessão continua aberta. Tente sair de novo.') }
    await refresh()
  }
  return <main className="fv-login">
    <div className="fv-login-card">
      <section className="fv-login-brand" aria-label={identity.name}>
        <div className="fv-login-lockup"><Brand full inverse /><span className="fv-mobile-descriptor" aria-hidden="true">{identity.descriptor}</span><p>{identity.slogan}</p></div>
      </section>
      <section className="fv-login-form" aria-labelledby="password-title">
        <div className="fv-login-fields">
          <h1 id="password-title">Crie sua senha</h1>
          <p className="pw-intro">{user.name}, sua senha é provisória. Troque para começar a usar o Fiora.</p>
          <PasswordForm username={user.username} temporary large done={refresh} />
          <div className="grid"><Button type="button" variant="link" size="sm" className="pw-leave" onClick={leave}>Sair</Button></div>
          {error && <p role="alert" className="pw-error">{error}</p>}
        </div>
      </section>
    </div>
  </main>
}
