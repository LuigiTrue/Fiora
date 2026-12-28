import { useCallback, useState, type FormEvent } from 'react'
import { Tabs } from 'radix-ui'
import { Plus, Trash2 } from 'lucide-react'
import { Link, useLocation } from 'react-router-dom'
import { Quantity } from '@/components/shared/Quantity'
import { patternLabel } from '@/api/intelligence'
import { adjust, classify, orderItem, verify, type Calculation, type Order, type OrderLine, type Receipt } from '@/api/purchasing'
import { Button } from '@/components/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogTitle, DialogTrigger } from '@/components/ui/dialog'
import { Input } from '@/components/ui/input'
import { PageTabList } from '@/components/ui/PageTabList'
import { StockSelect } from '@/features/stock/StockSelect'
import { date, expiry, period, qty, StockName, Table } from '@/features/stock/presentation'
import { useServiceRead } from '@/lib/useServiceRead'
import { useAccess, useSession } from '@/auth/SessionProvider'
import { readDraft, useDraft } from '@/lib/drafts'
import { DraftNote } from './DraftNote'
import type { Run } from './OrderReview'
import { withReturn } from '@/modules'
import { unitPrice, stamp } from '@/lib/format'
import { unitLabel } from '@/lib/units'



function Facts({ calc, unit }: { calc: Calculation; unit: string }) {
  const u = (n: number | null | undefined) => qty(n, unit)
  const facts: [string, string, string?][] = [
    ['Consumo diário estimado', calc.forecast.rate == null ? 'Sem base' : u(calc.forecast.rate) + ' por dia',
      (calc.forecast.window ? `Janela de ${calc.forecast.window} dias. ` : '') + calc.forecast.reason],
    [`Necessidade em ${calc.policy.horizon} dias`, u(calc.demand)],
    ['Reserva de segurança', u(calc.reserve), [calc.policy.serviceLevel && calc.protection?.reserve != null ? 'Pelo nível de serviço.' : 'Segurança manual do tipo.',
      calc.evidence.minimum > 0 ? 'Mínimo operacional de ' + u(calc.evidence.minimum) + '.' : ''].join(' ').trim()],
    ...(calc.protection ? [
      ['Padrão de demanda', patternLabel(calc.protection.pattern), calc.protection.pattern.kind
        ? `${calc.protection.pattern.weeksWithDemand} de ${calc.protection.pattern.weeks} semanas com saída` + (calc.protection.pattern.adi != null ? ` · ADI ${qty(calc.protection.pattern.adi)} · CV² ${qty(calc.protection.pattern.cv2)}` : '')
        : `${calc.protection.pattern.weeks} semanas completas no histórico`],
      ['Proteção pelo nível de serviço', calc.protection.reserve == null ? 'Sem base' : u(calc.protection.reserve),
        `${qty(calc.protection.level * 100)}% · ${calc.protection.method}. ${calc.protection.reason}`]] as [string, string, string][] : []),
    ['Saldo utilizável', calc.stock == null ? 'Sem espelho' : u(calc.stock), calc.evidence.stockChecked ? 'Saldo conferido' : 'Saldo do espelho, sem conferência'],
    ['Em trânsito', calc.incoming == null ? 'SCs não conferidas' : u(calc.incoming)],
    ...(calc.position?.family ? [['Espécie no Soul MV', calc.position.family.species.replace(/^\d+ /, ''),
      `${calc.position.family.class.replace(/^\d+ /, '')} · ${calc.position.family.subclass.replace(/^\d+ /, '')}. Posição de ${date(calc.position.family.positionDate)}.`]] as [string, string, string][] : []),
    ...(calc.position?.reference ? [['Mínimo e máximo do CAF', `${u(calc.position.reference.minimum)} a ${u(calc.position.reference.maximum)}`,
      `Ponto de pedido ${u(calc.position.reference.reorderPoint)}. Cadastro do Soul MV no estoque 999, só como referência: não entra no cálculo.`]] as [string, string, string][] : []),
    ...(calc.kits ? [['Carrinhos, maletas e kits', `Troca de ${u(calc.kits.exchange)} · recomposição de ${u(calc.kits.recomposition)}`,
      'A troca dos lotes que vencem nesses estoques soma à necessidade. A recomposição' + (calc.kits.types.length ? ` (${calc.kits.types.join(', ')})` : '') +
      ' é o mínimo do estoque central.'] as [string, string, string]] : []),
    ['Perda por validade no horizonte', u(calc.expired), (calc.expired ?? 0) > 0 ? 'Saldo que vence antes do uso. Somada à necessidade líquida.' : undefined],
    ['Necessidade líquida', u(calc.net)],
    ['Embalagem', calc.evidence.pack ? `${qty(calc.packs)} de ${u(calc.evidence.pack)}` : 'Sem fator de embalagem'],
    ['Quantidade sugerida', calc.suggested == null ? 'Sem sugestão' : u(calc.suggested)],
    ['Preço unitário', unitPrice(calc.price), calc.priceMonth ? 'Competência ' + period(calc.priceMonth) : undefined],
    ['Curva ABC', calc.abc ? 'Classe ' + calc.abc : 'Sem classe', calc.abcAnalysis ?? undefined],
    ['Criticidade', calc.xyz ?? 'Sem criticidade'],
    ['Ruptura prevista', calc.shortage ? date(calc.shortage) : 'Sem ruptura no horizonte'],
  ]
  return <>
    <dl className="stk-facts po-facts">{facts.map(([label, value, note]) => <div key={label}><dt>{label}</dt><dd>{value}{note && <small>{note}</small>}</dd></div>)}</dl>
    {calc.alerts.length > 0 && <><h3 className="stk-subtitle">Pontos de atenção</h3><ul className="po-alerts">{calc.alerts.map(a => <li key={a}>{a}</li>)}</ul></>}
  </>
}

