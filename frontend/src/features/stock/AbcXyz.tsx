import { useCallback, useMemo, useRef, useState, type FormEvent, type ReactNode } from 'react'
import { Search } from 'lucide-react'
import { abcXyz, criticalityHistory, patternLabel, setCriticality, type AbcClass, type AbcXyzItem, type Criticality, type Regularity } from '@/api/intelligence'
import { ApiError } from '@/api/client'
import { Button } from '@/components/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogTitle, DialogTrigger } from '@/components/ui/dialog'
import { Input } from '@/components/ui/input'
import { useServiceRead } from '@/lib/useServiceRead'
import { brl, ItemName, level as className, Metric, period, qty, Table } from './presentation'
import { StockLoading } from './StockLoading'
import { StockSelect } from './StockSelect'
import { percent as formatPercent } from '@/lib/format'

const pageSize = 25
const regularityNames: Record<Regularity, string> = { Regular: 'Regular', Variavel: 'Variável', Irregular: 'Irregular', Insuficiente: 'Dados insuficientes' }
const levels: { value: Criticality; title: string; detail: string }[] = [
  { value: 2, title: 'Z · Alta', detail: 'A falta compromete a assistência e não há substituto imediato.' },
  { value: 1, title: 'Y · Média', detail: 'A falta é contornável com substituto ou remanejamento.' },
  { value: 0, title: 'X · Baixa', detail: 'A falta não afeta a assistência.' },
  { value: null, title: 'Sem criticidade', detail: 'Retira a classificação atual.' },
]
const level = (value: Criticality) => value == null ? 'Sem criticidade' : className(value)
const percent = (n: number | null | undefined) => formatPercent(n)
const range = (from: string, to: string) => from === to ? period(from) : period(from) + ' a ' + period(to)

/** Uma consulta para as duas abas: o período e as decisões salvas valem para ambas. */
export function useAbcXyz(enabled: boolean) {
  const [selection, setSelection] = useState<{ from: string | null; to: string | null }>({ from: null, to: null })
  const read = useCallback((signal: AbortSignal) => abcXyz(selection.from, selection.to, signal), [selection])
  const result = useServiceRead(read, enabled)
  const [saved, setSaved] = useState<Record<number, { version: number; criticality: Criticality }>>({})
  const items = useMemo(() => (result.data?.items ?? []).map(item => {
    const decision = item.itemId == null ? undefined : saved[item.itemId]
    return decision && decision.version > item.criticalityVersion ? { ...item, criticality: decision.criticality, criticalityVersion: decision.version } : item
  }), [result.data, saved])
  return { ...result, items, setSelection, save: (itemId: number, decision: { version: number; criticality: Criticality }) => setSaved(s => ({ ...s, [itemId]: decision })) }
}
type Analysis = ReturnType<typeof useAbcXyz>

function usePage<T>(rows: T[], reset: unknown) {
  const [state, setState] = useState({ page: 1, reset })
  const page = state.reset === reset ? state.page : 1
  const pages = Math.max(1, Math.ceil(rows.length / pageSize))
  const current = Math.min(page, pages)
  return { rows: rows.slice((current - 1) * pageSize, current * pageSize), page: current, pages, go: (n: number) => setState({ page: n, reset }) }
}

function Pager({ count, noun, pager }: { count: number; noun: [string, string]; pager: ReturnType<typeof usePage> }) {
  if (count === 0) return <p role="status" className="stk-empty">Nenhum produto com esses filtros. Tenta tirar algum.</p>
  return <div className="stk-tools"><span>{qty(count)} {count === 1 ? noun[0] : noun[1]} · Página {pager.page} de {pager.pages}</span>
    <Button variant="outline" disabled={pager.page <= 1} onClick={() => pager.go(pager.page - 1)}>Anterior</Button>
    <Button variant="outline" disabled={pager.page >= pager.pages} onClick={() => pager.go(pager.page + 1)}>Próxima</Button>
  </div>
}

function Tools({ analysis, search, setSearch, children }: { analysis: Analysis; search: string; setSearch: (v: string) => void; children?: ReactNode }) {
  const data = analysis.data!
  const options = data.months.map(m => ({ value: m.month, label: period(m.month) + (m.complete ? '' : ' (parcial)') }))
  return <div className="stk-tools">
    <label className="stk-search"><Search size={16} aria-hidden="true" /><Input type="search" maxLength={255} value={search}
      aria-label="Nome ou código do produto" placeholder="Nome ou código do produto" onChange={e => setSearch(e.target.value)} /></label>
    <span className="stk-period"><span aria-hidden="true">De</span><StockSelect label="Competência inicial" value={data.from} onChange={from => analysis.setSelection({ from, to: data.to })} options={options} /></span>
    <span className="stk-period"><span aria-hidden="true">Até</span><StockSelect label="Competência final" value={data.to} onChange={to => analysis.setSelection({ from: data.from, to })} options={options} /></span>
    {children}
  </div>
}

