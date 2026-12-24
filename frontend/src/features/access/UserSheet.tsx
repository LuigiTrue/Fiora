import { useCallback, useEffect, useId, useRef, useState, type FormEvent, type ReactNode } from 'react'
import { Dialog } from 'radix-ui'
import { X } from 'lucide-react'
import { ApiError } from '@/api/client'
import { createUser, saveUser, type TemporaryPassword, type UserDirectory, type UserRow } from '@/api/users'
import { Button } from '@/components/ui/button'
import { Dialog as Confirm, DialogContent, DialogDescription, DialogFooter, DialogTitle } from '@/components/ui/dialog'
import { Input } from '@/components/ui/input'
import { failure } from '@/features/settings/CatalogParts'
import { matches } from '@/features/settings/SettingsParts'
import { count, plural } from '@/lib/format'
import { missing, toggleFeature, waiting, type Grants } from './access'

function Block({ number, title, note, action, children }: { number: string; title: string; note?: string; action?: ReactNode; children: ReactNode }) {
  const id = useId()
  return <section className="cat-block" aria-labelledby={id}><div className="acc-block-head"><h3 id={id}><span aria-hidden="true">{number}</span>{title}{note && <small>{note}</small>}</h3>{action}</div>{children}</section>
}

function MarkAll({ what, all, none, mark }: { what: string; all: boolean; none: boolean; mark: (on: boolean) => void }) {
  return <div className="acc-mark"><Button type="button" variant="link" size="sm" disabled={all} aria-label={'Marcar ' + what} onClick={() => mark(true)}>Marcar tudo</Button>
    <Button type="button" variant="link" size="sm" disabled={none} aria-label={'Desmarcar ' + what} onClick={() => mark(false)}>Desmarcar tudo</Button></div>
}

type Option = { id: number; name: string; detail?: string }
/** Lista marcável de estoques ou tipos. Com busca quando passa de oito. */
function Checks({ label, search, empty, options, selected, change }: { label: string; search: string; empty: string; options: Option[]; selected: number[]; change: (ids: number[]) => void }) {
  const [query, setQuery] = useState('')
  const visible = options.filter(o => matches(query, o.name, o.detail ?? ''))
  return <div className="cat-species">
    {options.length > 8 && <Input type="search" aria-label={search} placeholder={search} value={query} autoComplete="off" onChange={e => setQuery(e.target.value)} />}
    <fieldset className="cat-species-list acc-checks"><legend className="sr-only">{label}</legend>{visible.map(o => <label className="cat-check" key={o.id}>
      <input type="checkbox" checked={selected.includes(o.id)} onChange={e => change(e.target.checked ? [...selected, o.id] : selected.filter(id => id !== o.id))} />
      <span>{o.name}{o.detail && <small>{o.detail}</small>}</span></label>)}
      {!visible.length && <p className="cat-hint">{query ? 'Nada com esse nome ou código.' : empty}</p>}</fieldset>
  </div>
}

type Draft = Grants & { username: string; name: string; email: string; admin: boolean }
const draftOf = (user: UserRow | null): Draft => ({ username: user?.username ?? '', name: user?.name ?? '', email: user?.email ?? '', admin: user?.admin ?? false,
  features: user?.features ?? [], stocks: user?.stocks ?? [], types: user?.types ?? [] })
/** O rascunho sem importar a ordem em que as caixas foram marcadas. */
const keyOf = (d: Draft) => JSON.stringify({ ...d, features: [...d.features].sort(), stocks: [...d.stocks].sort((a, b) => a - b), types: [...d.types].sort((a, b) => a - b) })

/** O que a pessoa passa a ver e fazer, em uma ou duas frases, antes de salvar. */
function Effect({ draft: d, directory }: { draft: Draft; directory: UserDirectory }) {
  if (d.admin) return <p className="cat-note">Vê todos os produtos e estoques, faz tudo e gerencia os usuários. O que estiver marcado abaixo só vale se deixar de administrar.</p>
  const lines: string[] = []
  if (!d.features.length) lines.push('Sem funcionalidade marcada, a pessoa entra e só encontra a própria conta.')
  else if (!d.stocks.length || !d.types.length) lines.push(`Sem ${!d.stocks.length && !d.types.length ? 'estoque e sem tipo' : !d.stocks.length ? 'estoque' : 'tipo'} de produto, nenhum produto aparece.`)
  else lines.push(`Vê os produtos de ${plural(d.types.length, 'tipo', 'tipos')} em ${plural(d.stocks.length, 'estoque', 'estoques')}: aparece o que está nos dois.`)
  const held = waiting(directory, d), gap = missing(directory, d)
  if (held.length) lines.push(`${[...new Set(held.map(f => f.area))].join(' e ')} ainda não abre: exige acesso completo e ${gap.stocks + gap.types === 1 ? 'falta' : 'faltam'} ${[
    gap.stocks && plural(gap.stocks, 'estoque', 'estoques'), gap.types && plural(gap.types, 'tipo', 'tipos')].filter(Boolean).join(' e ')}.`)
  return <div className="cat-note" role="status">{lines.map(line => <p key={line}>{line}</p>)}</div>
}

