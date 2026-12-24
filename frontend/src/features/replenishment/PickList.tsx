import { useEffect, useId, useRef, useState, type FormEvent } from 'react'
import { PackageCheck } from 'lucide-react'
import { Quantity, Unit } from '@/components/shared/Quantity'
import { siteLabel, type DailyProduct, type ReplenishmentLine, type ReplenishmentLot } from '@/api/replenishmentPlan'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { quantity } from '@/lib/format'
import { ItemName } from '@/features/stock/presentation'
import { useProductScope } from '@/lib/useProductScope'
import { kindOrder, kindTitle, lineKey, Lots, Note, pickedText, plural, shortfallText, sourcesText } from './parts'
import type { Mark, Undo } from './usePlan'

const hub = '1059'
const valid = (text: string) => /^\d+([.,]\d{1,3})?$/.test(text.trim()) && Number(text.replace(',', '.')) > 0
const parse = (text: string) => Number(text.trim().replace(',', '.'))

/** Ajuste do que foi separado: quantidade por lote e, se preciso, um lote que não estava na sugestão. */
function Adjust({ product, line, busy, save, cancel }: {
  product: DailyProduct; line: ReplenishmentLine; busy: boolean
  save: (lots: ReplenishmentLot[]) => void; cancel: () => void
}) {
  const id = useId()
  const [amounts, setAmounts] = useState(() => line.lots.map(l => String(l.quantity).replace('.', ',')))
  const [batch, setBatch] = useState('')
  const [extra, setExtra] = useState('')
  const [error, setError] = useState('')
  function submit(event: FormEvent) {
    event.preventDefault()
    const lots = line.lots.map((lot, i) => ({ ...lot, text: amounts[i] })).filter(l => l.text.trim() !== '' && l.text.trim() !== '0')
    if (lots.some(l => !valid(l.text))) return setError('Confere as quantidades: números maiores que zero, com até três casas.')
    const picked: ReplenishmentLot[] = lots.map(l => ({ batch: l.batch, expiry: l.expiry, quantity: parse(l.text) }))
    if (batch.trim() || extra.trim()) {
      if (!batch.trim()) return setError('Faltou o número do outro lote.')
      if (!valid(extra)) return setError('Faltou a quantidade do outro lote.')
      if (picked.some(l => l.batch === batch.trim())) return setError('Esse lote já está na lista. Ajuste a quantidade dele.')
      picked.push({ batch: batch.trim(), expiry: null, quantity: parse(extra) })
    }
    if (!picked.length) return setError('Informe ao menos um lote com quantidade.')
    setError('')
    save(picked)
  }
  return <form className="rp-adjust" onSubmit={submit} aria-label={'Ajustar separação de ' + product.name}>
    {line.lots.map((lot, i) => <label key={lot.batch}>
      <span>Lote {lot.batch} <small>(<Unit unit={product.unit} />)</small></span>
      <Input inputMode="decimal" value={amounts[i]} disabled={busy}
        onChange={e => setAmounts(values => values.map((v, j) => j === i ? e.target.value : v))} />
    </label>)}
    <div className="rp-adjust-extra">
      <label htmlFor={id + '-batch'}><span>Outro lote</span><Input id={id + '-batch'} value={batch} maxLength={100} disabled={busy}
        autoComplete="off" onChange={e => setBatch(e.target.value)} /></label>
      <label htmlFor={id + '-qty'}><span>Quantidade <small>(<Unit unit={product.unit} />)</small></span><Input id={id + '-qty'} inputMode="decimal"
        value={extra} disabled={busy} onChange={e => setExtra(e.target.value)} /></label>
    </div>
    {error && <p className="rp-field-error" role="alert">{error}</p>}
    <div className="rp-actions">
      <Button type="submit" disabled={busy}>{busy ? 'Gravando…' : 'Gravar separação'}</Button>
      <Button type="button" variant="outline" disabled={busy} onClick={cancel}>Cancelar</Button>
    </div>
  </form>
}

