import { useState } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { Check, Copy, Plus, TriangleAlert, Users } from 'lucide-react'
import { readUsers, resetPassword, setUserActive, type TemporaryPassword, type UserDirectory, type UserRow } from '@/api/users'
import { useSession } from '@/auth/SessionProvider'
import { SectionPanel } from '@/components/fiora/shared'
import { useNotifications } from '@/components/layout/Notifications'
import { SegmentedChoice } from '@/components/shared/SegmentedChoice'
import { Button } from '@/components/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogTitle } from '@/components/ui/dialog'
import { Empty } from '@/features/home-dashboard/parts'
import { failure } from '@/features/settings/CatalogParts'
import { SettingsLoading } from '@/features/settings/SettingsLoading'
import { matches, SearchField } from '@/features/settings/SettingsParts'
import { StockSelect } from '@/features/stock/StockSelect'
import { count, plural } from '@/lib/format'
import { useReload } from '@/lib/useReload'
import { waiting } from './access'
import { AuditList } from './AuditList'
import { UserSheet } from './UserSheet'
import './access.css'

const views = [{ value: 'usuarios', label: 'Usuários' }, { value: 'historico', label: 'Histórico' }]
type Filter = 'ativos' | 'admins' | 'sem' | 'desativados' | 'todos'
const filters: { value: Filter; label: string }[] = [{ value: 'ativos', label: 'Ativos' }, { value: 'admins', label: 'Administradores' },
  { value: 'sem', label: 'Sem acesso' }, { value: 'desativados', label: 'Desativados' }, { value: 'todos', label: 'Todos' }]
const blind = (u: UserRow) => !u.admin && (!u.features.length || !u.stocks.length || !u.types.length)
const shows = (filter: Filter, u: UserRow) => filter === 'todos' || (filter === 'desativados' ? !u.active
  : u.active && (filter === 'ativos' || (filter === 'admins' ? u.admin : blind(u))))
const share = (some: number, all: number) => some === 0 ? 'Nenhum' : some === all ? 'Todos' : `${count(some)} de ${count(all)}`

/** A senha provisória aparece uma vez só: o servidor guarda o hash e não consegue mostrar de novo. */
function PasswordOnce({ name, value, closed }: { name: string; value: TemporaryPassword; closed: () => void }) {
  const [copied, setCopied] = useState<boolean>()
  async function copy() {
    try { await navigator.clipboard.writeText(value.password); setCopied(true) } catch { setCopied(false) }
  }
  return <Dialog open onOpenChange={open => { if (!open) closed() }}><DialogContent className="cat-dialog" onInteractOutside={e => e.preventDefault()}>
    <DialogTitle>Senha provisória de {name}</DialogTitle>
    <DialogDescription>Copie agora: o Fiora não mostra esta senha de novo. Entregue direto à pessoa, que cria a própria senha ao entrar.</DialogDescription>
    <div className="acc-password"><code translate="no">{value.password}</code>
      <Button type="button" variant="outline" size="sm" onClick={() => void copy()}>{copied ? <Check aria-hidden="true" /> : <Copy aria-hidden="true" />}{copied ? 'Copiada' : 'Copiar senha'}</Button></div>
    <p role="status" className="cat-hint">{copied ? 'Senha copiada.' : copied === false ? 'O navegador não deixou copiar. Selecione a senha e use Ctrl+C.' : ''}</p>
    <DialogFooter><Button onClick={closed}>Já anotei</Button></DialogFooter>
  </DialogContent></Dialog>
}

