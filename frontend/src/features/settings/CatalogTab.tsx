import { useCallback, useMemo, useRef, useState } from 'react'
import { DropdownMenu } from 'radix-ui'
import { Link, useSearchParams } from 'react-router-dom'
import { Boxes, Check, CheckCheck, ChevronDown, ChevronRight, CircleHelp, Lightbulb, Package, Tags, Undo2, X } from 'lucide-react'
import { criticalityLabel } from '@/api/intelligence'
import { applyBulk, loadCatalog, loadTerms, restockLabel, undoBulk, type BulkAction, type BulkResult, type BulkUndo, type CatalogPage, type CatalogProduct, type CatalogTerms } from '@/api/productCatalog'
import { loadSites, step } from '@/api/productSettings'
import { SectionPanel, StatCard } from '@/components/fiora/shared'
import { useNotifications } from '@/components/layout/Notifications'
import { PageActions } from '@/components/layout/PageActions'
import { Button } from '@/components/ui/button'
import { Dialog, DialogClose, DialogContent, DialogDescription, DialogFooter, DialogTitle, DialogTrigger } from '@/components/ui/dialog'
import { Unit } from '@/components/shared/Quantity'
import { Empty } from '@/features/home-dashboard/parts'
import { catalogQuery, readCatalogFilters } from '@/lib/catalogFilters'
import { count, countCompact, plural } from '@/lib/format'
import { useReload } from '@/lib/useReload'
import { useServiceRead } from '@/lib/useServiceRead'
import { bulkActions, CatalogBulk } from './CatalogBulk'
import { CatalogFilters } from './CatalogFilters'
import { CatalogChip, failure } from './CatalogParts'
import { ProductEditor } from './ProductEditor'
import { SettingsLoading } from './SettingsLoading'
import { More } from './SettingsParts'

function Help() {
  return <Dialog><DialogTrigger asChild><Button variant="outline"><CircleHelp aria-hidden="true" />Como funciona</Button></DialogTrigger>
    <DialogContent className="cat-dialog"><DialogTitle>Um cadastro, várias formas de encontrar</DialogTitle>
      <DialogDescription>Classificou aqui, vale para todo o Fiora.</DialogDescription>
      <ol className="cat-help"><li><strong>Tipo:</strong> cada produto tem um. Ele diz quem abastece, a CAF ou o Almoxarifado.</li>
        <li><strong>Espécies:</strong> quantas precisar, de qualquer grupo. Descrevem o produto e servem de filtro.</li>
        <li><strong>Sugestões (◇):</strong> o Fiora chuta pelo MV, pelo catálogo ou pelo nome. Só vira cadastro quando alguém confirma.</li>
        <li><strong>Em lote:</strong> marque produtos na lista para classificar de uma vez. Dá para desfazer.</li></ol>
      <DialogFooter><DialogClose asChild><Button variant="outline">Entendi</Button></DialogClose></DialogFooter></DialogContent></Dialog>
}