function Projection({ calc }: { calc: Calculation }) {
  if (calc.projection.length === 0) return <p className="stk-caption">Sem projeção: falta consumo ou saldo para calcular.</p>
  const simulated = calc.projection.some(p => p.simulated != null)
  return <Table title="Projeção diária do saldo" columns={['Data', 'Entrada', 'Perda', 'Saldo', 'Falta', ...(simulated ? ['Com o pedido'] : [])]}>
    {calc.projection.map(p => <tr key={p.date} data-unmet={p.unmet > 0 || undefined}><th scope="row">{date(p.date)}</th>
      <td data-label="Entrada">{qty(p.incoming)}</td><td data-label="Perda">{qty(p.loss)}</td><td data-label="Saldo">{qty(p.balance)}</td>
      <td data-label="Falta">{qty(p.unmet)}</td>{simulated && <td data-label="Com o pedido">{qty(p.simulated)}</td>}</tr>)}
  </Table>
}

// Por que cada lote entra ou não no saldo utilizável do pedido.
const lotUse = (l: Calculation['lots'][number], calc: Calculation) =>
  calc.kits?.lots.some(k => k.location === l.location && k.batch === l.batch) ? 'Fora do saldo: troca no carrinho ou maleta' :
  !l.eligible ? 'Fora do pedido: estoque não considerado' : l.expiry.slice(0, 10) < calc.reference.slice(0, 10) ? 'Fora do saldo: vencido' : 'No saldo'

function Lots({ calc }: { calc: Calculation }) {
  if (calc.lots.length === 0) return <p className="stk-caption">Nenhum lote no último espelho.</p>
  const outside = calc.lots.filter(l => lotUse(l, calc) !== 'No saldo')
  return <>
    <p className="stk-caption">Contam no saldo só os lotes válidos nos estoques que contam no pedido.
      {outside.length > 0 && ` ${outside.length} ${outside.length === 1 ? 'lote ficou' : 'lotes ficaram'} fora (${qty(outside.reduce((s, l) => s + l.quantity, 0))}).`}
      {(calc.expired ?? 0) > 0 && ` Dos lotes no saldo, ${qty(calc.expired)} vencem antes do uso e entram de novo na necessidade.`}</p>
    <Table title="Lotes no último espelho" columns={['Estoque', 'Lote', 'Validade', 'Quantidade', 'Uso no pedido']}>
      {calc.lots.map(l => <tr key={l.location + l.batch}><th scope="row"><StockName code={l.location} name={calc.stockNames?.[l.location]} /></th><td data-label="Lote">{l.batch}</td>
        <td data-label="Validade">{expiry(l.expiry)}</td><td data-label="Quantidade">{qty(l.quantity)}</td>
        <td data-label="Uso no pedido">{lotUse(l, calc)}</td></tr>)}
    </Table>
  </>
}

const draftName = (order: Order, line: OrderLine, form: 'conferencia' | 'decisao') => `pedido:${order.id}:item:${line.itemId}:${form}`

