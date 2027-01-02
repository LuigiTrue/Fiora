import { useCallback, useState, type KeyboardEvent } from 'react'
import { ArrowLeft, Calculator, ChevronLeft, ChevronRight, ClipboardList, FileText, PackageOpen, Unlink, Warehouse } from 'lucide-react'
import { Link } from 'react-router-dom'
import { itemContext, type ItemContext, type Order, type OrderLine } from '@/api/purchasing'
import { useAccess } from '@/auth/SessionProvider'
import { Quantity, Unit } from '@/components/shared/Quantity'
import { Button } from '@/components/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogTitle } from '@/components/ui/dialog'
import { Skeleton } from '@/components/ui/skeleton'
import { count, dateShort, monthLabel } from '@/lib/format'
import { useProductHref } from '@/lib/useProductHref'
import { useServiceRead } from '@/lib/useServiceRead'
import { ItemCalculation } from './ItemReview'
import type { Run } from './OrderReview'
import { SuggestionTag } from './SuggestionTag'
import './item-dialog.css'

const stocksShown = 6

/** Três meses, três barras: o valor fica escrito em cima, então a cor e a altura só reforçam. */
function Consumption({ line, months }: { line: OrderLine; months: string[] }) {
  const top = Math.max(0, ...line.history.map(m => m?.total ?? 0))
  const partial = line.history.some(m => m?.partial)
  return <section className="pid-panel" aria-labelledby="pid-consumption">
    <header><div><p className="eyebrow">HISTÓRICO</p><h3 id="pid-consumption">Consumo nos últimos 3 meses</h3></div><PackageOpen size={22} aria-hidden="true" /></header>
    <ol className="pid-chart">{months.map((month, i) => {
      const m = line.history[i]
      return <li key={month} data-partial={m?.partial || undefined}>
        <span className="pid-value">{m ? <Quantity value={m.total} /> : '—'}</span>
        <span className="pid-plot" aria-hidden="true">{m != null && m.total > 0 && <i style={{ height: `${(m.total / top) * 100}%` }} />}</span>
        <span className="pid-month">{monthLabel(month)}{m?.partial && <span className="sr-only"> (parcial, {m.days} dias)</span>}{!m && <span className="sr-only"> sem registro</span>}</span>
      </li>
    })}</ol>
    <p className="pid-note">Quantidade total consumida por mês, em <Unit unit={line.unit} />.{partial && ' Barra clara: mês com dias sem registro.'}</p>
  </section>
}

function Stocks({ context, unit }: { context?: ItemContext; unit: string }) {
  const [all, setAll] = useState(false)
  const top = context?.stocks[0]?.quantity ?? 0
  const shown = all ? context?.stocks : context?.stocks.slice(0, stocksShown)
  return <section className="pid-panel" aria-labelledby="pid-stocks">
    <header><div><p className="eyebrow">DISPONIBILIDADE</p><h3 id="pid-stocks">Quantidade por estoque</h3></div>
      {context && <strong className="pid-total"><Quantity value={context.stock} unit={unit} /></strong>}</header>
    {!context ? [1, 2, 3].map(i => <Skeleton key={i} className="pid-sk-row" />) : context.stocks.length === 0 ? <p className="pid-empty">Sem saldo válido em nenhum estoque.</p>
      : <ul className="pid-stocks">{shown!.map(s => <li key={s.code}>
        <Warehouse size={17} aria-hidden="true" /><span>{s.name}{!s.counts && <small>Fora do saldo da sugestão</small>}</span>
        <strong><Quantity value={s.quantity} unit={unit} /></strong>
        <span className="pid-track" aria-hidden="true"><i style={{ width: `${Math.max(1, (s.quantity / top) * 100)}%` }} /></span>
      </li>)}</ul>}
    {context && context.stocks.length > stocksShown && !all && <Button variant="ghost" size="sm" onClick={() => setAll(true)}>Mostrar mais {context.stocks.length - stocksShown}</Button>}
  </section>
}