function Row({ row: p, terms, stocks, selected, select, open, confirm }: { row: CatalogProduct; terms: CatalogTerms; stocks: Map<string, string>; selected: boolean
  select: (checked: boolean) => void; open: () => void; confirm: () => void }) {
  const suggested = p.basis !== 'Saved'
  const names = p.species.map(id => terms.species.find(s => s.id === id)?.name ?? '?')
  return <tr data-selected={selected || undefined}>
    {terms.editable && <td className="cat-pick"><input type="checkbox" aria-label={`Selecionar ${p.name}`} checked={selected} onChange={e => select(e.target.checked)} /></td>}
    <th scope="row" className="cat-name"><button type="button" aria-haspopup="dialog" data-code={p.code} onClick={open}>{p.name}</button>
      <small>{p.code} · <Unit unit={p.unit} />{!p.active && ' · Inativo'}</small>
      {p.review && <small className="cat-review">A confirmar · sugestão pelo nome</small>}
      {p.alerts > 0 && <small>{plural(p.alerts, 'alerta para revisar', 'alertas para revisar')}</small>}</th>
    <td data-label="Tipo">{p.typeId == null ? <span className="cat-none">Sem tipo</span> : <CatalogChip suggested={suggested}>{terms.types.find(t => t.id === p.typeId)?.name ?? '?'}</CatalogChip>}</td>
    <td data-label="Espécies">{names.length ? <span className="cat-chips">{names.slice(0, 2).map(name => <CatalogChip key={name} suggested={suggested}>{name}</CatalogChip>)}
      {names.length > 2 && <span className="cat-chip" title={names.slice(2).join(', ')}>+{names.length - 2}<span className="sr-only">: {names.slice(2).join(', ')}</span></span>}</span> : <span className="cat-none">—</span>}
      {p.excluded && <small className="cat-out">Fora da Reposição</small>}</td>
    <td data-label="Criticidade" className={p.criticality == null ? 'cat-none' : undefined}>{criticalityLabel(p.criticality)}</td>
    <td data-label="Reposição">{restockLabel(p.restock)}</td>
    <td data-label="Estoque padrão">{p.defaultStock ? <>{p.defaultStock}<small>{stocks.get(p.defaultStock)}{p.stocks.length > 1 && ` +${p.stocks.length - 1}`}</small></> : <span className="cat-none">Sem vínculo</span>}</td>
    <td className="cat-go">{terms.editable && p.review
      ? <Button variant="ghost" size="icon" aria-label={`Confirmar sugestão de ${p.name}`} title="Confirmar sugestão" onClick={confirm}><Check aria-hidden="true" /></Button>
      : <Button variant="ghost" size="icon" aria-label={`Abrir ${p.name}`} title="Abrir produto" onClick={open}><ChevronRight aria-hidden="true" /></Button>}</td>
  </tr>
}

function BulkBar({ selected, page, select, choose }: { selected: number[]; page: CatalogPage; select: (ids: number[]) => void; choose: (action: BulkAction) => void }) {
  const all = page.itemIds.every(id => selected.includes(id))
  return <div className="cat-bulk" role="group" aria-label="Produtos selecionados"><strong role="status">{plural(selected.length, 'selecionado', 'selecionados')}</strong>
    {!all && <Button variant="outline" size="sm" onClick={() => select(page.itemIds)}>Selecionar todos os {count(page.total)}</Button>}
    <DropdownMenu.Root><DropdownMenu.Trigger asChild><Button size="sm">Mudar em lote<ChevronDown aria-hidden="true" /></Button></DropdownMenu.Trigger>
      <DropdownMenu.Portal><DropdownMenu.Content className="stk-options" align="end" sideOffset={5} collisionPadding={12}>{bulkActions.map(a =>
        <DropdownMenu.Item key={a.value} className="stk-option" onSelect={() => choose(a.value)}>{a.label}</DropdownMenu.Item>)}</DropdownMenu.Content></DropdownMenu.Portal></DropdownMenu.Root>
    <Button variant="ghost" size="sm" onClick={() => select([])}>Cancelar seleção</Button></div>
}

const none: number[] = []