/** Senha e situação da conta. Cada ação confirma e vale na hora. */
function Account({ user, done, password }: { user: UserRow; done: () => Promise<void>; password: (value: TemporaryPassword) => void }) {
  const [asking, setAsking] = useState<'password' | 'active'>()
  const [state, setState] = useState({ busy: false, error: '' })
  const { notify } = useNotifications()
  async function run() {
    setState({ busy: true, error: '' })
    try {
      if (asking === 'password') password(await resetPassword(user.id))
      else {
        await setUserActive(user.id, !user.active)
        notify(user.active ? `Usuário ${user.username} desativado. Não entra mais.` : `Usuário ${user.username} reativado, com o mesmo acesso de antes.`)
      }
      setState({ busy: false, error: '' })
      setAsking(undefined)
      await done()
    } catch (e) { setState({ busy: false, error: failure(e, 'Nada mudou. Tente de novo em alguns segundos.') }) }
  }
  const ask = (what: typeof asking) => { setState({ busy: false, error: '' }); setAsking(what) }
  const text = asking === 'password' ? { title: `Redefinir a senha de ${user.name}?`, detail: 'A senha atual deixa de valer e as sessões abertas caem. O Fiora gera uma senha provisória para você entregar.', go: 'Redefinir senha' }
    : user.active ? { title: `Desativar ${user.name}?`, detail: 'A pessoa sai do Fiora no próximo clique e não entra mais. O histórico e as permissões ficam guardados.', go: 'Desativar usuário' }
    : { title: `Reativar ${user.name}?`, detail: 'A pessoa volta a entrar com a mesma senha e as permissões que estão neste cadastro.', go: 'Reativar usuário' }
  return <div className="acc-account">
    <Button type="button" variant="outline" size="sm" onClick={() => ask('password')}>Redefinir senha</Button>
    <Button type="button" variant="outline" size="sm" onClick={() => ask('active')}>{user.active ? 'Desativar usuário' : 'Reativar usuário'}</Button>
    <p className="cat-hint">{user.mustChangePassword ? 'Ainda não trocou a senha provisória.' : 'Usuário não é excluído: o histórico depende dele.'}</p>
    <Dialog open={!!asking} onOpenChange={open => { if (!open && !state.busy) setAsking(undefined) }}><DialogContent className="cat-dialog">
      <DialogTitle>{text.title}</DialogTitle><DialogDescription>{text.detail}</DialogDescription>
      {state.error && <p role="alert" className="cat-error">{state.error}</p>}
      <DialogFooter><Button variant="outline" disabled={state.busy} onClick={() => setAsking(undefined)}>Cancelar</Button>
        <Button variant={asking === 'active' && user.active ? 'destructive' : 'default'} disabled={state.busy} onClick={() => void run()}>{state.busy ? 'Aguarde…' : text.go}</Button></DialogFooter>
    </DialogContent></Dialog>
  </div>
}

/** Produtos que ninguém além da administração vê, por falta de cadastro. */
function Unseen({ withoutType, withoutStock }: Pick<UserDirectory, 'withoutType' | 'withoutStock'>) {
  const total = withoutType + withoutStock
  if (!total) return null
  return <div className="cat-notice acc-unseen"><TriangleAlert aria-hidden="true" /><div><strong>{plural(total, 'produto ativo só aparece', 'produtos ativos só aparecem')} para administradores.</strong>
    <small>{[withoutType && `${count(withoutType)} sem tipo gravado`, withoutStock && `${count(withoutStock)} sem estoque vinculado`].filter(Boolean).join(' e ')}. O tipo sugerido não libera: alguém precisa confirmar.</small></div>
    {withoutType > 0 && <Button asChild variant="outline" size="sm"><Link to="/Configuracoes?situacao=confirmar">Confirmar tipos</Link></Button>}</div>
}

function Row({ user: u, directory, me, open }: { user: UserRow; directory: UserDirectory; me: string; open: () => void }) {
  const held = u.admin ? [] : waiting(directory, u)
  return <tr><th scope="row" className="cat-name">{u.name}{u.username === me && ' (você)'}<small>{[u.username, u.email].filter(Boolean).join(' · ')}</small></th>
    <td data-label="Funcionalidades">{u.admin ? 'Administrador' : share(u.features.length, directory.features.length).replace('Nenhum', 'Nenhuma').replace('Todos', 'Todas')}
      {held.length > 0 && <small>Pedidos de compras sem acesso completo</small>}</td>
    <td data-label="Estoques">{u.admin ? 'Todos' : share(u.stocks.length, directory.stocks.length)}</td>
    <td data-label="Tipos">{u.admin ? 'Todos' : share(u.types.length, directory.types.length)}</td>
    <td data-label="Situação">{u.active ? 'Ativo' : <span className="cat-none">Desativado</span>}{u.active && u.mustChangePassword && <small>Senha provisória</small>}
      {u.active && blind(u) && <small>Não vê nenhum produto</small>}</td>
    <td className="cat-go"><Button variant="ghost" size="sm" aria-haspopup="dialog" data-user={u.id} onClick={open}>Editar<span className="sr-only"> {u.name}</span></Button></td></tr>
}

