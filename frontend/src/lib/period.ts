/** Período das telas de SC: no máximo 3 meses, a mesma regra que a API confere. Datas em aaaa-mm-dd. */
export const PERIOD_MONTHS = 3

/** Soma meses mantendo o dia; quando o mês é mais curto, vale o último dia dele (31/05 menos 3 meses = 28/02). */
export function addMonths(iso: string, months: number) {
  const [year, month, day] = iso.split('-').map(Number)
  const last = new Date(Date.UTC(year, month + months, 0)).getUTCDate()
  return new Date(Date.UTC(year, month - 1 + months, Math.min(day, last))).toISOString().slice(0, 10)
}

export type Period = { from: string; to: string }
const complete = (iso: string) => /^2\d{3}-\d{2}-\d{2}$/.test(iso) && !Number.isNaN(Date.parse(iso))

/** O que falta para o período valer; null quando está certo. */
export function periodProblem({ from, to }: Period) {
  if (!complete(from) || !complete(to)) return 'Preencha as duas datas.'
  if (to < from) return 'O fim vem antes do início.'
  return addMonths(to, -PERIOD_MONTHS) > from ? `O período vai até ${PERIOD_MONTHS} meses.` : null
}

/** Período aberto (vencimento): uma das datas pode faltar, e não há limite de meses. */
export function rangeProblem({ from, to }: Period) {
  if ((from && !complete(from)) || (to && !complete(to))) return 'Confira a data digitada.'
  return from && to && to < from ? 'O fim vem antes do início.' : null
}

export const lastMonths = (today: string): Period => ({ from: addMonths(today, -PERIOD_MONTHS), to: today })

/** Período do endereço (`?de=&ate=`). Incompleto ou acima do limite, vale o padrão dos últimos 3 meses. */
export function periodOf(params: URLSearchParams, today: string): Period {
  const asked = { from: params.get('de') ?? '', to: params.get('ate') ?? '' }
  return periodProblem(asked) ? lastMonths(today) : asked
}

/** Grava o período no endereço; o padrão não aparece nele. */
export function writePeriod(params: URLSearchParams, period: Period, today: string) {
  const standard = lastMonths(today)
  if (period.from === standard.from && period.to === standard.to) { params.delete('de'); params.delete('ate') }
  else { params.set('de', period.from); params.set('ate', period.to) }
}
