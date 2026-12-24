import { useEffect, useRef, useState, type ReactNode } from 'react'
import { Link } from 'react-router-dom'
import { Copy, Printer } from 'lucide-react'
import { useAccess } from '@/auth/SessionProvider'
import { Quantity } from '@/components/shared/Quantity'
import { doneLabel, siteLabel, sourceOrder, type DailyProduct, type ReplenishmentLine } from '@/api/replenishmentPlan'
import type { ProductKind } from '@/api/productTypes'
import { useNotifications } from '@/components/layout/Notifications'
import { Button } from '@/components/ui/button'
import { Card } from '@/components/ui/card'
import { exact, quantity } from '@/lib/format'
import { untypedHref } from '@/modules'
import { date, ItemName, noExpiry } from '@/features/stock/presentation'
import { unitLabel } from '@/lib/units'
import { useProductScope } from '@/lib/useProductScope'
import { kindOrder, kindTitle, lineKey, Lots, pickedText, plural, shortfallText } from './parts'
import type { Mark, MarkAll, Undo } from './usePlan'

type Row = { product: DailyProduct; line: ReplenishmentLine }
type Group = { id: string; source: string | null; kind: ProductKind | null; rows: Row[] }

/** Uma solicitação por origem e tipo, como se pede no Soul MV: 1059, CAF e Almoxarifado; medicamentos, soros e materiais. */
function groupsOf(products: DailyProduct[]): Group[] {
  const rows = products.flatMap(product => product.lines.map(line => ({ product, line })))
  return sourceOrder.flatMap(source => kindOrder.map(kind => ({
    id: `${source || 'tipo'}-${kind ?? 'sem'}`, source: source || null, kind,
    rows: rows.filter(r => (r.line.source ?? '') === source && r.product.kind === kind),
  }))).filter(g => g.rows.length > 0)
}

/** Texto para colar numa planilha ou mensagem: uma linha por lote, números no formato brasileiro. */
function tsv(rows: Row[]) {
  const header = ['Código', 'Produto', 'Quantidade', 'Unidade', 'Lote', 'Validade']
  const lines = rows.flatMap(({ product, line }) => (line.lots.length ? line.lots : [{ batch: '', expiry: null, quantity: line.quantity }])
    .map(lot => [product.code, product.name, exact(lot.quantity), unitLabel(product.unit), lot.batch,
      lot.expiry == null ? '' : noExpiry(lot.expiry) ? 'Sem validade' : date(lot.expiry)]))
  return [header, ...lines].map(cells => cells.map(c => c.replace(/[\t\r\n]+/g, ' ')).join('\t')).join('\n')
}

/** Imprime só o bloco pedido (ou todos): o resto da página some no papel. */
function print(target: HTMLElement | null) {
  if (!target) return
  const root = document.documentElement
  const clear = () => { root.classList.remove('rp-printing'); target.classList.remove('rp-print-target') }
  root.classList.add('rp-printing')
  target.classList.add('rp-print-target')
  window.addEventListener('afterprint', clear, { once: true })
  window.print()
  // Alguns navegadores voltam do print() antes do afterprint; o atraso cobre os dois casos.
  setTimeout(clear, 1000)
}

function RequestLine({ product, line, site, own, editable, me, working, action, mark, undo, detail }: {
  product: DailyProduct; line: ReplenishmentLine; site: string; own: boolean; editable: boolean; me: string; working: boolean; action: string
  mark: Mark; undo: Undo; detail?: (product: DailyProduct) => string | null
}) {
  const cell = useRef<HTMLTableCellElement>(null)
  // Marcar troca o botão pelo "Desfazer" (e vice-versa): o foco passa para o botão novo da mesma linha.
  const refocus = useRef(false)
  useEffect(() => {
    if (!refocus.current || working) return
    refocus.current = false
    cell.current?.querySelector<HTMLElement>('button')?.focus()
  }, [line.pick, working])
  const others = product.lines.filter(l => l !== line && l.source)
  const extra = detail?.(product)
  return <tr data-done={line.pick ? true : undefined}>
    <th scope="row"><ItemName name={product.name} code={product.code} unit={product.unit} />
      {extra && <small className="stk-code">{extra}</small>}
      {others.length > 0 && <small className="stk-code">Também: {others.map(l => `${quantity(l.quantity, product.unit)} ${l.source === '999' ? 'da' : 'do'} ${siteLabel(l.source!)}`).join(' + ')}</small>}
      {product.shortfall > 0 && <small className="rp-critical">{shortfallText(product, site)}</small>}</th>
    <td data-label="Quantidade" className="numeric rp-qty"><Quantity value={line.quantity} unit={product.unit} /></td>
    <td data-label="Lotes" className="rp-cell-lots">{line.lots.length ? <Lots lots={line.lots} unit={product.unit} className="rp-lots-compact" />
      : <span className="stk-code">{line.source && !own ? 'Saldo da origem fora do seu acesso' : 'Lotes depois de classificar'}</span>}</td>
    <td data-label="Situação" className="rp-no-print rp-cell-state" ref={cell}>{line.pick
      ? <span className="rp-done">{pickedText(line, line.pick, me)}
          {editable && <button type="button" className="rp-text-button" disabled={working}
            onClick={() => { refocus.current = true; void undo(product, line) }}>{working ? 'Desfazendo…' : 'Desfazer'}</button>}</span>
      : line.source && editable
        ? <Button size="sm" variant="outline" disabled={working} onClick={() => { refocus.current = true; void mark(product, line) }}
            aria-label={`Marcar ${product.name} como ${action.toLocaleLowerCase('pt-BR')}`}>{working ? 'Marcando…' : action}</Button>
        : <span className="stk-code">{line.source ? `A ${action === 'Separado' ? 'separar' : 'solicitar'}` : 'Aguarda o tipo'}</span>}</td>
    <td className="rp-print-only" aria-hidden="true"><span className="rp-checkbox" /></td>
  </tr>
}