function PickCard({ product, line, site, editable, busy, me, mark, undo }: {
  product: DailyProduct; line: ReplenishmentLine; site: string; editable: boolean; busy: boolean; me: string; mark: Mark; undo: Undo
}) {
  const [adjusting, setAdjusting] = useState(false)
  const card = useRef<HTMLLIElement>(null)
  // O botão clicado some quando o cartão muda de estado; o foco fica no cartão, no controle que sobrou.
  const refocus = useRef<string | null>(null)
  useEffect(() => {
    const target = refocus.current
    if (!target || busy) return
    refocus.current = null
    card.current?.querySelector<HTMLElement>(target)?.focus()
  }, [line.pick, adjusting, busy])
  const others = product.lines.filter(l => l !== line && l.source)
  const unit = product.unit
  if (line.pick) return <li className="rp-pick" data-state="done" aria-busy={busy} ref={card}>
    <div className="rp-pick-head">
      <span className="rp-pick-name"><ItemName name={product.name} code={product.code} unit={unit} /></span>
      <span className="rp-pick-qty"><PackageCheck size={16} aria-hidden="true" /><Quantity value={line.quantity} unit={unit} /></span>
    </div>
    <p className="rp-pick-done">
      <span>{pickedText(line, line.pick, me)} · {line.lots.map(l => `${l.batch} (${quantity(l.quantity, unit)})`).join(', ')}</span>
      {editable && <button type="button" className="rp-text-button" disabled={busy}
        onClick={() => { refocus.current = 'button'; void undo(product, line) }}>
        {busy ? 'Desfazendo…' : 'Desfazer'}</button>}
    </p>
  </li>
  return <li className="rp-pick" data-state="pending" aria-busy={busy} ref={card}>
    <div className="rp-pick-head">
      <span className="rp-pick-name"><ItemName name={product.name} code={product.code} unit={unit} /></span>
      <span className="rp-pick-qty"><Quantity value={line.quantity} unit={unit} /></span>
    </div>
    <Lots lots={line.lots} unit={unit} />
    {(others.length > 0 || product.shortfall > 0) && <p className="rp-pick-more">
      {others.length > 0 && <span>Para o {site}: {sourcesText(product)}.</span>}
      {product.shortfall > 0 && <span className="rp-critical">{shortfallText(product)}</span>}
    </p>}
    {editable && (adjusting
      ? <Adjust product={product} line={line} busy={busy} cancel={() => { refocus.current = '[data-adjust]'; setAdjusting(false) }}
          save={lots => { refocus.current = 'button'; void mark(product, line, lots).then(ok => { if (ok) setAdjusting(false) }) }} />
      : <div className="rp-actions">
          <Button disabled={busy} onClick={() => { refocus.current = 'button'; void mark(product, line) }}
            aria-label={`Marcar ${product.name} como separado`}>{busy ? 'Marcando…' : 'Separado'}</Button>
          <button type="button" className="rp-text-button" data-adjust disabled={busy}
            onClick={() => { refocus.current = 'input'; setAdjusting(true) }}>Separei diferente</button>
        </div>)}
  </li>
}

/** Lista para quem separa no 1059, pensada para o celular: um cartão por produto, os lotes na ordem FEFO e um toque para marcar. */
export function PickList({ site, products, editable, me, busy, mark, undo, openRequests }: {
  site: string; products: DailyProduct[]; editable: boolean; me: string; busy: ReadonlySet<string>
  mark: Mark; undo: Undo; openRequests: () => void
}) {
  const scoped = useProductScope().active
  const [hideDone, setHideDone] = useState(false)
  const rows = products.flatMap(product => product.lines.filter(l => l.source === hub).map(line => ({ product, line })))
  const done = rows.filter(r => r.line.pick).length
  const elsewhere = products.filter(p => p.lines.some(l => l.source !== hub && !l.pick) || (p.shortfall > 0 && !p.lines.some(l => l.source === hub))).length
  const visible = hideDone ? rows.filter(r => !r.line.pick) : rows
  return <section className="rp-panel" aria-labelledby="rp-pick-title">
    <div className="rp-panel-head">
      <div>
        <h2 id="rp-pick-title">Separar no {siteLabel(hub)}</h2>
        <p>Para o {siteLabel(site)}. Lotes na ordem de vencimento: o primeiro da lista sai primeiro.</p>
      </div>
      {rows.length > 0 && <Button size="sm" variant={hideDone ? 'secondary' : 'outline'} aria-pressed={hideDone}
        onClick={() => setHideDone(v => !v)}>Esconder separados</Button>}
    </div>
    {rows.length > 0 && <div className="rp-progress">
      <span>{done} de {plural(rows.length, 'produto separado', 'produtos separados')}</span>
      <progress max={rows.length} value={done} aria-label={`Separação no 1059: ${done} de ${rows.length}`} />
    </div>}
    {rows.length === 0 ? <p className="rp-empty">{scoped ? `Nada desse tipo e espécie no 1059 para o ${site}.` : `Sem novidade no 1059 para o ${site}.`}</p>
      : visible.length === 0 ? <p className="rp-empty">{scoped ? 'Tudo desse tipo e espécie já foi separado.' : 'Tudo separado. Menos uma labuta no dia.'}</p>
      : kindOrder.map(kind => {
        const group = visible.filter(r => r.product.kind === kind)
        if (!group.length) return null
        return <div className="rp-kind" key={kind ?? 'none'}>
          <h3>{kindTitle(kind)} <small>{group.length}</small></h3>
          <ul className="rp-picks">{group.map(({ product, line }) => <PickCard key={product.itemId} product={product} line={line} site={site}
            editable={editable} me={me} busy={busy.has(lineKey(site, product.itemId, line.source))} mark={mark} undo={undo} />)}</ul>
        </div>
      })}
    {elsewhere > 0 && <Note>
      {plural(elsewhere, 'produto vem', 'produtos vêm')} da CAF, do Almoxarifado ou não tem saldo em nenhuma origem.{' '}
      <button type="button" className="rp-text-button" onClick={openRequests}>Ver em Solicitar</button>
    </Note>}
  </section>
}
