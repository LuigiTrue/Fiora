import { useId, useState, type ReactNode } from 'react'
import { Input } from '@/components/ui/input'
import type { CatalogTerms } from '@/api/productCatalog'
import { matches } from './SettingsParts'
import './catalog.css'

/** Tipo ou espécie de um produto. Tracejada e com losango quando é só sugestão: ninguém gravou ainda. */
export function CatalogChip({ children, suggested = false }: { children: ReactNode; suggested?: boolean }) {
  return <span className="cat-chip" data-suggested={suggested || undefined}>{suggested && <><span aria-hidden="true">◇</span><span className="sr-only">Sugestão: </span></>}{children}</span>
}

/** Lista de seleção nativa com rótulo à vista, para formulários e diálogos. */
export function SelectField({ label, value, onChange, options, disabled, hint }: { label: string; value: string; onChange: (value: string) => void
  options: { value: string; label: string; disabled?: boolean }[]; disabled?: boolean; hint?: ReactNode }) {
  const id = useId()
  return <div className="cat-field"><label htmlFor={id}>{label}</label>
    <select id={id} value={value} disabled={disabled} aria-describedby={hint ? id + '-hint' : undefined} onChange={e => onChange(e.target.value)}>
      {options.map(o => <option key={o.value} value={o.value} disabled={o.disabled}>{o.label}</option>)}</select>
    {hint && <p className="cat-hint" id={id + '-hint'}>{hint}</p>}</div>
}

/** Espécies por grupo, com busca. Marca várias, de qualquer grupo. As desativadas só aparecem se já estiverem marcadas. */
export function SpeciesPicker({ terms, selected, onChange, disabled, all = false }: { terms: Pick<CatalogTerms, 'species' | 'groups'>; selected: number[]
  onChange: (selected: number[]) => void; disabled?: boolean; /** Mostra também as desativadas: serve para filtrar e para retirar. */ all?: boolean }) {
  const [query, setQuery] = useState('')
  const [kept] = useState(selected)
  const offered = terms.species.filter(s => all || s.active || selected.includes(s.id) || kept.includes(s.id))
  const visible = offered.filter(s => matches(query, s.name))
  const groups = [...terms.groups, { id: null, name: 'Outras' }]
  return <div className="cat-species">
    {offered.length > 8 && <Input type="search" aria-label="Buscar espécie" placeholder="Buscar espécie" value={query} disabled={disabled} autoComplete="off" onChange={e => setQuery(e.target.value)} />}
    <div className="cat-species-list">{groups.map(g => {
      const items = visible.filter(s => s.groupId === g.id)
      return items.length > 0 && <fieldset key={g.id ?? 'outras'} disabled={disabled}><legend>{g.name}</legend>{items.map(s =>
        <label className="cat-check" key={s.id}><input type="checkbox" checked={selected.includes(s.id)}
          onChange={e => onChange(e.target.checked ? [...selected, s.id] : selected.filter(id => id !== s.id))} />
          <span>{s.name}{(!s.active || !s.inReplenishment) && <small>{[!s.active && 'Desativada', !s.inReplenishment && 'Fora da Reposição'].filter(Boolean).join(' · ')}</small>}</span></label>)}</fieldset>
    })}
    {!visible.length && <p className="cat-hint">{query ? 'Nenhuma espécie com esse nome.' : 'Nenhuma espécie cadastrada.'}</p>}</div>
  </div>
}

export const failure = (error: unknown, fallback: string) => error instanceof Error ? error.message : fallback