function RequestGroup({ group, index, site, editable, me, busy, mark, undo, markAll, detail }: {
  group: Group; index: number; site: string; editable: boolean; me: string; busy: ReadonlySet<string>
  mark: Mark; undo: Undo; markAll: MarkAll; detail?: (product: DailyProduct) => string | null
}) {
  const { notify } = useNotifications()
  const { can, stock } = useAccess()
  const [confirming, setConfirming] = useState(false)
  const [element, setElement] = useState<HTMLElement | null>(null)
  const heading = useRef<HTMLHeadingElement>(null)
  // Confirmar ou cancelar a marcação em lote troca os botões: o foco segue para o botão que aparece.
  const toggled = useRef(false)
  const head = useRef<HTMLElement>(null)
  useEffect(() => {
    if (!toggled.current) return
    toggled.current = false
    head.current?.querySelector<HTMLElement>(confirming ? '[data-confirm]' : '[data-bulk]')?.focus()
  }, [confirming])
  // Origem fora do acesso: dá para saber a quem pedir, não para registrar a retirada.
  const own = !group.source || stock(group.source)
  const pending = group.rows.filter(r => !r.line.pick && r.line.source)
  const title = group.source ? `${siteLabel(group.source)} · ${kindTitle(group.kind)}` : 'Sem tipo: classifique para pedir'
  const action = doneLabel(group.source)
  const id = `rp-group-${site}-${group.id}`
  async function copy() {
    try {
      await navigator.clipboard.writeText(tsv(group.rows))
      notify('Lista copiada. É só colar.')
    } catch {
      notify('Não deu pra copiar daqui. Selecione a tabela e use Ctrl+C.', 'error')
    }
  }
  return <Card className="rp-group" ref={setElement} role="region" aria-labelledby={id}>
    <header className="rp-group-head" ref={head}>
      <span className="rp-group-index" aria-hidden="true">{String(index + 1).padStart(2, '0')}</span>
      <div className="min-w-0">
        <p className="eyebrow">{group.source ? `SOLICITAR NO SOUL MV · PARA O ${site}` : 'ANTES DE PEDIR'}</p>
        <h3 id={id} ref={heading} tabIndex={-1}>{title}</h3>
      </div>
      <p className="rp-group-meta"><strong>{group.rows.length}</strong> {group.rows.length === 1 ? 'produto' : 'produtos'}</p>
      <div className="rp-group-actions rp-no-print">
        {group.source && <Button size="sm" variant="outline" onClick={() => void copy()}><Copy aria-hidden="true" />Copiar lista</Button>}
        {group.source && <Button size="sm" variant="outline" onClick={() => print(element)}><Printer aria-hidden="true" />Imprimir</Button>}
        {!group.source && can('CatalogEdit') && <Button size="sm" variant="outline" asChild><Link to={untypedHref}>Classificar em Configurações</Link></Button>}
        {editable && own && group.source && pending.length > 1 && (confirming
          ? <span className="rp-confirm" role="group" aria-label="Confirmar marcação em lote">
              <Button size="sm" variant="secondary" data-confirm
                onClick={() => { setConfirming(false); void markAll(pending).then(() => heading.current?.focus()) }}>Marcar {pending.length}</Button>
              <Button size="sm" variant="outline" onClick={() => { toggled.current = true; setConfirming(false) }}>Cancelar</Button>
            </span>
          : <Button size="sm" variant="outline" data-bulk onClick={() => { toggled.current = true; setConfirming(true) }}>
              Marcar todos como {action.toLocaleLowerCase('pt-BR')}s</Button>)}
      </div>
    </header>
    <table className="stk-table data-table rp-table">
      <caption className="sr-only">{title}, para o {siteLabel(site)}</caption>
      <thead><tr>
        <th scope="col">Produto</th><th scope="col" className="numeric rp-col-qty">Quantidade</th><th scope="col" className="rp-col-lots">Lotes</th>
        <th scope="col" className="rp-no-print rp-col-state">Situação</th><th scope="col" className="rp-print-only rp-col-check">Conferido</th>
      </tr></thead>
      <tbody>{group.rows.map(({ product, line }) => {
        const key = lineKey(site, product.itemId, line.source)
        return <RequestLine key={key} product={product} line={line} site={site} own={own} editable={editable && own} me={me} working={busy.has(key)}
          action={action} mark={mark} undo={undo} detail={detail} />
      })}</tbody>
    </table>
  </Card>
}

