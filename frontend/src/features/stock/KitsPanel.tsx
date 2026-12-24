import { useCallback, useState, type FormEvent } from 'react'
import { CalendarClock, PackageX, ShieldCheck } from 'lucide-react'
import { AccessLink } from '@/components/shared/AccessLink'
import { Quantity } from '@/components/shared/Quantity'
import { readKits, removeKit, saveKit, type ExpiringLot, type KitOverview, type KitPart, type KitStock, type KitType } from '@/api/kits'
import { Button } from '@/components/ui/button'
import { Dialog, DialogClose, DialogContent, DialogDescription, DialogTitle, DialogTrigger } from '@/components/ui/dialog'
import { Input } from '@/components/ui/input'
import { useNotifications } from '@/components/layout/Notifications'
import { useProductScope, useScoped } from '@/lib/useProductScope'
import { useServiceRead } from '@/lib/useServiceRead'
import { unitLabel } from '@/lib/units'
import { date, ItemName, Metric, qty, Table } from './presentation'
import { StockLoading } from './StockLoading'
import { StockSelect } from './StockSelect'
import './kits.css'

const nothing: ExpiringLot[] = []
const deadline = (days: number) => days < 0 ? `Vencido há ${-days} ${days === -1 ? 'dia' : 'dias'}` : days === 0 ? 'Vence hoje' : `Em ${days} ${days === 1 ? 'dia' : 'dias'}`
const stockList = (stocks: KitStock[]) => stocks.map(s => s.code).join(', ')

function Exchange({ lots, window }: { lots: ExpiringLot[]; window: number }) {
  const { active } = useProductScope()
  const [stock, setStock] = useState('')
  const stocks = [...new Map(lots.map(l => [l.stockCode, l.stockName])).entries()]
  // O estoque escolhido pode sair da lista com o filtro por tipo e espécie: aí valem todos.
  const chosen = stocks.some(([code]) => code === stock) ? stock : ''
  const shown = lots.filter(l => chosen === '' || l.stockCode === chosen)
  return <section className="stk-panel">
    <div className="stk-panel-title"><div><h2>Troca programada</h2>
      <p className="stk-caption">Lotes de carrinhos, maletas e kits que vencem nos próximos {window} dias. O pedido de compras já soma a troca dos que vencem no horizonte.</p></div>
      {stocks.length > 1 && <StockSelect label="Filtrar por estoque" value={chosen} onChange={setStock}
        options={[{ value: '', label: 'Todos os estoques' }, ...stocks.map(([code, name]) => ({ value: code, label: `${code} · ${name}` }))]} />}</div>
    {shown.length === 0 ? <p className="stk-empty">{active ? `Nenhum lote desse tipo e espécie vence nos próximos ${window} dias.` : `Nenhum lote vence nos próximos ${window} dias.`}</p> :
      <Table title="Lotes para troca" columns={['Estoque', 'Produto', 'Lote', 'Validade', 'Quantidade', 'Prazo']}>
        {shown.map(l => <tr key={l.stockCode + l.itemId + l.batch} data-unmet={l.days < 0 || undefined}>
          <th scope="row">{l.stockCode}<small className="stk-code">{l.stockName}</small></th>
          <td data-label="Produto"><ItemName name={l.name} code={l.code} /></td><td data-label="Lote">{l.batch}</td>
          <td data-label="Validade">{date(l.expiry)}</td><td data-label="Quantidade"><Quantity value={l.quantity} unit={l.unit} /></td><td data-label="Prazo">{deadline(l.days)}</td></tr>)}
      </Table>}
  </section>
}

function Parts({ title, parts }: { title: string; parts: KitPart[] }) {
  return <Table title={title} columns={['Produto', 'Quantidade em cada um']}>
    {parts.map(p => <tr key={p.itemId}><th scope="row"><ItemName name={p.name} code={p.code} /></th><td data-label="Quantidade em cada um"><Quantity value={p.quantity} unit={p.unit} /></td></tr>)}
  </Table>
}

type Draft = { id: number | null; name: string; stocks: KitStock[]; parts: KitPart[] }