/** Catálogo de Configurações: filtros no endereço, lista aos poucos, painel do produto em `?produto=` e mudança em lote. */
export default function CatalogTab() {
  const [params, setParams] = useSearchParams()
  const filters = useMemo(() => readCatalogFilters(params), [params])
  const query = catalogQuery(filters)
  const asked = params.get('produto')
  // Trocar de filtro volta ao começo da lista e solta a seleção: ela vale para o que está sendo visto.
  const [view, setView] = useState({ query, limit: step, selected: none })
  const { limit, selected } = view.query === query ? view : { limit: step, selected: none }
  const setLimit = (next: number) => setView({ query, limit: next, selected })
  const select = (next: number[]) => setView({ query, limit, selected: next })
  const read = useCallback((signal: AbortSignal) => loadCatalog(query, limit, signal), [query, limit])
  const { value: page, error, loading, retry, reload } = useReload(read)
  const terms = useReload(loadTerms)
  const sites = useServiceRead(loadSites)
  const stocks = useMemo(() => sites.data?.sites ?? [], [sites.data])
  const stockNames = useMemo(() => new Map(stocks.map(s => [s.code, s.name === s.code ? '' : s.name])), [stocks])
  const [bulk, setBulk] = useState<BulkAction>()
  const [done, setDone] = useState<{ message: string; undo?: BulkUndo; busy?: boolean }>()
  const [sequence, setSequence] = useState<string[]>()
  const { notify } = useNotifications()
  const panel = useRef<HTMLDivElement>(null)
  const refresh = () => Promise.all([reload(), terms.reload()])

  const change = (edit: (next: URLSearchParams) => void) => setParams(current => { const next = new URLSearchParams(current); edit(next); return next }, { replace: true })
  const apply = (key: string, values: string[]) => change(next => { next.delete(key); for (const v of values) next.append(key, v) })
  const clear = () => change(next => { for (const key of new Set(filters.keys())) next.delete(key) })
  const show = (code: string | null) => {
    // A ordem fica guardada enquanto o painel está aberto: salvar tira o produto do filtro, e o próximo continua sendo o próximo.
    setSequence(code ? sequence ?? page?.codes : undefined)
    change(next => { if (code) next.set('produto', code); else next.delete('produto') })
  }
  // O foco volta para a linha do último produto visto; quem veio de outra tela encontra o botão de volta.
  const closed = (code: string) => (panel.current?.querySelector<HTMLElement>(`[data-code="${CSS.escape(code)}"]`)
    ?? document.querySelector<HTMLElement>('.cfg-return a') ?? panel.current?.querySelector<HTMLElement>('input[type=search]'))?.focus()

  function applied(result: BulkResult) {
    setBulk(undefined)
    select(none)
    setDone({ message: `${plural(result.changed, 'produto alterado', 'produtos alterados')}.`, undo: result.undo ?? undefined })
    void refresh()
  }
  async function confirm(p: CatalogProduct) {
    try { applied(await applyBulk({ itemIds: [p.itemId], action: 'Confirm' })) }
    catch (error) { notify(failure(error, 'A sugestão não foi confirmada. Tenta de novo.'), 'error') }
  }
  async function undo() {
    if (!done?.undo) return
    setDone({ ...done, busy: true })
    try {
      const { restored, kept } = await undoBulk(done.undo)
      setDone({ message: `${plural(restored, 'produto voltou', 'produtos voltaram')} ao que era.${kept ? ` ${count(kept)} ${kept === 1 ? 'ficou' : 'ficaram'}: alguém mexeu depois.` : ''}` })
      void refresh()
    } catch (error) {
      setDone({ ...done, busy: false })
      notify(failure(error, 'Não deu para desfazer. Tenta de novo em alguns segundos.'), 'error')
    }
  }

  const data = terms.value
  const situation = (value: string) => { const next = new URLSearchParams(); if (value) next.set('situacao', value); const back = params.get('voltar'); if (back) next.set('voltar', back); return '/Configuracoes?' + next }
  const failed = error ?? terms.error
  if (!data) return failed ? <SectionPanel title="Catálogo de produtos"><div className="cat-empty" role="alert"><p>O catálogo não carregou. {failed}</p>
    <Button variant="outline" onClick={() => { retry(); terms.retry() }}>Tentar de novo</Button></div></SectionPanel> : <SettingsLoading kind="products" />
  const { counts, editable } = data
  const visible = page?.products ?? []
  const allVisible = visible.length > 0 && visible.every(p => selected.includes(p.itemId))
  return <div ref={panel} className="cat">
    <PageActions><Help /></PageActions>
    <div className="cat-stats">
      <StatCard title="No catálogo" value={countCompact(counts.products)} exact={count(counts.products)} unit="produtos" description="Cadastro único do Fiora" icon={Boxes} href={situation('')} />
      <StatCard title="A confirmar" value={countCompact(counts.review)} exact={count(counts.review)} unit="sugestões" description="Tipo sugerido só pelo nome" icon={CheckCheck} tone={counts.review ? 'warning' : 'regular'} href={situation('confirmar')} />
      <StatCard title="Sem tipo" value={countCompact(counts.noType)} exact={count(counts.noType)} unit="produtos" description="Sem gravação nem sugestão" icon={Tags} tone={counts.noType ? 'warning' : 'regular'} href={situation('sem-tipo')} />
    </div>
    {editable && counts.review > 0 && filters.get('situacao') !== 'confirmar' && <div className="cat-notice"><Lightbulb aria-hidden="true" /><div><strong>Há sugestões esperando sua revisão.</strong><small>O Fiora chutou o tipo pelo nome. Só vira cadastro quando alguém confirma.</small></div>
      <Button asChild variant="outline" size="sm"><Link to={situation('confirmar')}>Revisar sugestões</Link></Button></div>}
    <SectionPanel id="cat-lista" title="Catálogo de produtos" description={editable ? 'Classifique uma vez e encontre em todo o Fiora.' : 'Seu usuário só consulta: dá para filtrar e abrir, não para mudar.'}>
      <CatalogFilters terms={data} stocks={stocks} filters={filters} apply={apply} clear={clear} />
      {editable && page && selected.length > 0 && <BulkBar selected={selected} page={page} select={select} choose={setBulk} />}
      {error && <div className="cat-empty" role="alert"><p>A lista não atualizou. {error}</p><Button variant="outline" size="sm" onClick={retry}>Tentar de novo</Button></div>}
      {!page ? !error && <SettingsLoading kind="rows" /> : <div aria-busy={loading || undefined}>
        {visible.length > 0 && <div className="cat-scroll" role="region" aria-label="Catálogo de produtos" tabIndex={0}><table className="data-table cat-table">
          <caption className="sr-only">Catálogo de produtos</caption>
          <thead><tr>{editable && <th scope="col" className="cat-pick"><input type="checkbox" aria-label="Selecionar os produtos da tela" checked={allVisible} ref={box => { if (box) box.indeterminate = !allVisible && visible.some(p => selected.includes(p.itemId)) }}
            onChange={e => { const ids = visible.map(p => p.itemId); select(e.target.checked ? [...new Set([...selected, ...ids])] : selected.filter(id => !ids.includes(id))) }} /></th>}
            {['Produto', 'Tipo', 'Espécies', 'Criticidade', 'Reposição', 'Estoque padrão'].map(c => <th scope="col" key={c}>{c}</th>)}<th scope="col"><span className="sr-only">Ação</span></th></tr></thead>
          <tbody>{visible.map(p => <Row key={p.itemId} row={p} terms={data} stocks={stockNames} selected={selected.includes(p.itemId)} open={() => show(p.code)} confirm={() => void confirm(p)}
            select={checked => select(checked ? [...selected, p.itemId] : selected.filter(id => id !== p.itemId))} />)}</tbody></table></div>}
        {!page.total && (filters.size ? <Empty icon={Package} title="Nenhum produto com esses filtros">Tire um filtro ou procure por outro nome.</Empty>
          : <Empty icon={Package} title="O catálogo está vazio">Exporte o espelho de estoque para carregar os produtos.</Empty>)}
        {page.total > 0 && visible.length >= page.total ? <p className="cat-total" role="status">{plural(page.total, 'produto', 'produtos')}.</p>
          : <More shown={visible.length} total={page.total} limit={limit} busy={loading} more={setLimit} />}
      </div>}
    </SectionPanel>
    {done && <div className="cat-done" role="status"><Check size={17} aria-hidden="true" /><span>{done.message}</span>
      {done.undo && <Button variant="outline" size="sm" disabled={done.busy} onClick={undo}><Undo2 aria-hidden="true" />{done.busy ? 'Desfazendo…' : 'Desfazer'}</Button>}
      <Button variant="ghost" size="icon-sm" aria-label="Fechar aviso" onClick={() => setDone(undefined)}><X aria-hidden="true" /></Button></div>}
    {bulk && <CatalogBulk action={bulk} itemIds={selected} terms={data} closed={() => setBulk(undefined)} applied={applied} />}
    {asked != null && <ProductEditor code={asked} terms={data} sites={sites} codes={sequence ?? page?.codes ?? []} show={show} closed={closed} saved={() => { setSequence(sequence ?? page?.codes); void refresh() }} reloadTerms={terms.reload} />}
  </div>
}
