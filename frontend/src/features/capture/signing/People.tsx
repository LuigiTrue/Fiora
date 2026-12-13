import { useEffect, useState } from 'react'
import { Input } from '@/components/ui/input'
import { settings, type Person, type Settings } from '@/api/autentique'
import { labels, type FieldId } from '../attestation/layout'

const roles = { RECEBIMENTO: 'Responsável pelo recebimento', ATESTO_1: 'Gestora', ATESTO_2: 'Diretor' }
export function defaults(list: Person[]): Person[] {
  return Object.entries(roles).map(([field, role]) =>
    list.find(p => p.field === field) ?? { field, role, name: '', email: '' })
}

export const normalize = (list: Person[]) => list.map(p => ({
  field: p.field, name: p.name.trim(), email: p.email.trim(), role: p.role.trim(),
}))

export function invalid(list: Person[]) {
  const people = normalize(list)
  if (people.length !== 3 || people.some(p => !p.name || !p.email || !p.role)) return 'Preencha os dados dos três signatários.'
  if (people.some(p => !/^[^\s@]+@[^\s@.]+(?:\.[^\s@.]+)+$/.test(p.email))) return 'Confira os endereços de e-mail.'
  if (new Set(people.map(p => p.email.toLowerCase())).size !== 3) return 'Use um e-mail diferente para cada assinatura.'
}

export function useDefaults() {
  const [data, setData] = useState<Settings>()
  const [error, setError] = useState('')
  const [attempt, setAttempt] = useState(0)
  useEffect(() => {
    const controller = new AbortController()
    const timer = setTimeout(() => controller.abort(), 12000)
    let active = true
    settings(controller.signal).then(value => { if (active) setData(value) })
      .catch(e => { if (active) setError(controller.signal.aborted ? 'Tempo de consulta esgotado.' : e.message) })
      .finally(() => clearTimeout(timer))
    return () => { active = false; clearTimeout(timer); controller.abort() }
  }, [attempt])
  return { data, error, retry: () => { setError(''); setAttempt(a => a + 1) } }
}

export function People({ people, change, permanent = false, options = [] }: {
  people: Person[]; change: (people: Person[]) => void; permanent?: boolean; options?: Person[]
}) {
  function edit(index: number, patch: Partial<Person>) {
    change(people.map((p,i) => i === index ? { ...p, ...patch } : p))
  }
  return <div className="divide-y divide-border">
    {people.map((person, i) => {
      const field = labels[person.field as FieldId]
      return <div key={i} className={'grid min-w-0 items-end gap-2 py-3 ' + (permanent
        ? 'sm:grid-cols-2 lg:grid-cols-[9rem_1fr_1fr_1.3fr]' : 'sm:grid-cols-[9rem_1fr_1.25fr]')}>
        {permanent ? <label className="grid gap-1 text-sm">Campo
          <select className="h-10 rounded-lg border border-input bg-card px-2" value={person.field}
            onChange={e => change(people.map((p,j) => ({ ...p, field: j === i ? e.target.value :
              p.field === e.target.value ? person.field : p.field })))}>
            {Object.entries(labels).map(([value,label]) => <option key={value} value={value}>{label}</option>)}
          </select></label>
          : <div className="grid self-center gap-1"><strong>{field}</strong>
            {field !== person.role && <span className="text-xs text-muted-foreground wrap-anywhere">{person.role}</span>}</div>}
        {permanent && <label className="grid gap-1 text-sm">Função
          <Input required className="h-10" maxLength={100} value={person.role} onChange={e => edit(i,{ role: e.target.value })} /></label>}
        <label className="grid gap-1 text-sm">Nome
          <Input required aria-label={'Nome · ' + field} autoComplete="off" className="h-10" maxLength={120}
            list={options.length ? 'nf-people' : undefined} value={person.name} onChange={e => {
              const match = options.find(p => p.name === e.target.value)
              edit(i, match ? { name: match.name, email: match.email } : { name: e.target.value })
            }} /></label>
        <label className="grid gap-1 text-sm">E-mail
          <Input required aria-label={'E-mail · ' + field} type="email" autoComplete="off" className="h-10" maxLength={254}
            value={person.email} onChange={e => edit(i,{ email: e.target.value })} /></label>
      </div>
    })}
    {!!options.length && <datalist id="nf-people">{options.map(p => <option key={p.field} value={p.name}>{p.email}</option>)}</datalist>}
  </div>
}
