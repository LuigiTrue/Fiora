import { useState, type FormEvent } from 'react'
import { ApiError } from '@/api/client'
import { changePassword } from '@/api/users'
import { PasswordField } from '@/components/shared/PasswordField'
import { Button } from '@/components/ui/button'

/** As mesmas regras da API, conferidas enquanto a pessoa digita. */
const rules: { label: string; ok: (value: string) => boolean }[] = [
  { label: '8 caracteres ou mais', ok: v => v.length >= 8 },
  { label: 'Letra maiúscula e minúscula', ok: v => /[a-z]/.test(v) && /[A-Z]/.test(v) },
  { label: 'Um número', ok: v => /\d/.test(v) },
  { label: 'Um símbolo, como ! ou #', ok: v => /[^a-zA-Z0-9]/.test(v) },
]

/** Troca da própria senha. `temporary`: a atual é a provisória que a administração entregou. */
export function PasswordForm({ username, temporary, large, done }: { username: string; temporary?: boolean; large?: boolean; done: () => void | Promise<void> }) {
  const [current, setCurrent] = useState('')
  const [password, setPassword] = useState('')
  const [repeat, setRepeat] = useState('')
  const [state, setState] = useState<{ busy: boolean; error?: string; field?: 'current' | 'password' | 'repeat' }>({ busy: false })
  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (state.busy) return
    const form = event.currentTarget
    const problem = !current ? { field: 'current' as const, error: temporary ? 'Informe a senha provisória.' : 'Informe a senha atual.' }
      : rules.some(r => !r.ok(password)) ? { field: 'password' as const, error: 'A senha nova ainda não atende às regras.' }
      : password === current ? { field: 'password' as const, error: 'A senha nova precisa ser diferente da atual.' }
      : password !== repeat ? { field: 'repeat' as const, error: 'As duas senhas não são iguais.' } : null
    if (problem) {
      setState({ busy: false, ...problem })
      const input = form.elements.namedItem(problem.field)
      if (input instanceof HTMLInputElement) input.focus()
      return
    }
    setState({ busy: true })
    try {
      await changePassword(current, password)
      setCurrent(''); setPassword(''); setRepeat('')
      setState({ busy: false })
      await done()
    } catch (error) {
      setState({ busy: false, error: error instanceof ApiError
        ? error.status === 429 ? 'Muitas tentativas. Espere um minuto e tente de novo.' : error.message
        : 'A senha não foi trocada. Confira a conexão e tente de novo.' })
    }
  }
  const invalid = (field: typeof state.field, hint = '') => state.field === field ? { 'aria-invalid': true, 'aria-describedby': `password-error ${hint}`.trim() } : { 'aria-describedby': hint || undefined }
  return <form className="pw-form" onSubmit={submit} noValidate>
    {/* O gerenciador de senhas do navegador precisa saber de quem é a senha. */}
    <input type="text" name="username" autoComplete="username" value={username} readOnly hidden />
    <PasswordField label={temporary ? 'Senha provisória' : 'Senha atual'} name="current" large={large} autoComplete="current-password" required value={current}
      onChange={e => setCurrent(e.target.value)} {...invalid('current')} />
    <PasswordField label="Senha nova" name="password" large={large} autoComplete="new-password" required maxLength={200} value={password}
      onChange={e => setPassword(e.target.value)} {...invalid('password', 'password-rules')} />
    <ul id="password-rules" className="pw-rules">{rules.map(r => {
      const ok = r.ok(password)
      return <li key={r.label} data-ok={ok || undefined}><span aria-hidden="true">{ok ? '✓' : '○'}</span>{r.label}{ok && <span className="sr-only">: atendida</span>}</li>
    })}</ul>
    <PasswordField label="Repita a senha nova" name="repeat" large={large} autoComplete="new-password" required maxLength={200} value={repeat}
      onChange={e => setRepeat(e.target.value)} {...invalid('repeat')} />
    {state.error && <p id="password-error" role="alert" className="pw-error">{state.error}</p>}
    <Button type="submit" disabled={state.busy} className={large ? 'h-12 w-full' : 'justify-self-end'}>{state.busy ? 'Trocando…' : 'Trocar senha'}</Button>
  </form>
}