function KitForm({ draft, trigger, done }: { draft: Draft; trigger: string; done: () => Promise<void> }) {
  const [open, setOpen] = useState(false)
  const [name, setName] = useState(draft.name)
  const [stocks, setStocks] = useState(() => new Set(draft.stocks.map(s => s.id)))
  const [parts, setParts] = useState(() => new Map(draft.parts.map(p => [p.itemId, String(p.quantity)])))
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)
  const { notify } = useNotifications()
  const toggle = <T,>(set: Set<T>, value: T) => { const next = new Set(set); if (!next.delete(value)) next.add(value); return next }
  async function submit(event: FormEvent) {
    event.preventDefault()
    setBusy(true)
    setError('')
    try {
      await saveKit(draft.id, { name, stocks: [...stocks], components: [...parts].map(([itemId, quantity]) => ({ itemId, quantity: Number(quantity) })) })
      setOpen(false)
      notify(`Composição de ${name.trim()} confirmada. Recalcule os pedidos em revisão para usar a nova recomposição.`)
      await done()
    } catch (e) { setError(e instanceof Error ? e.message : 'A composição não foi salva. Tente de novo.') }
    finally { setBusy(false) }
  }
  return <Dialog open={open} onOpenChange={setOpen}><DialogTrigger asChild><Button variant={draft.id == null ? 'default' : 'outline'} size="sm">{trigger}</Button></DialogTrigger>
    <DialogContent className="kit-dialog"><DialogTitle>{draft.id == null ? 'Confirmar composição padrão' : 'Editar ' + draft.name}</DialogTitle>
      <DialogDescription>Confira a quantidade de cada produto em um carrinho, maleta ou kit deste tipo. Desmarque o que não faz parte do padrão.</DialogDescription>
      <form className="kit-form" onSubmit={e => void submit(e)}>
        <label className="kit-field">Nome do tipo<Input required maxLength={120} value={name} onChange={e => setName(e.target.value)} placeholder="Ex.: Carrinho de parada adulto" /></label>
        <fieldset><legend>Estoques deste tipo</legend>
          {draft.stocks.map(s => <label key={s.id} className="kit-check"><input type="checkbox" checked={stocks.has(s.id)} onChange={() => setStocks(set => toggle(set, s.id))} />{s.code} · {s.name}</label>)}</fieldset>
        <fieldset><legend>Composição ({parts.size} de {draft.parts.length} produtos)</legend>
          <ul className="kit-parts">{draft.parts.map(p => <li key={p.itemId}>
            <label className="kit-check"><input type="checkbox" checked={parts.has(p.itemId)}
              onChange={() => setParts(map => { const next = new Map(map); if (!next.delete(p.itemId)) next.set(p.itemId, String(p.quantity)); return next })} />
              <span><strong>{p.name}</strong><small className="stk-code">{p.code}</small></span></label>
            {parts.has(p.itemId) && <label className="kit-qty"><span className="sr-only">Quantidade de {p.name} ({unitLabel(p.unit)})</span>
              <Input type="number" min={0.001} step="any" required value={parts.get(p.itemId)} onChange={e => setParts(map => new Map(map).set(p.itemId, e.target.value))} />
              <span aria-hidden="true">{unitLabel(p.unit)}</span></label>}</li>)}</ul></fieldset>
        {error && <p role="alert" className="kit-error">{error}</p>}
        <footer className="kit-actions"><DialogClose asChild><Button type="button" variant="outline">Cancelar</Button></DialogClose>
          <Button type="submit" disabled={busy || stocks.size === 0 || parts.size === 0}>{busy ? 'Salvando…' : 'Confirmar composição'}</Button></footer>
      </form>
    </DialogContent></Dialog>
}

function Remove({ type, done }: { type: KitType; done: () => Promise<void> }) {
  const { notify } = useNotifications()
  async function remove() {
    try { await removeKit(type.id); notify(`Tipo ${type.name} excluído. Os estoques voltam para os grupos sugeridos.`); await done() }
    catch (e) { notify(e instanceof Error ? e.message : 'O tipo não foi excluído. Tente de novo.') }
  }
  return <Dialog><DialogTrigger asChild><Button variant="outline" size="sm">Excluir tipo</Button></DialogTrigger>
    <DialogContent><DialogTitle>Excluir {type.name}?</DialogTitle>
      <DialogDescription>A composição deixa de entrar no pedido como recomposição. Os estoques continuam classificados como carrinho, maleta ou kit.</DialogDescription>
      <footer className="kit-actions"><DialogClose asChild><Button variant="outline">Manter tipo</Button></DialogClose>
        <DialogClose asChild><Button onClick={() => void remove()}>Excluir tipo</Button></DialogClose></footer>
    </DialogContent></Dialog>
}