function Check({ calc, order, line, run }: { calc: Calculation; order: Order; line: OrderLine; run: Run }) {
  const e = calc.evidence
  const start = { form: { pack: e.pack?.toString() ?? '', minimum: String(e.minimum), ordersChecked: e.ordersChecked, stockChecked: e.stockChecked }, receipts: e.receipts }
  // Conferência digitada e ainda não salva fica em rascunho: dá para sair da tela atrás de uma SC e voltar.
  const { value, set, restored, clear } = useDraft(draftName(order, line, 'conferencia'), start)
  const { form, receipts } = value
  const setForm = (next: typeof form) => set(v => ({ ...v, form: next }))
  const setReceipts = (change: (rs: Receipt[]) => Receipt[]) => set(v => ({ ...v, receipts: change(v.receipts) }))
  const edit = (i: number, patch: Partial<Receipt>) => setReceipts(rs => rs.map((r, j) => j === i ? { ...r, ...patch } : r))
  function submit(event: FormEvent) {
    event.preventDefault()
    void run(version => verify(order.id, line.itemId, { version, pack: form.pack === '' ? null : Number(form.pack),
      minimum: Number(form.minimum), ordersChecked: form.ordersChecked, stockChecked: form.stockChecked, receipts })).then(ok => { if (ok) clear(start) })
  }
  return <form className="po-check" onSubmit={submit}>
    {restored && <DraftNote discard={() => clear(start)} />}
    {e.by && <p className="stk-caption">Última conferência por {e.by}{e.at && ' em ' + stamp(e.at)}.</p>}
    <div className="po-param-grid">
      <label className="cfg-field">Fator de embalagem ({unitLabel(line.unit)} por embalagem)<Input type="number" min={0} step="any" value={form.pack}
        placeholder="Sem fator" onChange={ev => setForm({ ...form, pack: ev.target.value })} /></label>
      <label className="cfg-field">Mínimo operacional ({unitLabel(line.unit)})<Input type="number" min={0} step="any" required value={form.minimum}
        onChange={ev => setForm({ ...form, minimum: ev.target.value })} /></label>
    </div>
    <fieldset className="po-receipts"><legend>SCs em trânsito</legend>
      {receipts.length === 0 && <p className="stk-caption">Nenhuma SC em trânsito.</p>}
      {receipts.map((r, i) => <div className="po-receipt" key={i}>
        <label className="cfg-field">Número da SC<Input required value={r.number} maxLength={50} onChange={ev => edit(i, { number: ev.target.value })} /></label>
        <label className="cfg-field">Pedida<Input type="number" min={0} step="any" required value={r.ordered} onChange={ev => edit(i, { ordered: Number(ev.target.value) })} /></label>
        <label className="cfg-field">Recebida<Input type="number" min={0} step="any" required value={r.received} onChange={ev => edit(i, { received: Number(ev.target.value) })} /></label>
        <label className="cfg-field">Previsão<Input type="date" value={r.due ?? ''} onChange={ev => edit(i, { due: ev.target.value || null })} /></label>
        <Button type="button" variant="ghost" size="icon-sm" aria-label={'Remover SC ' + (r.number || i + 1)} onClick={() => setReceipts(rs => rs.filter((_, j) => j !== i))}><Trash2 /></Button>
      </div>)}
      <Button type="button" variant="outline" size="sm" onClick={() => setReceipts(rs => [...rs, { number: '', ordered: 0, received: 0, due: null }])}><Plus />Adicionar SC</Button>
    </fieldset>
    <label className="po-checkbox"><input type="checkbox" checked={form.ordersChecked} onChange={ev => setForm({ ...form, ordersChecked: ev.target.checked })} />
      SCs conferidas: a lista acima contém todas as SCs pendentes deste produto</label>
    <label className="po-checkbox"><input type="checkbox" checked={form.stockChecked} onChange={ev => setForm({ ...form, stockChecked: ev.target.checked })} />
      Saldo conferido: o saldo do espelho está disponível para uso</label>
    <footer className="po-confirm"><Button type="submit">Salvar conferência e recalcular</Button></footer>
  </form>
}

function Decision({ order, line, run }: { order: Order; line: OrderLine; run: Run }) {
  const start = { approved: line.approved?.toString() ?? '', reason: '' }
  const { value: { approved, reason }, set, restored, clear } = useDraft(draftName(order, line, 'decisao'), start)
  function submit(event: FormEvent) {
    event.preventDefault()
    void run(version => adjust(order.id, line.itemId, version, Number(approved), reason.trim())).then(ok => { if (ok) clear(start) })
  }
  return <form className="po-check" onSubmit={submit}>
    {restored && <DraftNote discard={() => clear(start)} />}
    {line.reason && <p className="stk-caption">Decisão atual: <Quantity value={line.approved} unit={line.unit} /> (sugestão anterior <Quantity value={line.beforeAdjustment} unit={line.unit} />). {line.reason}</p>}
    {line.recheck && <p className="po-notice">A sugestão mudou depois do ajuste. Confirme a quantidade ou registre uma nova decisão.</p>}
    <label className="cfg-field">Quantidade aprovada ({unitLabel(line.unit)})<Input type="number" min={0} step="any" required value={approved}
      onChange={e => set(v => ({ ...v, approved: e.target.value }))} /></label>
    <small className="stk-caption">Zero tira o produto da compra.</small>
    <label className="stk-reason">Justificativa<textarea rows={3} required maxLength={500} value={reason} onChange={e => set(v => ({ ...v, reason: e.target.value }))} /></label>
    <footer className="po-confirm"><Button type="submit">Registrar decisão</Button></footer>
  </form>
}

