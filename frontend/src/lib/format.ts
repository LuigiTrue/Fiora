/**
 * Formatação numérica única do Fiora, em pt-BR. É só apresentação: nada aqui arredonda o que vai ao servidor
 * ou o que fica gravado. Regras (docs/decisoes-noite.md, Fase 2):
 * - quantidade: inteiro em unidade contável (UN, AMP, FR, CP, CX…) a partir de 1; até 1 casa nas frações reais;
 * - média por dia ou mês: até 1 casa, e "< 0,1" para consumo positivo menor;
 * - dinheiro: sempre 2 casas; compacto nos KPIs (R$ 1,2 mi, R$ 350 mil) com o valor exato em `money` no title;
 * - dias de cobertura: inteiro, truncado (14,6 dias ainda é crítico abaixo de 15), e "> 1 ano" acima de 365;
 * - percentual: até 1 casa.
 */

type Value = number | null | undefined

// O Intl escreve "-0" quando um negativo pequeno arredonda para zero (-0,03% vira "-0%"): zero sai sem sinal.
const fractions = (min: number, max: number) => {
  const base = new Intl.NumberFormat('pt-BR', { minimumFractionDigits: min, maximumFractionDigits: max })
  return { format: (value: number) => base.format(value).replace(/^-(?=0(?:,0+)?$)/, '') }
}
const integer = fractions(0, 0)
const upToOne = fractions(0, 1)
const currency = new Intl.NumberFormat('pt-BR', { style: 'currency', currency: 'BRL', minimumFractionDigits: 2, maximumFractionDigits: 2 })
const subCent = new Intl.NumberFormat('pt-BR', { style: 'currency', currency: 'BRL', maximumSignificantDigits: 2 })
const known = (value: Value): value is number => value != null && Number.isFinite(value)

/** Unidades de estoque contadas por peça. As demais (mL, L, g, kg, m…) admitem fração real. */
const COUNTABLE = new Set([
  'UN', 'UND', 'UNID', 'UNI', 'UNIDADE', 'PC', 'PECA', 'AMP', 'AMPOLA', 'FR', 'FRS', 'FRASCO', 'FA', 'F/A', 'CP', 'CPR', 'COMP',
  'CAP', 'CAPS', 'CX', 'CAIXA', 'PCT', 'PACOTE', 'BOLSA', 'BOL', 'ENV', 'ENVELOPE', 'SACHE', 'TB', 'TUBO', 'BISNAGA', 'RL', 'ROLO',
  'PAR', 'GL', 'GALAO', 'KIT', 'JG', 'JOGO', 'CJ', 'CONJUNTO', 'LATA', 'POTE', 'FD', 'FARDO', 'RESMA', 'BL', 'BLISTER', 'SER', 'SERINGA', 'DZ',
])

export const isCountable = (unit?: string | null) => !!unit && COUNTABLE.has(unit.trim().toUpperCase().replace(/\.$/, ''))

const withUnit = (text: string, unit?: string | null) => unit?.trim() ? `${text} ${unit.trim()}` : text

/** Quantidade de estoque, consumo ou pedido. Inteiro em unidade contável (a partir de 1); até 1 casa nas demais. */
export function quantity(value: Value, unit?: string | null, empty = 'Sem registro') {
  if (!known(value)) return empty
  return withUnit((isCountable(unit) && Math.abs(value) >= 1 ? integer : upToOne).format(value), unit)
}

/** Média por dia ou por mês: até 1 casa. Consumo positivo abaixo de 0,05 aparece como "< 0,1" para não virar zero. */
export function rate(value: Value, unit?: string | null, empty = 'Sem consumo') {
  if (!known(value)) return empty
  return withUnit(value > 0 && value < 0.05 ? '< 0,1' : upToOne.format(value), unit)
}

/** Dinheiro com 2 casas. Preço unitário abaixo de meio centavo mantém 2 algarismos significativos para não virar R$ 0,00. */
export function money(value: Value, empty = 'Sem preço') {
  if (!known(value)) return empty
  // `value || 0` troca o zero negativo por zero: "-R$ 0,00" não existe.
  return value !== 0 && Math.abs(value) < 0.005 ? subCent.format(value) : currency.format(value || 0)
}

/** Dinheiro compacto para KPI e eixo: R$ 1,2 mi, R$ 350 mil, R$ 1,2 mil, R$ 980,00. Ponha `money(value)` no title. */
export function moneyCompact(value: Value, empty = 'Sem valor') {
  if (!known(value)) return empty
  const abs = Math.abs(value)
  const sign = value < 0 ? '-' : ''
  if (abs >= 1e9) return `${sign}R$\u00a0${upToOne.format(abs / 1e9)} bi`
  if (abs >= 1e6) return `${sign}R$\u00a0${upToOne.format(abs / 1e6)} mi`
  if (abs >= 1e4) return `${sign}R$\u00a0${integer.format(abs / 1e3)} mil`
  if (abs >= 1e3) return `${sign}R$\u00a0${upToOne.format(abs / 1e3)} mil`
  return money(value)
}

/** Dias de cobertura: inteiro truncado; acima de 365, "> 1 ano". */
export function days(value: Value, empty = 'Sem consumo') {
  if (!known(value)) return empty
  if (value > 365) return '> 1 ano'
  const whole = Math.max(0, Math.floor(value))
  return `${integer.format(whole)} ${whole === 1 ? 'dia' : 'dias'}`
}

/** Percentual com até 1 casa. Use `fraction` quando o valor vem entre 0 e 1 e `sign` para variação (+3,2%). */
export function percent(value: Value, options: { fraction?: boolean; sign?: boolean } = {}, empty = '—') {
  if (!known(value)) return empty
  const n = options.fraction ? value * 100 : value
  const text = upToOne.format(n)
  return `${options.sign && n > 0 && text !== '0' ? '+' : ''}${text}%`
}

/** Contagem inteira com separador de milhar (itens, notas, linhas). */
export const count = (value: number) => integer.format(value)

/** Número genérico com até 1 casa (giro, prazo médio, razões). */
export const decimal = (value: number) => upToOne.format(value)

/** Nomes históricos usados pelas telas de estoque e compras. */
export const brl = (value: Value) => money(value)
export const qty = (value: Value, unit = '') => quantity(value, unit)