/** Painel de um usuário, novo ou existente. O que está marcado só vale depois de salvar. */
export function UserSheet({ user, me, directory, closed, saved, created, reload, account }: { user: UserRow | null; me: string; directory: UserDirectory
  closed: () => void; saved: () => void | Promise<void>; created: (name: string, password: TemporaryPassword) => void; reload: () => void
  /** Senha e situação da conta, que valem na hora e não esperam o Salvar. */ account?: ReactNode }) {
  const [initial] = useState(() => draftOf(user))
  const [d, setDraft] = useState(initial)
  const [state, setState] = useState<{ busy: boolean; error?: string; conflict?: boolean }>({ busy: false })
  const [leaving, setLeaving] = useState(false)
  const id = useId(), body = useRef<HTMLDivElement>(null)
  const set = useCallback((changes: Partial<Draft>) => setDraft(current => ({ ...current, ...changes })), [])
  const dirty = keyOf(d) !== keyOf(initial)
  const { busy, error, conflict } = state
  useEffect(() => {
    if (!dirty) return
    const stay = (event: BeforeUnloadEvent) => event.preventDefault()
    window.addEventListener('beforeunload', stay)
    return () => window.removeEventListener('beforeunload', stay)
  }, [dirty])
  async function submit(event: FormEvent) {
    event.preventDefault()
    if (busy) return
    setState({ busy: true })
    const input = { name: d.name.trim(), email: d.email.trim(), admin: d.admin, features: d.features, stocks: d.stocks, types: d.types }
    try {
      if (user) await saveUser(user.id, { ...input, version: user.version })
      else created(d.name.trim(), await createUser({ ...input, username: d.username.trim() }))
      await saved()
      closed()
    } catch (e) {
      setState({ busy: false, error: failure(e, 'O usuário não foi salvo. Tente de novo em alguns segundos.'), conflict: e instanceof ApiError && e.status === 409 && !!user })
      body.current?.scrollTo(0, 0)
    }
  }
  const leave = () => { if (busy) return; if (dirty) setLeaving(true); else closed() }
  const areas = [...new Set(directory.features.map(f => f.area))]
  const every = directory.features.map(f => f.feature)
  return <Dialog.Root open onOpenChange={open => { if (!open) leave() }}><Dialog.Portal><Dialog.Overlay className="stk-overlay" />
    <Dialog.Content className="stk-sheet cat-sheet" aria-describedby={undefined} onCloseAutoFocus={e => {
      e.preventDefault()
      document.querySelector<HTMLElement>(user ? `[data-user="${user.id}"]` : '[data-new-user]')?.focus()
    }}>
      <header className="cat-sheet-head"><p className="eyebrow">{user ? 'ACESSO DO USUÁRIO' : 'NOVO USUÁRIO'}</p>
        <Dialog.Title>{user?.name ?? 'Criar usuário'}</Dialog.Title>
        <p className="cat-hint">{user ? [user.username, user.username === me && 'você', !user.active && 'desativado'].filter(Boolean).join(' · ') : 'Começa sem acesso. Marque o que a pessoa vê e faz.'}</p>
        <Dialog.Close className="cfg-close" aria-label="Fechar usuário"><X size={18} aria-hidden="true" /></Dialog.Close></header>
      <div className="cat-sheet-body" ref={body}>
        {error && <p role="alert" className="cat-error acc-sheet-error">{error} {conflict && <button type="button" className="cfg-text-button" onClick={reload}>Recarregar usuário</button>}</p>}
        <form id="acc-user" onSubmit={submit}><fieldset className="cat-form acc-form" disabled={busy}><legend className="sr-only">Usuário</legend>
          <Block number="01" title="Identificação"><div className="cat-form">
            <div className="cat-pair">
              <div className="cat-field"><label htmlFor={id + 'name'}>Nome completo</label><Input id={id + 'name'} required maxLength={255} autoComplete="off" value={d.name} onChange={e => set({ name: e.target.value })} /></div>
              <div className="cat-field"><label htmlFor={id + 'email'}>E-mail</label><Input id={id + 'email'} type="email" required maxLength={256} autoComplete="off" value={d.email} onChange={e => set({ email: e.target.value })} /></div>
            </div>
            {!user && <div className="cat-field"><label htmlFor={id + 'login'}>Usuário para entrar</label><Input id={id + 'login'} required maxLength={60} autoComplete="off" autoCapitalize="none" spellCheck={false}
              pattern="[A-Za-z0-9._@+\-]+" title="Use letras sem acento, números, ponto, hífen ou sublinhado." value={d.username} aria-describedby={id + 'login-hint'} onChange={e => set({ username: e.target.value })} />
              <p className="cat-hint" id={id + 'login-hint'}>Letras sem acento, números, ponto ou hífen. Não muda depois, porque assina o histórico.</p></div>}
            <label className="cat-check"><input type="checkbox" checked={d.admin} onChange={e => set({ admin: e.target.checked })} />
              <span>Administrador<small>Acesso total, inclusive a esta tela. O Fiora mantém pelo menos um administrador ativo.</small></span></label>
            <Effect draft={d} directory={directory} />
          </div></Block>
          <Block number="02" title="O que pode fazer" note={d.admin ? undefined : `${count(d.features.length)} de ${count(every.length)}`}
            action={<MarkAll what="todas as funcionalidades" all={d.features.length === every.length} none={!d.features.length} mark={on => set({ features: on ? every : [] })} />}>
            <p className="cat-hint acc-lead">Vale igual para todos os estoques da pessoa. Marcar uma alteração marca também a consulta.</p>
            <div className="acc-areas">{areas.map(area => {
              const items = directory.features.filter(f => f.area === area)
              return <fieldset key={area}><legend>{area}{items.some(f => f.needsComplete) && <small>exige acesso completo</small>}</legend>{items.map(f => <label className="cat-check" key={f.feature}>
                <input type="checkbox" checked={d.features.includes(f.feature)} onChange={e => set({ features: toggleFeature(directory.features, d.features, f.feature, e.target.checked) })} />
                <span>{f.label}<small>{f.description}</small></span></label>)}</fieldset>
            })}</div></Block>
          <Block number="03" title="Estoques" note={`${count(d.stocks.length)} de ${count(directory.stocks.length)}`}
            action={<MarkAll what="todos os estoques" all={d.stocks.length === directory.stocks.length} none={!d.stocks.length} mark={on => set({ stocks: on ? directory.stocks.map(s => s.id) : [] })} />}>
            <p className="cat-hint acc-lead">Saldos e quantidades somam só os marcados. Estoque novo não entra sozinho.</p>
            <Checks label="Estoques liberados" search="Buscar estoque por nome ou código" empty="Nenhum estoque cadastrado." selected={d.stocks} change={stocks => set({ stocks })}
              options={directory.stocks.map(s => ({ id: s.id, name: s.name === s.code ? `Estoque ${s.code}` : s.name, detail: [s.code, !s.active && 'desativado'].filter(Boolean).join(' · ') }))} /></Block>
          <Block number="04" title="Tipos de produto" note={`${count(d.types.length)} de ${count(directory.types.length)}`}
            action={<MarkAll what="todos os tipos" all={d.types.length === directory.types.length} none={!d.types.length} mark={on => set({ types: on ? directory.types.map(t => t.id) : [] })} />}>
            <p className="cat-hint acc-lead">Vale o tipo gravado no cadastro do Fiora. Tipo novo não entra sozinho.</p>
            <Checks label="Tipos liberados" search="Buscar tipo" empty="Nenhum tipo cadastrado." selected={d.types} change={types => set({ types })}
              options={directory.types.map(t => ({ id: t.id, name: t.name, detail: t.active ? undefined : 'desativado' }))} /></Block>
        </fieldset></form>
        {account && <Block number="05" title="Conta" note="vale na hora">{account}</Block>}
      </div>
      <footer className="cat-sheet-foot"><div><span role="status" className="cat-hint">{busy ? '' : dirty && user ? 'Alterações não salvas' : user ? 'A mudança vale no próximo clique da pessoa.' : ''}</span>
        <Button type="button" variant="outline" disabled={busy} onClick={leave}>{dirty ? 'Cancelar' : 'Fechar'}</Button>
        <Button type="submit" form="acc-user" disabled={busy || !dirty}>{busy ? 'Salvando…' : user ? 'Salvar usuário' : 'Criar usuário'}</Button></div></footer>
      <Confirm open={leaving} onOpenChange={setLeaving}><DialogContent className="cat-dialog"><DialogTitle>Descartar alterações?</DialogTitle>
        <DialogDescription>{user ? `O que você mudou em ${user.name} ainda não foi salvo.` : 'O usuário ainda não foi criado.'}</DialogDescription>
        <DialogFooter><Button variant="outline" onClick={() => setLeaving(false)}>Continuar editando</Button>
          <Button variant="destructive" onClick={closed}>Descartar alterações</Button></DialogFooter></DialogContent></Confirm>
    </Dialog.Content></Dialog.Portal></Dialog.Root>
}
