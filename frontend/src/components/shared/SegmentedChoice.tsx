import { useId } from 'react'
import './segmented-choice.css'

export type Choice<T extends string> = { value: T; label: string }

type Props<T extends string> = {
  legend: string
  value: T | null
  options: Choice<T>[]
  onChange: (value: T) => void
  disabled?: boolean
  /** Esconde a legenda na tela; leitores de tela continuam a ouvir. */
  hideLegend?: boolean
  size?: 'sm' | 'md'
}

/**
 * Escolha única entre poucas opções sempre visíveis (tipo do produto, destino, modo de ver). São botões de opção nativos:
 * Tab entra no grupo e as setas trocam a escolha. Sem valor, nenhuma opção fica marcada.
 */
export function SegmentedChoice<T extends string>({ legend, value, options, onChange, disabled, hideLegend, size = 'md' }: Props<T>) {
  const name = useId()
  return <fieldset className="seg-choice" data-size={size} disabled={disabled}>
    <legend className={hideLegend ? 'sr-only' : 'seg-choice-legend'}>{legend}</legend>
    <div className="seg-choice-options">{options.map(option =>
      <label key={option.value} className="seg-choice-option">
        <input type="radio" name={name} value={option.value} checked={value === option.value} onChange={() => onChange(option.value)} />
        <span>{option.label}</span>
      </label>)}
    </div>
  </fieldset>
}