function matches(item: AbcXyzItem, search: string) {
  const term = search.trim().toLocaleLowerCase('pt-BR')
  return !term || item.code.toLocaleLowerCase('pt-BR').includes(term) || item.name.toLocaleLowerCase('pt-BR').includes(term)
}

function State({ analysis, section, children }: { analysis: Analysis; section: 'abc' | 'xyz'; children: () => ReactNode }) {
  if (analysis.loading) return <StockLoading section={section} />
  if (analysis.error || !analysis.data) return <section className="stk-panel"><p role="alert">Falha ao consultar a curva ABC. {analysis.error}</p><Button onClick={analysis.retry}>Tentar novamente</Button></section>
  if (analysis.data.months.length === 0) return <section className="stk-panel"><h2>Sem consumo importado</h2>
    <p className="stk-caption">A curva ABC usa o consumo diário a partir de janeiro de 2026. Importe o consumo em Atualização de dados.</p></section>
  return <>{children()}</>
}

export function AbcPanel({ analysis }: { analysis: Analysis }) {
  const [search, setSearch] = useState('')
  const [filter, setFilter] = useState<AbcClass | 'none' | 'all'>('all')
  const rows = useMemo(() => analysis.items.filter(i => matches(i, search) && (filter === 'all' || (filter === 'none' ? i.class == null : i.class === filter))), [analysis.items, search, filter])
  const pager = usePage(rows, analysis.items.length + search + filter)
  return <State analysis={analysis} section="abc">{() => {
    const data = analysis.data!
    const unpriced = analysis.items.filter(i => i.monthsWithIssues > 0).length
    return <>
      <Tools analysis={analysis} search={search} setSearch={setSearch}>
        <StockSelect label="Filtrar por classe" value={filter} onChange={v => setFilter(v as typeof filter)} options={[
          { value: 'all', label: 'Todas as classes' }, { value: 'A', label: 'Classe A' }, { value: 'B', label: 'Classe B' },
          { value: 'C', label: 'Classe C' }, { value: 'none', label: 'Sem valor conhecido' }]} />
      </Tools>
      <div className="stk-metrics">{data.classes.map(c => <Metric key={c.class} label={'Classe ' + c.class}
        value={qty(c.count) + (c.count === 1 ? ' produto' : ' produtos')} detail={percent(c.share) + ' do valor · ' + brl(c.value)} />)}</div>
      <section className="stk-panel">
        <div className="stk-panel-title"><h2>Participação no valor consumido</h2><span>{range(data.from, data.to)}</span></div>
        {data.total > 0 && <div className="stk-stack" aria-hidden="true">{data.classes.filter(c => c.value > 0).map(c =>
          <span key={c.class} data-class={c.class} style={{ flexGrow: c.value }}>{c.class}</span>)}</div>}
        <p className="stk-caption">Valor conhecido de {brl(data.total)}. A classe A reúne os produtos que somam 80% do valor; a B, os 15% seguintes; a C, o restante.
          {unpriced > 0 && ` ${qty(unpriced)} ${unpriced === 1 ? 'produto tem' : 'produtos têm'} competências sem preço, que ficam fora do valor.`}
          {data.emptyMonths.length > 0 && ` Sem consumo importado em ${data.emptyMonths.map(period).join(', ')}.`}</p>
        <div className="stk-abc"><Table title="Produtos por valor consumido" columns={['#', 'Produto', 'Classe', 'Valor consumido', 'Participação', 'Regularidade e padrão', 'Criticidade']}>
          {pager.rows.map(item => <tr key={item.code}>
            <td data-label="Posição">{item.rank ?? '—'}</td>
            <th scope="row"><ItemName name={item.name} code={item.code} /></th>
            <td data-label="Classe"><span className="stk-tag" data-class={item.class ?? undefined}>{item.class ?? 'Sem valor'}</span></td>
            <td data-label="Valor consumido">{brl(item.value)}</td>
            <td data-label="Participação">{percent(item.share)}{item.cumulative != null && <small className="stk-code">Acumulado {percent(item.cumulative)}</small>}</td>
            <td data-label="Regularidade e padrão">{regularityNames[item.regularity]}<small className="stk-code">Padrão {patternLabel(item.pattern).toLocaleLowerCase('pt-BR')}</small></td>
            <td data-label="Criticidade">{level(item.criticality)}</td>
          </tr>)}
        </Table></div>
        <Pager count={rows.length} noun={['produto', 'produtos']} pager={pager} />
      </section>
    </>
  }}</State>
}

