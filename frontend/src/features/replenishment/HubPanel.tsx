import { useId, useState, type FormEvent } from 'react'
import { CalendarClock, PackageCheck, PackagePlus, Siren } from 'lucide-react'
import { hubDays, type DailyProduct, type HubPlan } from '@/api/replenishmentPlan'
import { StatCard } from '@/components/fiora/shared'
import { SegmentedChoice } from '@/components/shared/SegmentedChoice'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { count as formatCount, quantity, rate } from '@/lib/format'
import { useScoped } from '@/lib/useProductScope'
import { date } from '@/features/stock/presentation'
import { Context, PlanNotes, RefreshButton } from './DailyPanel'
import { plural, tally } from './parts'
import { RequestList } from './RequestList'
import type { PickActions } from './usePlan'

const hub = '1059'
const presets = hubDays.presets.map(n => ({ value: String(n), label: `${n} dias` }))

/** Saldo do 1059 e consumo dos destinos, sob o nome do produto: dá para conferir a conta sem abrir o produto. */
function detail(product: DailyProduct) {
  const use = product.daily == null ? 'sem consumo nos destinos' : `997 e 998 usam ${rate(product.daily, product.unit)} por dia`
  return `No 1059: ${quantity(product.usable, product.unit)} · ${use}${product.expiresBy ? ` · lote vence ${date(product.expiresBy)}` : ''}`
}

/** Cobertura escolhida na hora: atalhos de 5 a 15 dias e um campo para qualquer prazo de 1 a 30. */
function Coverage({ value, choose }: { value: number; choose: (days: number) => void }) {
  const id = useId()
  const preset = presets.some(p => p.value === String(value))
  const [text, setText] = useState(preset ? '' : String(value))
  const [error, setError] = useState('')
  function submit(event: FormEvent) {
    event.preventDefault()
    const days = Number(text.trim())
    if (!/^\d{1,2}$/.test(text.trim()) || days < hubDays.min || days > hubDays.max)
      return setError(`Use de ${hubDays.min} a ${hubDays.max} dias.`)
    setError('')
    choose(days)
  }
  return <div className="rp-coverage">
    <SegmentedChoice legend="Cobrir o 997 e o 998 por" size="sm" value={preset ? String(value) : null} options={presets}
      onChange={v => { setText(''); setError(''); choose(Number(v)) }} />
    <form className="rp-days" onSubmit={submit} noValidate>
      <label htmlFor={id}>Outro prazo</label>
      <span className="rp-days-field">
        <Input id={id} inputMode="numeric" maxLength={2} value={text} autoComplete="off"
          aria-invalid={error ? true : undefined} aria-describedby={error ? id + '-error' : id + '-hint'} onChange={e => setText(e.target.value)} />
        <span id={id + '-hint'}>dias</span>
      </span>
      <Button type="submit" size="sm" variant="outline">Calcular</Button>
      {error && <p className="rp-field-error" id={id + '-error'} role="alert">{error}</p>}
    </form>
  </div>
}

/** Pedido semanal do Fracionamento (1059) à CAF e ao Almoxarifado, com a cobertura escolhida na hora. */
export function HubPanel({ plan, days: chosen, choose, refreshing, refresh, me, busy, actions }: {
  plan: HubPlan; days: number; choose: (days: number) => void; refreshing: boolean; refresh: () => void
  me: string; busy: ReadonlySet<string>; actions: PickActions
}) {
  const days = plan.coverageDays
  const products = useScoped(plan.products)
  const load = tally(products)
  const expiring = products.filter(p => p.expiresBy).length
  return <div className="rp-tab" aria-busy={refreshing}>
    <div className="rp-header rp-header-hub">
      <Coverage value={chosen} choose={choose} />
      <RefreshButton refreshing={refreshing} onClick={refresh} />
    </div>
    <Context mirrorAt={plan.mirrorAt} consumption={plan.consumption} extra={`Pedido para ${plural(days, 'dia', 'dias')} do 997 e do 998`} />
    <PlanNotes mirrorAt={plan.mirrorAt} consumption={plan.consumption} review={load.review} />
    <div className="stats-grid rp-stats">
      <StatCard title="A pedir" value={formatCount(load.open)} unit={load.open === 1 ? 'produto' : 'produtos'} icon={PackagePlus}
        tone={load.open ? 'warning' : 'regular'} description={`Para o 1059 cobrir ${plural(days, 'dia', 'dias')}`} />
      <StatCard title="Sem saldo nas origens" value={formatCount(load.shortage)} unit={load.shortage === 1 ? 'produto' : 'produtos'}
        icon={Siren} tone={load.shortage ? 'critical' : 'regular'} description={load.shortage ? 'A CAF ou o Almoxarifado não cobrem' : 'Todo o pedido tem origem'} />
      <StatCard title="Solicitados" value={formatCount(load.separated)} unit={load.separated === 1 ? 'produto' : 'produtos'}
        icon={PackageCheck} tone="regular" description="Saem da lista até o próximo espelho" />
      <StatCard title="Vencem no prazo" value={formatCount(expiring)} unit={expiring === 1 ? 'produto' : 'produtos'} icon={CalendarClock}
        tone={expiring ? 'warning' : 'regular'} description={`Lote do 1059 vence em até ${plural(days, 'dia', 'dias')}`} />
    </div>
    <RequestList site={hub} products={products} editable={plan.editable} me={me} busy={busy} mark={actions.mark} undo={actions.undo}
      markAll={actions.markAll} today={plan.today} titleId="rp-hub-title" title="Solicitar para o 1059" detail={detail}
      intro="Uma solicitação à CAF e outra ao Almoxarifado, por tipo."
      empty={`Sem novidade: o 1059 já cobre ${plural(days, 'dia', 'dias')} do 997 e do 998.`} />
  </div>
}
