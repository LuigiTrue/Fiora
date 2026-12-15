import { Brand } from '@/brand/Brand'
import { useState, type FormEvent } from 'react'
import { ArrowRight, Eye, EyeOff } from 'lucide-react'
import { Navigate, useLocation } from 'react-router-dom'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'


import { identity } from '@/brand/appearance'
import { ApiError, login } from '../api/client'
import { useSession } from '../auth/SessionProvider'

const messages = {
  idle: '',
  username: 'Informe seu usuário ou e-mail.',
  password: 'Informe sua senha.',
  pending: 'Conferindo o crachá…',
  denied: 'Confira o usuário e a senha e tente novamente.',
  unavailable: 'O Fiora está fora do ar agora. Tenta entrar de novo em alguns minutos.',
  connection: 'A internet foi buscar material no outro prédio. Confere a conexão e tenta de novo.',
  limited: 'Muitas tentativas. Aguarde e tente novamente.',
}

type Feedback = keyof typeof messages

export function LoginPage() {
  const { user, refresh } = useSession()
  const location = useLocation()
  const [passwordVisible, setPasswordVisible] = useState(false)
  const visibilityAction = passwordVisible ? 'Ocultar senha' : 'Mostrar senha'
  const [feedback, setFeedback] = useState<{ current: Feedback; previous: Feedback }>({ current: 'idle', previous: 'idle' })
  const { current, previous } = feedback
  const busy = current === 'pending'
  const from = location.state?.from
  if (user) return <Navigate replace to={typeof from === 'string' && /^\/(?![/\\])/.test(from) ? from : '/Home'} />

  function show(next: Feedback) {
    setFeedback(last => last.current === next ? last : { previous: last.current, current: next })
  }

  function fieldFeedback(name: 'username' | 'password') {
    const invalid = current === name || current === 'denied'
    return {
      'aria-invalid': invalid || undefined,
      'aria-describedby': invalid ? 'login-feedback' : undefined,
      onChange: () => { if (invalid) show('idle') },
    }
  }

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (busy) return
    const form = event.currentTarget
    const data = new FormData(form)
    const username = String(data.get('username') ?? '')
    const password = String(data.get('password') ?? '')
    const missing = !username.trim() ? 'username' : !password ? 'password' : null
    if (missing) {
      show(missing)
      const input = form.elements.namedItem(missing)
      if (input instanceof HTMLInputElement) input.focus()
      return
    }
    show('pending')
    try {
      await login({ username, password, rememberMe: data.has('remember') })
      await refresh()
      show('idle')
    } catch (error) {
      if (error instanceof ApiError && error.status === 401) show('denied')
      else if (error instanceof ApiError && error.status === 429) show('limited')
      else show(error instanceof TypeError ? 'connection' : 'unavailable')
    }
  }

  return <main className="fv-login">
    <div className="fv-login-card">
      <section className="fv-login-brand" aria-label={identity.name}>
        <div className="fv-login-lockup">
          <Brand full inverse />
          <span className="fv-mobile-descriptor" aria-hidden="true">{identity.descriptor}</span>
          <p>{identity.slogan}</p>
        </div>
      </section>
      <section className="fv-login-form" aria-labelledby="login-title">
        <div className="fv-login-fields">
          <h1 id="login-title">Entrar</h1>
          <form onSubmit={submit} noValidate>
            <div className="fv-login-credentials" data-denied={current === 'denied'}>
              <label>Usuário ou e-mail
                <Input className="h-12 text-base" name="username" autoComplete="username" autoCapitalize="none" spellCheck={false} required {...fieldFeedback('username')} />
              </label>
              <div className="grid gap-[.45rem]">
                <label htmlFor="login-password">Senha</label>
                <div className="relative">
                  <Input id="login-password" name="password" type={passwordVisible ? 'text' : 'password'}
                    className="h-12 pe-14 text-base [&::-ms-reveal]:hidden" autoComplete="current-password"
                    autoCapitalize="none" autoCorrect="off" spellCheck={false} required {...fieldFeedback('password')} />
                  <Button type="button" variant="ghost" size="icon" aria-controls="login-password"
                    aria-label={visibilityAction} title={visibilityAction}
                    className="absolute inset-e-0.5 top-0.5 size-11 p-0 text-muted-foreground focus-visible:-outline-offset-2"
                    onClick={() => setPasswordVisible(visible => !visible)}>
                    {passwordVisible ? <EyeOff aria-hidden="true" /> : <Eye aria-hidden="true" />}
                  </Button>
                </div>
              </div>
            </div>
            <label className="check"><input name="remember" type="checkbox" /> Manter sessão</label>
            <Button type="submit" className="h-12 w-full justify-between px-4" disabled={busy}>
              {busy ? 'Conferindo…' : 'Entrar'} <ArrowRight size={17} aria-hidden="true" />
            </Button>
            <div className="fv-login-feedback" role="status" aria-atomic="true">
              <div key={current} data-error={!busy && current !== 'idle'}>
                {messages[previous] && <span className="fv-login-outgoing" aria-hidden="true">{messages[previous]}</span>}
                <span id="login-feedback">{messages[current]}</span>
              </div>
            </div>
          </form>
        </div>
      </section>
    </div>
  </main>
}
