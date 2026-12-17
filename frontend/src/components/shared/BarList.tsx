import type { ReactNode } from 'react'
import './bar-list.css'

export type Bar = {
  key: string
  label: ReactNode
  /** Linha secundária sob o rótulo (período, saldo). */
  detail?: ReactNode
  value: number
  /** Valor já formatado, escrito na ponta da barra. */
  display: string
  /** Frase completa para leitor de tela quando a linha é um botão. */
  description: string
}

/**
 * Barras horizontais de uma série: mesma cor, base comum à esquerda e o valor na ponta.
 * Com `onSelect`, cada linha vira um botão que filtra o detalhe (clicar de novo limpa o filtro).
 * A tabela do bloco continua sendo a versão completa dos dados.
 * Ajuste a largura do rótulo e a reserva da ponta com --bar-label e --bar-tip na classe passada.
 */
export function BarList({ label, bars, selected, onSelect, className = '' }: {
  label: string
  bars: Bar[]
  selected?: string | null
  onSelect?: (key: string | null) => void
  className?: string
}) {
  const max = Math.max(0, ...bars.map(b => b.value))
  return <ol className={'bar-list ' + className} aria-label={label}>{bars.map(bar => {
    const ratio = max > 0 && bar.value > 0 ? bar.value / max : 0
    const content = <>
      <span className="bar-label"><span>{bar.label}</span>{bar.detail && <small>{bar.detail}</small>}</span>
      <span className="bar-track">
        {/* Valor positivo nunca some: no mínimo 3px de barra. */}
        <i aria-hidden="true" style={{ width: ratio ? `max(3px, calc((100% - var(--bar-tip)) * ${ratio.toFixed(4)}))` : 0 }} />
        <strong className="bar-value">{bar.display}</strong>
      </span>
    </>
    return <li key={bar.key}>{onSelect
      ? <button type="button" className="bar-row" aria-pressed={selected === bar.key} aria-label={bar.description}
        onClick={() => onSelect(selected === bar.key ? null : bar.key)}>{content}</button>
      : <div className="bar-row">{content}</div>}</li>
  })}</ol>
}