function Compositions({ types, suggestions, editable, reload }: { types: KitType[]; suggestions: { stocks: KitStock[]; components: KitPart[] }[]; editable: boolean; reload: () => Promise<void> }) {
  return <section className="stk-panel">
    <div className="stk-panel-title"><div><h2>Composição padrão</h2>
      <p className="stk-caption">O Fiora agrupa os estoques que guardam quase os mesmos produtos e sugere o núcleo: o que está em todos, com a quantidade mais frequente.
        Depois de confirmada, a composição vira o mínimo do estoque central no pedido de compras.</p></div></div>
    {types.length === 0 && suggestions.length === 0 && <p className="stk-empty">Nenhum estoque classificado como carrinho, maleta ou kit. Classifica em Configurações → Estoques.
      {' '}<AccessLink to="/Configuracoes?aba=stores">Classificar estoques</AccessLink></p>}
    {suggestions.map(s => <article key={stockList(s.stocks)} className="kit-group" data-pending>
      <header><div><h3>Grupo sugerido · {s.stocks.length} {s.stocks.length === 1 ? 'estoque' : 'estoques'}</h3>
        <p className="stk-caption">{s.stocks.map(x => `${x.code} ${x.name}`).join(' · ')}</p></div>
        {editable && s.components.length > 0 && <KitForm trigger="Confirmar composição" draft={{ id: null, name: '', stocks: s.stocks, parts: s.components }} done={reload} />}</header>
      {s.components.length === 0 ? <p className="stk-empty">Nenhum produto aparece em todos os estoques do grupo. Confira os estoques em Configurações.</p>
        : <Parts title={'Composição sugerida para ' + stockList(s.stocks)} parts={s.components} />}
    </article>)}
    {types.map(t => <article key={t.id} className="kit-group">
      <header><div><h3>{t.name}</h3>
        <p className="stk-caption">Confirmado por {t.confirmedBy} em {date(t.confirmedAt)} · {t.stocks.length === 0 ? 'nenhum estoque ativo' : t.stocks.map(x => x.code).join(', ')}</p></div>
        {editable && <div className="kit-actions"><KitForm trigger="Editar" draft={{ id: t.id, name: t.name, stocks: t.stocks, parts: t.components }} done={reload} /><Remove type={t} done={reload} /></div>}</header>
      <Parts title={'Composição de ' + t.name} parts={t.components} />
    </article>)}
  </section>
}

export function KitsPanel() {
  const read = useCallback((signal: AbortSignal) => readKits(signal), [])
  const { data: first, loading, error, retry } = useServiceRead(read)
  const [fresh, setFresh] = useState<KitOverview>()
  const data = fresh ?? first
  const expiring = useScoped(data?.expiring ?? nothing)
  async function reload() {
    try { setFresh(await readKits()) }
    catch { retry() }
  }
  if (loading && !fresh) return <StockLoading section="carrinhos" />
  if (error || !data) return <section className="stk-panel"><p role="alert">Falha ao consultar carrinhos e maletas. {error}</p><Button onClick={retry}>Tentar novamente</Button></section>
  const expired = expiring.filter(l => l.days < 0).length
  return <>
    <div className="stk-metrics">
      <Metric icon={CalendarClock} label="Lotes para troca" value={qty(expiring.length)} detail={`Próximos ${data.window} dias`} />
      <Metric icon={PackageX} label="Lotes já vencidos" value={qty(expired)} detail="Trocar antes dos demais" />
      <Metric icon={ShieldCheck} label="Tipos confirmados" value={qty(data.types.length)}
        detail={data.suggestions.length ? `${data.suggestions.length} ${data.suggestions.length === 1 ? 'grupo para confirmar' : 'grupos para confirmar'}` : 'Nenhum grupo pendente'} />
    </div>
    <Exchange lots={expiring} window={data.window} />
    <Compositions types={data.types} suggestions={data.suggestions} editable={data.editable} reload={reload} />
  </>
}