const criticalityFilters = [{ value: 'none', label: 'Sem criticidade' }, { value: '2', label: 'Criticidade Z' }, { value: '1', label: 'Criticidade Y' }, { value: '0', label: 'Criticidade X' }, { value: 'all', label: 'Todas as criticidades' }]
const rowClasses: (AbcClass | null)[] = ['A', 'B', 'C', null]

export function CriticalityPanel({ analysis }: { analysis: Analysis }) {
  const [search, setSearch] = useState('')
  const [filter, setFilter] = useState('none')
  const [abc, setAbc] = useState<string>('all')
  const rows = useMemo(() => analysis.items.filter(i => i.itemId != null && matches(i, search)
    && (filter === 'all' || (filter === 'none' ? i.criticality == null : i.criticality === Number(filter)))
    && (abc === 'all' || (abc === 'none' ? i.class == null : i.class === abc))), [analysis.items, search, filter, abc])
  const pager = usePage(rows, analysis.items.length + search + filter + abc)
  const queue = useRef<HTMLHeadingElement>(null)
  const [notice, setNotice] = useState('')
  function saved(item: AbcXyzItem, decision: { version: number; criticality: Criticality }) {
    analysis.save(item.itemId!, decision)
    setNotice(`${item.name}: ${level(decision.criticality).toLocaleLowerCase('pt-BR')} salva.`)
    // A linha pode sair da fila filtrada; o foco volta ao título da fila em vez de se perder.
    requestAnimationFrame(() => { if (document.activeElement === document.body) queue.current?.focus() })
  }
  return <State analysis={analysis} section="xyz">{() => {
    const data = analysis.data!
    const catalog = analysis.items.filter(i => i.itemId != null)
    const pending = catalog.filter(i => i.criticality == null).length
    const count = (c: AbcClass | null, x: Criticality | 'any') => catalog.filter(i => i.class === c && (x === 'any' || i.criticality === x)).length
    return <>
      <Tools analysis={analysis} search={search} setSearch={setSearch}>
        <StockSelect label="Filtrar por criticidade" value={filter} onChange={setFilter} options={criticalityFilters} />
        <StockSelect label="Filtrar por classe ABC" value={abc} onChange={setAbc} options={[{ value: 'all', label: 'Todas as classes' },
          { value: 'A', label: 'Classe A' }, { value: 'B', label: 'Classe B' }, { value: 'C', label: 'Classe C' }, { value: 'none', label: 'Sem valor conhecido' }]} />
      </Tools>
      <section className="stk-panel">
        <div className="stk-panel-title"><h2>Classe ABC e criticidade</h2><span>{qty(pending)} de {qty(catalog.length)} sem criticidade</span></div>
        <p className="stk-caption">Produtos com consumo em {range(data.from, data.to)}. Z indica alta criticidade. A classe é definida pela Farmácia; comece pelos itens A.</p>
        <Table title="Produtos por classe ABC e criticidade" columns={['Classe ABC', 'Z', 'Y', 'X', 'Sem criticidade', 'Total']}>
          {rowClasses.map(c => <tr key={c ?? 'none'}><th scope="row">{c ? 'Classe ' + c : 'Sem valor conhecido'}</th>
            {([2, 1, 0, null] as Criticality[]).map(x => <td key={String(x)} data-label={x == null ? 'Sem criticidade' : level(x)}>{qty(count(c, x))}</td>)}
            <td data-label="Total">{qty(count(c, 'any'))}</td></tr>)}
        </Table>
      </section>
      <section className="stk-panel">
        <div className="stk-panel-title"><h2 ref={queue} tabIndex={-1}>Fila de classificação</h2><span>Ordenada pela curva ABC</span></div>
        <p role="status" className="stk-caption">{notice}</p>
        {!data.canEditCriticality && <p className="stk-caption">A criticidade é definida pela Farmácia ou pela Administração. Seu perfil pode consultar o histórico.</p>}
        <Table title="Produtos para classificar" columns={['Produto', 'Classe ABC', 'Valor consumido', 'Regularidade e padrão', 'Criticidade', 'Ação']}>
          {pager.rows.map(item => <tr key={item.code}>
            <th scope="row"><ItemName name={item.name} code={item.code} /></th>
            <td data-label="Classe ABC"><span className="stk-tag" data-class={item.class ?? undefined}>{item.class ?? 'Sem valor'}</span></td>
            <td data-label="Valor consumido">{brl(item.value)}</td>
            <td data-label="Regularidade e padrão">{regularityNames[item.regularity]}<small className="stk-code">Padrão {patternLabel(item.pattern).toLocaleLowerCase('pt-BR')}</small></td>
            <td data-label="Criticidade">{level(item.criticality)}</td>
            <td data-label="Ação"><CriticalityDialog item={item} canEdit={data.canEditCriticality && item.active} onSaved={d => saved(item, d)} reload={analysis.retry} /></td>
          </tr>)}
        </Table>
        <Pager count={rows.length} noun={['produto', 'produtos']} pager={pager} />
      </section>
    </>
  }}</State>
}