/** Usuários do Fiora: o que cada um vê e faz, a senha provisória e o histórico de mudanças. Só para administradores. */
export default function UsersTab({ me }: { me: string }) {
  const { value: data, error, retry, reload } = useReload(readUsers)
  const { refresh } = useSession()
  const { notify } = useNotifications()
  const [params, setParams] = useSearchParams()
  const [query, setQuery] = useState('')
  const [open, setOpen] = useState<{ id: string | null; round: number }>()
  const [password, setPassword] = useState<{ name: string; value: TemporaryPassword }>()
  // Os filtros ficam no endereço; a busca não, para nome e e-mail não irem parar no histórico do navegador.
  const put = (name: string, value: string) => setParams(current => {
    const to = new URLSearchParams(current)
    if (value) to.set(name, value); else to.delete(name)
    return to
  }, { replace: true })
  const view = params.get('lista') === 'historico' ? 'historico' : 'usuarios'
  const filter = filters.find(f => f.value === params.get('mostrar'))?.value ?? 'ativos'
  if (!data) return error ? <SectionPanel title="Usuários"><div className="cat-empty" role="alert"><p>Os usuários não carregaram. {error}</p><Button variant="outline" onClick={retry}>Tentar de novo</Button></div></SectionPanel>
    : <SettingsLoading kind="catalog" />
  const rows = data.users.filter(u => shows(filter, u) && matches(query, u.name, u.username, u.email))
  const current = open?.id ? data.users.find(u => u.id === open.id) : undefined
  // Mudar o próprio acesso troca o menu na hora.
  const saved = async (name?: string) => { await reload(); if (name) notify(`Acesso de ${name} salvo.`); if (!current || current.username === me) void refresh() }
  return <>
    {view === 'usuarios' && <Unseen {...data} />}
    <SectionPanel title="Usuários" description="Quem entra no Fiora, o que cada um vê e o que pode fazer."
      action={<Button data-new-user aria-haspopup="dialog" onClick={() => setOpen({ id: null, round: 0 })}><Plus aria-hidden="true" />Novo usuário</Button>}>
      <div className="cat-toolbar"><SegmentedChoice legend="Mostrar" hideLegend value={view} options={views} onChange={next => put('lista', next === 'historico' ? next : '')} /></div>
      {view === 'historico' ? <AuditList users={data.users} user={params.get('quem') ?? ''} choose={user => put('quem', user)} /> : <>
        <div className="cat-toolbar"><SearchField label="Buscar por nome, usuário ou e-mail" value={query} change={setQuery} />
          <StockSelect label="Situação do usuário" value={filter} onChange={v => put('mostrar', v === 'ativos' ? '' : v)} options={filters} /></div>
        {rows.length > 0 ? <div className="cat-scroll" role="region" aria-label="Usuários" tabIndex={0}><table className="data-table cat-table"><caption className="sr-only">Usuários</caption>
          <thead><tr><th scope="col">Usuário</th><th scope="col">Funcionalidades</th><th scope="col">Estoques</th><th scope="col">Tipos</th><th scope="col">Situação</th><th scope="col"><span className="sr-only">Ação</span></th></tr></thead>
          <tbody>{rows.map(u => <Row key={u.id} user={u} directory={data} me={me} open={() => setOpen({ id: u.id, round: 0 })} />)}</tbody></table></div>
          : <Empty icon={Users} title="Nenhum usuário com esses filtros">Mude a situação ou limpe a busca.</Empty>}
        <p className="cat-total" role="status">{plural(rows.length, 'usuário', 'usuários')}. Um estoque ou tipo novo não é liberado sozinho e tira o acesso completo de quem não administra.</p></>}
    </SectionPanel>
    {open && (!open.id || current) && <UserSheet key={`${open.id}:${open.round}`} user={current ?? null} me={me} directory={data} closed={() => setOpen(undefined)} saved={() => saved(current?.name)}
      created={(name, value) => setPassword({ name, value })} reload={() => void reload().then(() => setOpen(o => o && { ...o, round: o.round + 1 }))}
      account={current && current.username !== me ? <Account user={current} password={value => setPassword({ name: current.name, value })}
        done={async () => { await reload(); setOpen(o => o && { ...o, round: o.round + 1 }) }} /> : undefined} />}
    {password && <PasswordOnce {...password} closed={() => setPassword(undefined)} />}
  </>
}