function Move({ order, line, run }: { order: Order; line: OrderLine; run: Run }) {
  const [type, setType] = useState('')
  const from = useLocation()
  const { opens } = useAccess()
  function submit(event: FormEvent) {
    event.preventDefault()
    if (type) void run(version => classify(order.id, line.itemId, version, Number(type)))
  }
  return <form className="po-check" onSubmit={submit}>
    <p className="stk-caption">O tipo fica gravado no cadastro do produto e vale para o sistema inteiro. O cálculo deste produto é refeito.</p>
    <StockSelect label="Novo tipo" value={type} onChange={setType}
      options={[{ value: '', label: 'Escolher tipo' }, ...order.types.filter(t => t.active && t.id !== line.section).map(t => ({ value: String(t.id), label: t.name }))]} />
    <footer className="po-confirm"><Button type="submit" disabled={!type}>Mudar tipo</Button></footer>
    <p className="stk-caption">Algum setor faz o pedido deste produto? Marque <strong>Pedido pelo setor</strong> no estoque dele e aplique a mudança neste pedido.{' '}
      {opens('/Configuracoes?aba=stores') && <Link to={withReturn('/Configuracoes?aba=stores', from.pathname + from.search)}>Abrir Configurações → Estoques</Link>}</p>
  </form>
}

export function ItemReview({ order, line, run }: { order: Order; line: OrderLine; run: Run }) {
  const username = useSession().user?.username ?? ''
  const [open, setOpen] = useState(false)
  const [tab, setTab] = useState('calc')
  const read = useCallback((signal: AbortSignal) => orderItem(order.id, line.itemId, order.version, signal), [order.id, order.version, line.itemId])
  const detail = useServiceRead(read, open)
  // Quando o pedido muda de versão com o diálogo aberto (quantidades salvas sozinhas), a memória anterior fica na tela
  // até a nova chegar: os formulários não desmontam e o que está sendo digitado continua.
  const [shown, setShown] = useState<Calculation>()
  if (open && detail.data && detail.data !== shown) setShown(detail.data)
  const calc = detail.data ?? shown
  const edit = order.canEdit
  // O tipo fica no cadastro do produto: mudar daqui exige também a permissão de cadastro.
  const movable = edit && order.canClassify && order.types.some(t => t.active && t.id !== line.section)
  const tabs = [{ id: 'calc', label: 'Cálculo' }, { id: 'projection', label: 'Projeção' }, { id: 'lots', label: 'Lotes' },
    ...(edit ? [{ id: 'check', label: 'Conferência' }, ...((line.suggested ?? 0) > 0 || line.reason ? [{ id: 'decision', label: 'Decisão' }] : []),
      ...(movable ? [{ id: 'move', label: 'Tipo' }] : [])] : [])]
  const done: Run = async action => { const ok = await run(action); if (ok) setOpen(false); return ok }
  // Abre direto no formulário que ficou em rascunho.
  const drafted = () => !edit || !username ? 'calc' : readDraft(username, draftName(order, line, 'conferencia')) ? 'check'
    : tabs.some(t => t.id === 'decision') && readDraft(username, draftName(order, line, 'decisao')) ? 'decision' : 'calc'
  return <Dialog open={open} onOpenChange={next => { setOpen(next); if (next) setTab(drafted()); else setShown(undefined) }}>
    <DialogTrigger asChild><Button size="sm" variant="outline" aria-label={'Conferir ' + line.name}>Conferir</Button></DialogTrigger>
    <DialogContent className="po-item-dialog">
      <DialogTitle>{line.name}</DialogTitle>
      <DialogDescription>{line.code} · {unitLabel(line.unit)} · {order.stages.find(s => s.section === line.section)?.name ?? 'Sem tipo'} · {line.status}</DialogDescription>
      {!calc ? detail.error ? <p role="alert">{detail.error}</p> : <p role="status" className="stk-caption">Fazendo a conta que antes era na calculadora…</p>
        : <Tabs.Root value={tab} onValueChange={setTab}>
          <PageTabList label="Detalhes do produto" tabs={tabs} />
          <Tabs.Content value="calc"><Facts calc={calc} unit={line.unit} /></Tabs.Content>
          <Tabs.Content value="projection"><Projection calc={calc} /></Tabs.Content>
          <Tabs.Content value="lots"><Lots calc={calc} /></Tabs.Content>
          {edit && <Tabs.Content value="check"><Check calc={calc} order={order} line={line} run={done} /></Tabs.Content>}
          {edit && <Tabs.Content value="decision"><Decision order={order} line={line} run={done} /></Tabs.Content>}
          {movable && <Tabs.Content value="move"><Move order={order} line={line} run={done} /></Tabs.Content>}
        </Tabs.Root>}
    </DialogContent>
  </Dialog>
}