function Entries({ context }: { context?: ItemContext }) {
  return <section className="pid-panel pid-entries" aria-labelledby="pid-entries">
    <header><div><p className="eyebrow">MOVIMENTAÇÕES</p><h3 id="pid-entries">Últimas entradas registradas</h3></div><PackageOpen size={22} aria-hidden="true" /></header>
    {!context ? <div className="pid-sk-list">{[1, 2, 3].map(i => <Skeleton key={i} className="pid-sk-row" />)}</div>
      : context.entries.length === 0 ? <p className="pid-empty">Nenhuma entrada com nota fiscal importada.</p>
      : <div className="pid-scroll"><table aria-labelledby="pid-entries">
        <thead><tr><th scope="col">Entrada</th><th scope="col">Data</th><th scope="col" className="numeric">Quantidade</th><th scope="col">Solicitação de compra</th></tr></thead>
        <tbody>{context.entries.map((e, i) => <tr key={i}>
          <th scope="row" className="pid-code">{e.entryCode ?? (e.invoice ? 'NF ' + e.invoice : 'Sem código')}</th>
          <td>{dateShort(e.date)}</td>
          <td className="numeric"><Quantity value={e.quantity} unit={e.unit} /></td>
          <td>{e.solicitations.length ? <span className="pid-code">{e.solicitations.join(', ')}</span>
            : <span className="pid-unlinked"><Unlink size={13} aria-hidden="true" />Sem solicitação vinculada</span>}</td>
        </tr>)}</tbody></table></div>}
  </section>
}

function OpenSolicitations({ context, unit }: { context?: ItemContext; unit: string }) {
  return <section className="pid-panel" aria-labelledby="pid-open">
    <header><div><p className="eyebrow">EM ABERTO</p><h3 id="pid-open">Solicitações do produto</h3></div><ClipboardList size={22} aria-hidden="true" /></header>
    {!context ? <div className="pid-sk-list">{[1, 2].map(i => <Skeleton key={i} className="pid-sk-row" />)}</div>
      : context.solicitations.length === 0 ? <p className="pid-empty">Nenhuma SC em aberto com este produto.</p>
      : <table className="pid-open" aria-labelledby="pid-open"><thead><tr><th scope="col">Código da SC</th><th scope="col" className="numeric">Quantidade pendente</th></tr></thead>
        <tbody>{context.solicitations.map(s => <tr key={s.number}><th scope="row" className="pid-code">{s.number}</th>
          <td className="numeric"><Quantity value={s.pending} unit={unit} /></td></tr>)}</tbody></table>}
  </section>
}

function Details({ order, line }: { order: Order; line: OrderLine }) {
  const read = useCallback((signal: AbortSignal) => itemContext(order.id, line.itemId, signal), [order.id, line.itemId])
  const { data, error, retry } = useServiceRead(read)
  const known = line.history.filter(m => m != null)
  const figures = [
    { label: 'Consumo em 3 meses', value: known.length ? known.reduce((sum, m) => sum + m.total, 0) : null, ready: true },
    { label: 'Estoque atual', value: data?.stock, ready: data != null }, { label: 'Pendente em SCs', value: data?.pending, ready: data != null },
  ]
  return <>
    <dl className="pid-figures" aria-busy={!data && !error}>{figures.map(f => <div key={f.label}><dt>{f.label}</dt>
      <dd>{f.ready || error ? <Quantity value={f.value} unit={line.unit} empty="—" /> : <Skeleton className="pid-sk-figure" />}</dd></div>)}</dl>
    {!data && !error && <span role="status" className="sr-only">Buscando estoque, entradas e SCs…</span>}
    <div className="pid-grid">
      <Consumption line={line} months={order.historyMonths} />
      {error ? <section className="pid-panel"><p role="alert">Estoque, entradas e SCs não carregaram. {error}</p><Button variant="outline" size="sm" onClick={retry}>Tentar de novo</Button></section>
        : <Stocks context={data} unit={line.unit} />}
    </div>
    {!error && <div className="pid-grid" data-row="second"><Entries context={data} /><OpenSolicitations context={data} unit={line.unit} /></div>}
  </>
}