function Shortage({ products, site }: { products: DailyProduct[]; site: string }) {
  return <Card className="rp-group" data-tone="critical" role="region" aria-labelledby={`rp-group-shortage-${site}`}>
    <header className="rp-group-head">
      <span className="rp-group-index" aria-hidden="true">!</span>
      <div className="min-w-0"><p className="eyebrow">SEM SALDO NAS ORIGENS</p><h3 id={`rp-group-shortage-${site}`}>Produtos que faltam para o {site}</h3></div>
      <p className="rp-group-meta"><strong>{products.length}</strong> {products.length === 1 ? 'produto' : 'produtos'}</p>
    </header>
    <table className="stk-table data-table rp-table">
      <caption className="sr-only">Produtos sem saldo nas origens para o {siteLabel(site)}</caption>
      <thead><tr><th scope="col">Produto</th><th scope="col" className="numeric rp-col-qty">Precisa</th><th scope="col" className="numeric rp-col-qty">Falta</th>
        <th scope="col" className="rp-col-note">Situação</th></tr></thead>
      <tbody>{products.map(p => <tr key={p.itemId}>
        <th scope="row"><ItemName name={p.name} code={p.code} unit={p.unit} /></th>
        <td data-label="Precisa" className="numeric"><Quantity value={p.need} unit={p.unit} /></td>
        <td data-label="Falta" className="numeric rp-qty"><Quantity value={p.shortfall} unit={p.unit} /></td>
        <td data-label="Situação" className="rp-cell-note">{shortfallText(p, site)} Avise quem compra.</td>
      </tr>)}</tbody>
    </table>
  </Card>
}

/**
 * Lista para pedir no Soul MV, pensada para o computador: código, quantidade e lotes por solicitação, com cópia e impressão.
 * `detail` acrescenta uma linha sob o nome do produto (o saldo do 1059, no pedido semanal).
 */
export function RequestList({ site, products, editable, me, busy, mark, undo, markAll, today, titleId = 'rp-request-title',
  title = 'Solicitar no Soul MV', intro, detail, empty }: {
  site: string; products: DailyProduct[]; editable: boolean; me: string; busy: ReadonlySet<string>
  mark: Mark; undo: Undo; markAll: MarkAll; today: string; titleId?: string; title?: string; intro?: ReactNode
  detail?: (product: DailyProduct) => string | null; empty?: string
}) {
  const [element, setElement] = useState<HTMLElement | null>(null)
  const scope = useProductScope()
  const groups = groupsOf(products)
  const short = products.filter(p => p.shortfall > 0)
  const lines = groups.reduce((sum, g) => sum + g.rows.length, 0)
  return <section className="rp-panel rp-requests" ref={setElement} aria-labelledby={titleId}>
    <div className="rp-panel-head">
      <div>
        <h2 id={titleId} tabIndex={-1}>{title}</h2>
        <p>{intro ?? <>Para o {siteLabel(site)}: uma solicitação por origem e tipo.</>}</p>
      </div>
      {lines > 0 && <Button size="sm" variant="outline" className="rp-no-print" onClick={() => print(element)}><Printer aria-hidden="true" />Imprimir tudo</Button>}
    </div>
    <p className="rp-print-only rp-print-title">Reposição de {date(today)} para o {siteLabel(site)} · {plural(lines, 'linha', 'linhas')}{scope.label && ` · ${scope.label}`}</p>
    {groups.length === 0 && short.length === 0 && <p className="rp-empty">{scope.active ? `Nada desse tipo e espécie a pedir para o ${site}.` : empty ?? `Sem novidade: nada a pedir para o ${site} hoje.`}</p>}
    {groups.map((group, index) => <RequestGroup key={group.id} group={group} index={index} site={site} editable={editable} me={me}
      busy={busy} mark={mark} undo={undo} markAll={markAll} detail={detail} />)}
    {short.length > 0 && <Shortage products={short} site={site} />}
    <p className="rp-print-only rp-print-foot">Confira lote e validade na separação.</p>
  </section>
}

export type { Row as RequestRow }
