import { useId, useState } from 'react'
import { Input } from '@/components/ui/input'
import { periodProblem, type Period } from '@/lib/period'
import './period-filter.css'

/** Período de emissão, com início e fim. Só avisa quem usa quando as duas datas formam um período válido. */
export function PeriodFilter({ legend, value, max, onChange }: { legend: string; value: Period; max: string; onChange: (period: Period) => void }) {
  const [draft, setDraft] = useState(value)
  const [applied, setApplied] = useState(value)
  const help = useId()
  // Mudança vinda de fora (limpar filtros, voltar do navegador) substitui o que estava digitado.
  if (applied.from !== value.from || applied.to !== value.to) { setApplied(value); setDraft(value) }
  const problem = periodProblem(draft)
  function change(next: Period) {
    setDraft(next)
    if (!periodProblem(next)) onChange(next)
  }
  return <fieldset className="period-filter">
    <legend className="sr-only">{legend}</legend>
    <span aria-hidden="true">{legend}</span>
    <Input type="date" aria-label="De" max={max} value={draft.from} aria-invalid={problem ? true : undefined} aria-describedby={problem ? help : undefined}
      onChange={e => change({ ...draft, from: e.target.value })} />
    <span aria-hidden="true">a</span>
    <Input type="date" aria-label="Até" max={max} value={draft.to} aria-invalid={problem ? true : undefined} aria-describedby={problem ? help : undefined}
      onChange={e => change({ ...draft, to: e.target.value })} />
    <span id={help} role="status" className="period-problem">{problem}</span>
  </fieldset>
}