// Dentro destes, a seta já tem outro uso: mover o cursor, trocar de aba ou de opção.
const ownArrows = 'input, textarea, select, [role=tab], [role=combobox], [role=listbox], [role=option], [contenteditable=true]'

/**
 * Detalhes do produto da sugestão. `ids` é a sequência da grade no momento em que o diálogo abriu: as setas, na tela ou no
 * teclado, passam por ela sem fechar. Cálculo e conferência ficam na segunda visão, que continua aberta ao trocar de produto.
 */
export function ItemDialog({ order, line, ids, quantity, error, drafted, run, move, close }: {
  order: Order; line: OrderLine; ids: number[]; quantity: number | null; error?: string; drafted: boolean; run: Run; move: (itemId: number) => void; close: () => void
}) {
  const [calculating, setCalculating] = useState(drafted)
  const { can } = useAccess()
  const productHref = useProductHref()
  const at = ids.indexOf(line.itemId)
  const go = (step: number) => { const next = ids[at + step]; if (next !== undefined) move(next) }
  function onKeyDown(event: KeyboardEvent) {
    const step = event.key === 'ArrowRight' ? 1 : event.key === 'ArrowLeft' ? -1 : 0
    const target = event.target as HTMLElement
    if (!step || event.defaultPrevented || event.altKey || event.ctrlKey || event.metaKey || event.shiftKey || target.closest(ownArrows)) return
    const scroller = target.closest('.stk-scroll, .pid-scroll')
    if (scroller && scroller.scrollWidth > scroller.clientWidth) return
    event.preventDefault()
    go(step)
  }
  const arrow = (step: 1 | -1) => <button type="button" className="pid-arrow" data-side={step < 0 ? 'previous' : 'next'} aria-label={step < 0 ? 'Produto anterior' : 'Próximo produto'}
    aria-disabled={ids[at + step] === undefined || undefined} onClick={() => go(step)}>{step < 0 ? <ChevronLeft size={26} aria-hidden="true" /> : <ChevronRight size={26} aria-hidden="true" />}</button>
  const position = `${count(at + 1)} de ${count(ids.length)}`
  return <Dialog open onOpenChange={next => { if (!next) close() }}>
    <DialogContent className="pid" onKeyDown={onKeyDown} onOpenAutoFocus={event => { event.preventDefault(); (event.currentTarget as HTMLElement).focus() }}
      onCloseAutoFocus={event => { event.preventDefault(); document.getElementById('po-item-' + line.itemId)?.focus() }}>
      <div className="pid-frame">
        <header className="pid-head">
          <p className="eyebrow">DETALHES DO PRODUTO</p>
          <DialogTitle>{line.name}</DialogTitle>
          <DialogDescription><span className="font-mono">{line.code}</span> · {order.description} · Quantidade no pedido: <Quantity value={quantity} unit={line.unit} empty="sem sugestão" /></DialogDescription>
          {line.confirmed && <SuggestionTag status="Aprovado" />}
        </header>
        <div className="pid-body" key={line.itemId + (calculating ? ':calculo' : '')}>
          {error && <p role="alert" className="po-notice" data-tone="error">{error}</p>}
          {calculating ? <div className="pid-calculation"><ItemCalculation order={order} line={line} run={run} /></div> : <Details order={order} line={line} />}
        </div>
        <footer className="pid-foot">
          <span className="pid-position">Produto {position}</span>
          <Button variant="ghost" onClick={() => setCalculating(c => !c)}>{calculating ? <><ArrowLeft aria-hidden="true" />Voltar aos detalhes</> : <><Calculator aria-hidden="true" />Cálculo e conferência</>}</Button>
          {can('StockView') && <Button asChild variant="ghost"><Link to={productHref(line.code)}><FileText aria-hidden="true" />Ficha do produto</Link></Button>}
          <Button variant="outline" onClick={close}>Fechar detalhes</Button>
        </footer>
      </div>
      <nav className="pid-nav" aria-label="Produtos da sugestão">{arrow(-1)}<span aria-hidden="true">{position}</span>{arrow(1)}</nav>
      <span className="sr-only" aria-live="polite">Produto {position}: {line.name}</span>
    </DialogContent>
  </Dialog>
}