function CriticalityDialog({ item, canEdit, onSaved, reload }: { item: AbcXyzItem; canEdit: boolean; onSaved: (d: { version: number; criticality: Criticality }) => void; reload: () => void }) {
  const [open, setOpen] = useState(false)
  const [choice, setChoice] = useState<Criticality>(item.criticality)
  const [reason, setReason] = useState('')
  const [state, setState] = useState<{ saving: boolean; error?: string; conflict?: boolean }>({ saving: false })
  const read = useCallback((signal: AbortSignal) => criticalityHistory(item.itemId!, signal), [item.itemId])
  const history = useServiceRead(read, open)
  const label = !canEdit ? 'Histórico' : item.criticality == null ? 'Definir' : 'Revisar'
  function change(next: boolean) {
    if (next) { setChoice(item.criticality); setReason(''); setState({ saving: false }) }
    setOpen(next)
  }
  async function submit(event: FormEvent) {
    event.preventDefault()
    setState({ saving: true })
    try {
      const saved = await setCriticality(item.itemId!, choice, item.criticalityVersion, reason.trim())
      onSaved({ version: saved.version, criticality: saved.criticality })
      setOpen(false)
    } catch (error) {
      setState({ saving: false, error: error instanceof Error ? error.message : 'A classificação não foi salva. Tenta de novo em alguns segundos.', conflict: error instanceof ApiError && error.status === 409 })
    }
  }
  return <Dialog open={open} onOpenChange={change}>
    <DialogTrigger asChild><Button size="sm" variant="outline" aria-label={label + ' criticidade de ' + item.name}>{label}</Button></DialogTrigger>
    <DialogContent>
      <DialogTitle>{item.name}</DialogTitle>
      <DialogDescription>{item.code} · {item.class ? 'Classe ' + item.class : 'Sem valor conhecido'} · Consumo {regularityNames[item.regularity].toLocaleLowerCase('pt-BR')}</DialogDescription>
      {canEdit && <form className="stk-criticality" onSubmit={submit}>
        <fieldset disabled={state.saving}><legend>Criticidade</legend>
          {levels.map(option => <label key={String(option.value)} className="stk-choice">
            <input type="radio" name="criticality" checked={choice === option.value} onChange={() => setChoice(option.value)} />
            <span><strong>{option.title}</strong><small>{option.detail}</small></span>
          </label>)}
        </fieldset>
        <label className="stk-reason">Justificativa (opcional)
          <textarea rows={3} maxLength={500} value={reason} disabled={state.saving} onChange={e => setReason(e.target.value)} /></label>
        {state.error && <p role="alert" className="stk-error">{state.error}</p>}
        <footer>{state.conflict && <Button type="button" variant="outline" onClick={() => { setOpen(false); reload() }}>Recarregar dados</Button>}<Button type="submit" disabled={state.saving || choice === item.criticality}>{state.saving ? 'Salvando…' : 'Salvar criticidade'}</Button></footer>
      </form>}
      <h3 className="stk-subtitle">Histórico</h3>
      {history.loading ? <p role="status" className="stk-caption">Puxando o histórico…</p>
        : history.error ? <p role="alert">{history.error}</p>
        : history.data!.length === 0 ? <p className="stk-caption">Sem novidade: ninguém mexeu nessa classificação.</p>
        : <ol className="stk-changes">{history.data!.map(h => <li key={h.version}>
          <strong>{level(h.previous)} → {level(h.current)}</strong>
          <small>{new Date(h.changedAt).toLocaleString('pt-BR', { dateStyle: 'short', timeStyle: 'short' })} · {h.changedBy}</small>
          {h.reason && <p>{h.reason}</p>}
        </li>)}</ol>}
    </DialogContent>
  </Dialog>
}
