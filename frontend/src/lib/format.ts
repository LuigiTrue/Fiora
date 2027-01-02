import { unitInfo, unitLabel } from '@/lib/units'

/**
 * Formatação numérica única do Fiora, em pt-BR. É só apresentação: nada aqui arredonda o que vai ao servidor
 * ou o que fica gravado. Regras (skill design-system, seção Números):
 * - quantidade: inteiro com milhar; até 1 casa abaixo de 1 e, em mL, L e kg, abaixo de 10; unidade sempre pela sigla (units.ts);
 * - média por dia ou mês: até 1 casa, e "< 0,1" para consumo positivo menor;
 * - dinheiro: 2 casas; preço unitário abaixo de R$ 0,10 com até 4;
 * - card de resumo: abreviado a partir de 10 mil (12,4 mil; R$ 1,2 mi), com o valor completo no title;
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
const full = fractions(0, 6)
const currency = new Intl.NumberFormat('pt-BR', { style: 'currency', currency: 'BRL', minimumFractionDigits: 2, maximumFractionDigits: 2 })
const unitCurrency = new Intl.NumberFormat('pt-BR', { style: 'currency', currency: 'BRL', minimumFractionDigits: 2, maximumFractionDigits: 4 })
const subCent = new Intl.NumberFormat('pt-BR', { style: 'currency', currency: 'BRL', maximumSignificantDigits: 2 })
const known = (value: Value): value is number => value != null && Number.isFinite(value)

const withUnit = (text: string, unit?: string | null) => unit?.trim() ? `${text} ${unitLabel(unit)}` : text

// Abaixo de 10, a casa decimal ainda pesa na dose ou no volume; acima, a quantidade é inteira em qualquer unidade.
const MEASURED = new Set(['ML', 'L', 'KG'])
const fractional = (value: number, unit?: string | null) => Math.abs(value) < 1 || (Math.abs(value) < 10 && MEASURED.has(unitInfo(unit)?.sigla ?? ''))

/** Só o número da quantidade, sem a unidade (o StatCard e o `Quantity` escrevem a unidade à parte). */
export function amount(value: Value, unit?: string | null, empty = 'Sem registro') {
  if (!known(value)) return empty
  if (value > 0 && value < 0.05) return '< 0,1'
  return (fractional(value, unit) ? upToOne : integer).format(value)
}

/** Quantidade de estoque, consumo ou pedido: inteiro com milhar; até 1 casa abaixo de 1 e abaixo de 10 em mL, L e kg. */
export function quantity(value: Value, unit?: string | null, empty = 'Sem registro') {
  return known(value) ? withUnit(amount(value, unit), unit) : empty
}

/** Valor completo, para o `title` de um número arredondado ou abreviado. */
export const exact = (value: number, unit?: string | null) => withUnit(full.format(value), unit)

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

/** Preço unitário: 2 casas; abaixo de R$ 0,10, até 4, porque em ampola e comprimido o centavo esconde a diferença. */
export function unitPrice(value: Value, empty = 'Sem preço') {
  if (!known(value)) return empty
  const abs = Math.abs(value)
  return abs < 0.1 && abs >= 0.00005 ? unitCurrency.format(value) : money(value)
}

/** Escala do número abreviado, ou nulo abaixo de 10 mil. 999.960 já arredonda para 1 mi, e não para "1.000 mil". */
function scaled(value: number) {
  const abs = Math.abs(value)
  if (abs < 1e4) return null
  for (const [size, name] of [[1e9, 'bi'], [1e6, 'mi']] as const)
    if (Math.round(abs / size * 10) >= 10 && abs >= size * 0.99995) return `${upToOne.format(abs / size)} ${name}`
  return `${upToOne.format(abs / 1e3)} mil`
}

/** Dinheiro em card e eixo: R$ 1,2 mi, R$ 12,4 mil; abaixo de 10 mil, o valor completo. Ponha `money(value)` no title. */
export function moneyCompact(value: Value, empty = 'Sem valor') {
  if (!known(value)) return empty
  const text = scaled(value)
  return text ? `${value < 0 ? '-' : ''}R$\u00a0${text}` : money(value)
}

/** Quantidade em card: 12,4 mil, 1,2 mi; abaixo de 10 mil, o número completo. Ponha `exact(value)` no title. */
export function countCompact(value: Value, unit?: string | null, empty = 'Sem registro') {
  if (!known(value)) return empty
  const text = scaled(value)
  return text ? (value < 0 ? '-' : '') + text : amount(value, unit)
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

/** Contagem com o substantivo no número certo: "1 produto", "1.250 produtos". */
export const plural = (n: number, one: string, many = one + 's') => `${count(n)} ${n === 1 ? one : many}`

const moment = new Intl.DateTimeFormat('pt-BR', { timeZone: 'America/Sao_Paulo', dateStyle: 'short', timeStyle: 'short' })
/** Data ISO (aaaa-mm-dd) em dd/mm/aaaa, sem fuso. */
export const date = (iso: string) => new Date(iso.slice(0, 10) + 'T00:00:00Z').toLocaleDateString('pt-BR', { timeZone: 'UTC' })
const monthShort = new Intl.DateTimeFormat('pt-BR', { month: 'short', timeZone: 'UTC' })
/** Mês abreviado, sem ponto: "dez". */
export const monthLabel = (iso: string) => monthShort.format(new Date(iso.slice(0, 10) + 'T00:00:00Z')).replace('.', '')
/** Data com o mês por extenso abreviado, para lista curta de leitura: "21 dez. 2026". */
export const dateShort = (iso: string) => `${iso.slice(8, 10)} ${monthShort.format(new Date(iso.slice(0, 10) + 'T00:00:00Z'))} ${iso.slice(0, 4)}`
/** Instante (data e hora) no horário de Brasília: "21/12/2026, 16:35". */
export const stamp = (iso: string | null | undefined, empty = '—') => iso ? moment.format(new Date(iso)) : empty

/** Nomes históricos usados pelas telas de estoque e compras. */
export const brl = (value: Value) => money(value)
export const qty = (value: Value, unit = '') => quantity(value, unit)
