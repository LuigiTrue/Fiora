import { useCallback, useState } from 'react'
import { History } from 'lucide-react'
import { readAudit, type AuditRow, type AuditValues, type UserRow } from '@/api/users'
import { Button } from '@/components/ui/button'
import { Empty } from '@/features/home-dashboard/parts'
import { SettingsLoading } from '@/features/settings/SettingsLoading'
import { StockSelect } from '@/features/stock/StockSelect'
import { count, plural, stamp } from '@/lib/format'
import { useReload } from '@/lib/useReload'
import { changes } from './access'

const actions: Record<AuditRow['action'], string> = {
  Created: 'Usuário criado', Edited: 'Dados alterados', AccessChanged: 'Permissões alteradas', Deactivated: 'Usuário desativado',
  Reactivated: 'Usuário reativado', PasswordReset: 'Senha redefinida', PasswordChanged: 'Trocou a própria senha',
}
const lists = [{ key: 'features', label: 'Funcionalidades' }, { key: 'stocks', label: 'Estoques' }, { key: 'types', label: 'Tipos de produto' }] as const
const yes = (value: boolean) => value ? 'Sim' : 'Não'

/** Todos os valores de um lado da mudança. */
function Values({ title, values }: { title: string; values: AuditValues | null | undefined }) {
  const rows: [string, string][] = !values ? [] : [
    ...(values.name != null ? [['Nome', values.name] as [string, string]] : []), ...(values.email != null ? [['E-mail', values.email] as [string, string]] : []),
    ...(values.admin != null ? [['Administrador', yes(values.admin)] as [string, string]] : []), ...(values.active != null ? [['Ativo', yes(values.active)] as [string, string]] : []),
    ...lists.flatMap(({ key, label }) => values[key] ? [[label, values[key]!.join(', ') || 'Nenhum'] as [string, string]] : [])]
  return <div><h4>{title}</h4>{rows.length ? <dl>{rows.map(([label, value]) => <div key={label}><dt>{label}</dt><dd>{value}</dd></div>)}</dl> : <p className="cat-hint">Sem registro.</p>}</div>
}

/** O que entrou e o que saiu; os valores completos ficam em "Antes e depois". */
function Change({ row }: { row: AuditRow }) {
  const { before, after } = row
  if (!after && !before) return null
  const lines: { key: string; text: string }[] = []
  if (before?.name != null || before?.email != null) lines.push({ key: 'data', text: [before.name != null && `Nome: ${before.name} → ${after?.name}`, before.email != null && `E-mail: ${before.email} → ${after?.email}`].filter(Boolean).join('. ') })
  if (before?.admin != null) lines.push({ key: 'admin', text: after?.admin ? 'Passou a administrar' : 'Deixou de administrar' })
  else if (!before && after?.admin) lines.push({ key: 'admin', text: 'Administrador' })
  for (const { key, label } of lists) {
    const { added, removed } = changes(before?.[key], after?.[key])
    const few = (values: string[]) => values.length > 3 ? count(values.length) : values.join(', ')
    if (added.length) lines.push({ key: key + '+', text: `${label}: liberou ${few(added)}` })
    if (removed.length) lines.push({ key: key + '-', text: `${label}: retirou ${few(removed)}` })
  }
  return <>{lines.length > 0 && <ul className="acc-changes">{lines.map(l => <li key={l.key}>{l.text}</li>)}</ul>}
    <details className="cat-details"><summary>Antes e depois</summary><div className="acc-values"><Values title="Antes" values={before} /><Values title="Depois" values={after} /></div></details></>
}

/** Quem mudou o acesso de quem, da mais recente para a mais antiga. */
export function AuditList({ users, user, choose }: { users: UserRow[]; user: string; choose: (user: string) => void }) {
  const [page, setPage] = useState(1)
  // Usuário desconhecido no endereço mostra o histórico de todos.
  const chosen = users.some(u => u.id === user) ? user : ''
  const read = useCallback((signal: AbortSignal) => readAudit(chosen || null, page, signal), [chosen, page])
  const { value, error, loading, retry } = useReload(read)
  return <>
    <div className="cat-toolbar"><StockSelect label="Histórico de qual usuário" value={chosen} onChange={next => { setPage(1); choose(next) }}
      options={[{ value: '', label: 'Todos os usuários' }, ...users.map(u => ({ value: u.id, label: `${u.name} (${u.username})` }))]} /></div>
    {!value ? error ? <div className="cat-empty" role="alert"><p>O histórico não carregou. {error}</p><Button variant="outline" onClick={retry}>Tentar de novo</Button></div> : <SettingsLoading kind="catalog" />
      : value.rows.length === 0 ? <Empty icon={History} title="Nenhuma mudança registrada">Criação, desativação, permissões e senhas aparecem aqui.</Empty>
      : <div className="cat-scroll" role="region" aria-label="Histórico de acesso" tabIndex={0} aria-busy={loading}><table className="data-table cat-table acc-audit"><caption className="sr-only">Histórico de acesso</caption>
        <thead><tr><th scope="col">Quando</th><th scope="col">Quem fez</th><th scope="col">Usuário</th><th scope="col">Mudança</th></tr></thead>
        <tbody>{value.rows.map(row => <tr key={row.id}><th scope="row" className="acc-when">{stamp(row.at)}</th><td data-label="Quem fez">{row.actor}</td><td data-label="Usuário">{row.target}</td>
          <td><strong>{actions[row.action]}</strong><Change row={row} /></td></tr>)}</tbody></table></div>}
    {value && value.total > 0 && <div className="cat-actions acc-pages"><span role="status" className="cat-hint">{plural(value.total, 'registro', 'registros')}{value.pages > 1 && ` · página ${value.page} de ${value.pages}`}. O histórico não guarda senhas.</span>
      {value.pages > 1 && <><Button variant="outline" size="sm" disabled={loading || value.page <= 1} onClick={() => setPage(value.page - 1)}>Anterior</Button>
        <Button variant="outline" size="sm" disabled={loading || value.page >= value.pages} onClick={() => setPage(value.page + 1)}>Próxima</Button></>}</div>}
  </>
}
