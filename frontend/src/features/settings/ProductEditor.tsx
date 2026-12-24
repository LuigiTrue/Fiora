import { useCallback, useEffect, useId, useRef, useState, type FormEvent, type ReactNode } from 'react'
import { Dialog } from 'radix-ui'
import { ChevronLeft, ChevronRight, Plus, TriangleAlert, X } from 'lucide-react'
import { ApiError } from '@/api/client'
import { useSession } from '@/auth/SessionProvider'
import { criticalityHistory, criticalityLabel, criticalityLevels } from '@/api/intelligence'
import { basisLabel, loadProduct, restockLabel, restockModes, saveProduct, type CatalogDetail, type CatalogTerms, type RestockMode } from '@/api/productCatalog'
import type { StockSite } from '@/api/productSettings'
import { AccessLink } from '@/components/shared/AccessLink'
import { Quantity } from '@/components/shared/Quantity'
import { Alert, AlertDescription, AlertTitle } from '@/components/ui/alert'
import { Button } from '@/components/ui/button'
import { Dialog as Confirm, DialogContent, DialogDescription, DialogFooter, DialogTitle } from '@/components/ui/dialog'
import { Input } from '@/components/ui/input'
import { brl } from '@/features/stock/presentation'
import { count, plural, stamp } from '@/lib/format'
import { useReload } from '@/lib/useReload'
import { useServiceRead } from '@/lib/useServiceRead'
import { productHref } from '@/modules'
import { CatalogChip, failure, SelectField, SpeciesPicker } from './CatalogParts'
import { SettingsLoading } from './SettingsLoading'
import { StockLinkField, stockOptions } from './StockLinkField'
import { TermDialog } from './TermDialog'

type Sites = { data?: { sites: StockSite[] }; error?: string; retry: () => void }
type Payload = Parameters<typeof saveProduct>[1]

function Block({ number, title, note, children }: { number: string; title: string; note?: string; children: ReactNode }) {
  const id = useId()
  return <section className="cat-block" aria-labelledby={id}><h3 id={id}><span aria-hidden="true">{number}</span>{title}{note && <small>{note}</small>}</h3>{children}</section>
}

function History({ itemId }: { itemId: number }) {
  const read = useCallback((signal: AbortSignal) => criticalityHistory(itemId, signal), [itemId])
  const { data, error, retry } = useServiceRead(read)
  if (error) return <p role="alert" className="cat-hint">O histórico não carregou. {error} <button type="button" className="cfg-text-button" onClick={retry}>Tentar de novo</button></p>
  if (!data) return <p className="cat-hint" role="status">Buscando o histórico…</p>
  return data.length ? <ul className="cat-history">{data.map(h => <li key={h.version}><strong>{criticalityLabel(h.current)}</strong> · {h.changedBy} · {stamp(h.changedAt)}{h.reason && <small>{h.reason}</small>}</li>)}</ul>
    : <p className="cat-hint">Nenhuma criticidade definida até hoje.</p>
}
function HistoryDetails({ itemId }: { itemId: number }) {
  const [open, setOpen] = useState(false)
  return <details className="cat-details" onToggle={e => setOpen(e.currentTarget.open)}><summary>Histórico de criticidade</summary>{open && <History itemId={itemId} />}</details>
}

/** O que o formulário edita. Os números ficam como texto até salvar. */
function draftOf({ product: p, settings: s }: CatalogDetail) {
  return {
    type: String(p.typeId ?? ''), species: p.species, criticality: String(p.criticality ?? ''), reason: '', restock: p.restock,
    linked: s.stocks ?? (s.defaultStock ? [s.defaultStock] : []), home: s.defaultStock ?? '', direct: s.directTo997 == null ? '' : s.directTo997 ? 'direct' : 'transfer',
    minimum: s.minimum?.toString() ?? '', site: s.minimumLocationId?.toString() ?? '',
    correct: s.targetUnit !== null, source: s.sourceUnit ?? p.unit, target: s.targetUnit ?? '', factor: String(s.factor), price: String(s.priceFactor),
  }
}
type Draft = ReturnType<typeof draftOf>

function payload(detail: CatalogDetail, d: Draft): Payload {
  const { settings: s, product: p } = detail
  const criticality = d.criticality === '' ? null : Number(d.criticality) as 0 | 1 | 2
  return {
    settings: { version: s.version, catalogVersion: s.catalogVersion, defaultStock: s.defaultElsewhere ? null : d.home || null, defaultElsewhere: s.defaultElsewhere, stocks: d.linked, directTo997: d.direct === '' ? null : d.direct === 'direct',
      sourceUnit: d.correct ? d.source.trim() : null, targetUnit: d.correct ? d.target.trim() : null, factor: d.correct ? Number(d.factor) : 1, priceFactor: d.correct ? Number(d.price) : 1,
      minimumElsewhere: s.minimumElsewhere, minimum: d.minimum === '' ? null : Number(d.minimum), minimumLocationId: d.minimum !== '' && d.site ? Number(d.site) : null },
    typeId: d.type ? Number(d.type) : null, species: d.type ? d.species : [], restock: d.restock, classifiedAt: detail.classifiedAt,
    ...(criticality !== (p.criticality ?? null) && { criticality: { criticality: criticality ?? undefined, expectedVersion: detail.criticalityVersion, reason: d.reason.trim() || null } }),
  }
}

function Form({ detail, terms, sites, busy, changed, submit, reloadTerms }: { detail: CatalogDetail; terms: CatalogTerms; sites: StockSite[]; busy: boolean
  changed: (dirty: boolean) => void; submit: (input: Payload) => void; reloadTerms: () => Promise<void> }) {
  const { product: p, settings, suggested } = detail
  const admin = useSession().user?.admin
  const [initial] = useState(() => draftOf(detail))
  const [d, setDraft] = useState(initial)
  const [options] = useState(() => stockOptions(sites, initial.linked, !terms.typeRequired))
  const [term, setTerm] = useState<'tipos' | 'especies'>()
  const [unit, setUnit] = useState(initial.correct)
  const set = (changes: Partial<Draft>) => setDraft(current => ({ ...current, ...changes }))
  const dirty = JSON.stringify(d) !== JSON.stringify(initial)
  useEffect(() => changed(dirty), [dirty, changed])
  const stockName = (code: string) => { const name = options.find(o => o.code === code)?.name; return name && name !== code ? `${name} · ${code}` : code }
  const out = [...terms.species.filter(s => d.type && d.species.includes(s.id) && !s.inReplenishment).map(s => s.name), d.direct === 'direct' && 'Abastecimento direto no 997'].filter(Boolean)
  // O padrão é sempre um dos vinculados: o primeiro marcado assume; desmarcar o padrão passa ao seguinte.
  function toggle(code: string, checked: boolean) {
    const linked = checked ? [...d.linked, code] : d.linked.filter(c => c !== code)
    if (settings.defaultElsewhere) return set({ linked })
    set({ linked, home: checked ? d.home || code : code === d.home ? linked[0] ?? '' : d.home })
  }
  function pick(kind: 'tipos' | 'especies', id: number) {
    setTerm(undefined)
    if (kind === 'tipos') set({ type: String(id) })
    else set({ species: [...new Set([...d.species, id])] })
  }
  const elsewhere = settings.defaultElsewhere, central = options.some(o => o.code === '997')
  const critical = criticalityLevels.find(l => String(l.value ?? '') === d.criticality)
  const minimumUnit = d.correct ? d.target || 'unidade correta' : p.unit
  return <><form id="cat-product" className="cat-form" onSubmit={(event: FormEvent) => { event.preventDefault(); submit(payload(detail, d)) }}>
    <Block number="01" title="Classificação"><fieldset className="cat-form" disabled={busy}><legend className="sr-only">Classificação</legend>
      <div className="cat-inline"><SelectField label="Tipo" value={d.type} onChange={type => set({ type })}
        options={[...(terms.typeRequired && initial.type ? [] : [{ value: '', label: 'Sem tipo' }]), ...terms.types.filter(t => t.active || String(t.id) === initial.type).map(t => ({ value: String(t.id), label: t.active ? t.name : `${t.name} (desativado)` }))]}
        hint={d.type ? `Abastecido ${terms.types.find(t => String(t.id) === d.type)?.warehouse ? 'pelo Almoxarifado' : 'pela CAF'}.` : detail.classifiedAt && suggested.typeId ? `Sem tipo gravado, volta a valer a sugestão: ${terms.types.find(t => t.id === suggested.typeId)?.name}.` : undefined} />
        {admin && terms.termsEditable && <Button type="button" variant="link" size="sm" onClick={() => setTerm('tipos')}><Plus aria-hidden="true" />Criar tipo</Button>}</div>
      <div className="cat-field" role="group" aria-labelledby="cat-species-title"><div className="cat-inline"><span id="cat-species-title">Espécies</span>
        {terms.termsEditable && <Button type="button" variant="link" size="sm" disabled={!d.type} onClick={() => setTerm('especies')}><Plus aria-hidden="true" />Criar espécie</Button>}</div>
        {d.type ? <><div className="cat-chips">{d.species.length ? d.species.map(id => <CatalogChip key={id}>{terms.species.find(s => s.id === id)?.name ?? '?'}</CatalogChip>) : <span className="cat-hint">Nenhuma espécie marcada.</span>}</div>
          <SpeciesPicker terms={terms} selected={d.species} onChange={species => set({ species })} disabled={busy} /></> : <p className="cat-hint">Escolha o tipo antes de marcar espécies.</p>}</div>
      {out.length > 0 && <p className="cat-note"><strong>Fora da Reposição:</strong> {out.join(', ')}.</p>}
      <SelectField label="Criticidade" value={d.criticality} disabled={!terms.criticalityEditable || detail.masterCode != null} onChange={criticality => set({ criticality })}
        options={criticalityLevels.map(l => ({ value: String(l.value ?? ''), label: l.title }))}
        hint={detail.masterCode ? <>Vem do produto mestre da família: {detail.masterName} ({detail.masterCode}).</> : <>{critical?.value == null ? 'O que acontece se este produto faltar?' : critical.detail}{!terms.criticalityEditable && ' Seu usuário não muda a criticidade.'}</>} />
      {d.criticality !== initial.criticality && <div className="cat-field"><label htmlFor="cat-reason">Justificativa (opcional)</label><Input id="cat-reason" maxLength={500} autoComplete="off" value={d.reason} onChange={e => set({ reason: e.target.value })} /></div>}
      {!detail.masterCode && <HistoryDetails itemId={p.itemId} />}
      <SelectField label="Forma de reposição" value={d.restock} onChange={v => set({ restock: v as RestockMode })} options={restockModes.map(m => ({ value: m.value, label: m.label }))}
        hint={<>{restockModes.find(m => m.value === d.restock)?.hint}{d.restock !== 'Automatic' && ' A escolha fica gravada; a tabela de Críticos ainda não a usa.'}</>} />
    </fieldset></Block>
    <Block number="02" title="Estoques"><fieldset className="cat-form" disabled={busy}><legend className="sr-only">Estoques</legend>
      <p className="cat-hint">Marque onde o produto fica. O consumo diário entra só no estoque padrão.</p>
      {elsewhere && <p className="cat-note">O estoque padrão deste produto está fora do seu acesso. O padrão e a forma de abastecimento ficam como estão.</p>}
      {terms.typeRequired && d.linked.length === 0 && <p className="cat-note" role="status">Sem estoque vinculado, o produto sai das suas telas ao salvar.</p>}
      <StockLinkField options={options} linked={d.linked} home={d.home} toggle={toggle} />
      {!elsewhere && <div className="cat-pair"><div className="cat-field"><label htmlFor="cat-home">Estoque padrão</label><select id="cat-home" value={d.home} required={d.linked.length > 0 || d.direct === 'direct'} onChange={e => set({ home: e.target.value })}>
        {d.linked.length === 0 ? <option value="">Sem vínculo</option> : !d.home && <option value="">Escolha entre os vinculados</option>}
        {d.linked.map(code => <option key={code} value={code} disabled={d.direct === 'direct' && code !== '997'}>{stockName(code)}</option>)}</select></div>
        <SelectField label="Forma de abastecimento" value={d.direct} onChange={direct => set(direct === 'direct' ? { direct, linked: d.linked.includes('997') ? d.linked : [...d.linked, '997'], home: '997' } : { direct })}
          options={[{ value: '', label: 'Pela classificação' }, { value: 'transfer', label: 'Reposição permitida' }, ...(central || d.direct === 'direct' ? [{ value: 'direct', label: 'Direto no 997' }] : [])]} /></div>}</fieldset></Block>
    <Block number="03" title="Estoque mínimo" note="opcional">{settings.minimumElsewhere ? <p className="cat-note">O mínimo deste produto vale para um estoque fora do seu acesso e fica como está.</p> : <fieldset className="cat-form" disabled={busy}><legend className="sr-only">Estoque mínimo</legend>
      <div className="cat-pair"><div className="cat-field"><label htmlFor="cat-minimum">Quantidade mínima ({minimumUnit})</label><Input id="cat-minimum" type="number" inputMode="decimal" min="0.001" step="0.001" autoComplete="off" value={d.minimum} onChange={e => set({ minimum: e.target.value })} />
        <p className="cat-hint">Vazio: o produto fica sem mínimo.</p></div>
        <SelectField label="Aplicar ao estoque" value={d.site} disabled={d.minimum === ''} onChange={site => set({ site })} options={[{ value: '', label: 'Todos (saldo total)' }, ...sites.map(s => ({ value: String(s.id), label: s.name === s.code ? s.code : `${s.name} · ${s.code}` }))]} /></div></fieldset>}</Block>
    <section className="cat-block"><details className="cat-details" open={unit} onToggle={e => setUnit(e.currentTarget.open)} onInvalidCapture={() => setUnit(true)}><summary><h3><span aria-hidden="true">04</span>Unidade no espelho<small>uso raro</small></h3></summary>
      <fieldset className="cat-form" disabled={busy}><legend className="sr-only">Unidade no espelho</legend>
        <label className="cat-check"><input type="checkbox" checked={d.correct} onChange={e => set({ correct: e.target.checked })} /><span>Corrigir a unidade na exportação<small>Vale na próxima exportação do espelho.</small></span></label>
        {d.correct && <><div className="cat-pair">
          <div className="cat-field"><label htmlFor="cat-source">Unidade no PDF</label><Input id="cat-source" required maxLength={100} autoComplete="off" value={d.source} onChange={e => set({ source: e.target.value })} /></div>
          <div className="cat-field"><label htmlFor="cat-target">Unidade correta</label><Input id="cat-target" required maxLength={100} autoComplete="off" placeholder="Ex.: galão" value={d.target} onChange={e => set({ target: e.target.value })} /></div>
          <div className="cat-field"><label htmlFor="cat-factor">Quantidade por unidade do PDF</label><Input id="cat-factor" type="number" inputMode="decimal" required min="0.000001" max="1000000" step="0.000001" value={d.factor} onChange={e => set({ factor: e.target.value })} /></div>
          <div className="cat-field"><label htmlFor="cat-price">Multiplicador do preço</label><Input id="cat-price" type="number" inputMode="decimal" required min="0.000001" max="1000000" step="0.000001" value={d.price} onChange={e => set({ price: e.target.value })} /></div></div>
          <p className="cat-note" aria-live="polite">{d.target && d.factor && d.source ? `1 ${d.source} no PDF = ${d.factor} ${d.target}. Preço do PDF × ${d.price || '…'} = preço por ${d.target}.` : 'Informe quanto vale cada unidade do PDF.'}</p></>}
      </fieldset></details></section>
  </form>
  {term && <TermDialog kind={term} id={null} terms={terms} closed={() => setTerm(undefined)} existing={id => pick(term, id)}
    saved={async id => { await reloadTerms(); if (id != null) pick(term, id) }} />}
  {settings.minimum != null && d.minimum === '' && <p className="cat-note" role="status">Ao salvar, o produto deixa de ter estoque mínimo.</p>}</>
}

function Facts({ detail, terms, sites }: { detail: CatalogDetail; terms: CatalogTerms; sites: StockSite[] }) {
  const { product: p, settings: s } = detail
  const stock = (code: string) => { const name = sites.find(x => x.code === code)?.name; return name && name !== code ? `${name} (${code})` : code }
  const row = (label: string, value: ReactNode) => <div><dt>{label}</dt><dd>{value || '—'}</dd></div>
  return <div className="cat-facts"><Block number="01" title="Classificação"><dl>{row('Tipo', terms.types.find(t => t.id === p.typeId)?.name ?? 'Sem tipo')}
    {row('Espécies', p.species.map(id => terms.species.find(x => x.id === id)?.name).join(', '))}{row('Criticidade', criticalityLabel(p.criticality))}{row('Forma de reposição', restockLabel(p.restock))}</dl>
    {!detail.masterCode && <HistoryDetails itemId={p.itemId} />}</Block>
    <Block number="02" title="Estoques"><dl>{row('Vinculados', (s.stocks ?? []).map(stock).join(', '))}{row('Padrão', s.defaultElsewhere ? 'Estoque fora do seu acesso' : s.defaultStock && stock(s.defaultStock))}
      {row('Abastecimento', s.directTo997 == null ? 'Pela classificação' : s.directTo997 ? 'Direto no 997' : 'Reposição permitida')}</dl></Block>
    <Block number="03" title="Estoque mínimo"><dl>{row('Quantidade', s.minimumElsewhere ? 'Vale para um estoque fora do seu acesso' : s.minimum != null && <Quantity value={s.minimum} unit={s.targetUnit ?? p.unit} />)}{s.minimum != null && row('Aplicado a', s.minimumLocationId == null ? 'Todos os estoques' : sites.find(x => x.id === s.minimumLocationId)?.name)}</dl></Block>
    {s.targetUnit && <Block number="04" title="Unidade no espelho"><dl>{row('Correção', `1 ${s.sourceUnit} no PDF = ${s.factor} ${s.targetUnit}`)}{row('Multiplicador do preço', String(s.priceFactor))}</dl></Block>}
  </div>
}

/**
 * Painel do produto: abre por `?produto=`, percorre a lista filtrada e grava tudo de uma vez. Salvar um produto com sugestão
 * grava o tipo e as espécies que estão na tela, e a sugestão deixa de ser sugestão.
 */
type EditorProps = { code: string; codes: string[]; terms: CatalogTerms; sites: Sites
  show: (code: string | null) => void; closed: (code: string) => void; saved: () => void; reloadTerms: () => Promise<void> }
export function ProductEditor({ code, codes, terms, sites, show, closed, saved, reloadTerms }: EditorProps) {
  const read = useCallback((signal: AbortSignal) => loadProduct(code, signal), [code])
  const { value, error: failed, retry, reload } = useReload(read)
  const detail = value?.product.code === code ? value : undefined
  const [state, setState] = useState<{ code: string; dirty: boolean; busy?: boolean; error?: string; conflict?: boolean; saved?: boolean }>({ code, dirty: false })
  const status = state.code === code ? state : { code, dirty: false }
  const [leaving, setLeaving] = useState<{ to: string | null }>()
  const body = useRef<HTMLDivElement>(null)
  const title = useId()
  const index = codes.indexOf(code)
  const { dirty, busy, error, conflict } = status
  const changed = useCallback((now: boolean) => setState(s => s.code === code ? { ...s, dirty: now, saved: now ? false : s.saved } : { code, dirty: now }), [code])
  const go = (to: string | null) => { if (busy) return; if (dirty) setLeaving({ to }); else { show(to); body.current?.scrollTo(0, 0) } }
  useEffect(() => {
    if (!dirty) return
    const stay = (event: BeforeUnloadEvent) => event.preventDefault()
    window.addEventListener('beforeunload', stay)
    return () => window.removeEventListener('beforeunload', stay)
  }, [dirty])
  async function submit(input: Payload) {
    if (!detail) return
    setState({ code, dirty: true, busy: true })
    try {
      await saveProduct(detail.product.itemId, input)
      saved()
      // Sem estoque vinculado, o produto deixa de aparecer para quem não administra.
      if (terms.typeRequired && !input.settings?.stocks?.length) return show(null)
      await reload()
      setState({ code, dirty: false, saved: true })
    } catch (e) { setState({ code, dirty: true, error: failure(e, 'O produto não foi salvo. Tenta de novo em alguns segundos.'), conflict: e instanceof ApiError && e.status === 409 }) }
  }
  const p = detail?.product
  const problem = failed ?? sites.error
  const suggested = p != null && p.typeId != null && p.basis !== 'Saved'
  return <Dialog.Root open onOpenChange={open => { if (!open) go(null) }}><Dialog.Portal><Dialog.Overlay className="stk-overlay" />
    <Dialog.Content className="stk-sheet cat-sheet" aria-describedby={undefined} onCloseAutoFocus={e => { e.preventDefault(); closed(code) }}>
      <header className="cat-sheet-head"><p className="eyebrow">{terms.editable ? 'CADASTRO DO PRODUTO' : 'CONSULTA DO PRODUTO'}</p>
        <Dialog.Title id={title}>{p?.name ?? `Produto ${code}`}</Dialog.Title>
        {p && detail && <p className="cat-hint">{p.code} · Saldo: <Quantity value={detail.balance} unit={p.unit} /> · {brl(detail.stockValue)} · <AccessLink className="item-link" to={productHref(p.code)}>Ficha do produto</AccessLink></p>}
        <Dialog.Close className="cfg-close" aria-label="Fechar produto"><X size={18} aria-hidden="true" /></Dialog.Close>
        <div className="cat-sequence"><span role="status">{index < 0 ? 'Fora do filtro atual' : `${count(index + 1)} de ${count(codes.length)} deste filtro`}</span>
          <Button type="button" variant="outline" size="icon-sm" aria-label="Produto anterior" disabled={index <= 0} onClick={() => go(codes[index - 1])}><ChevronLeft aria-hidden="true" /></Button>
          <Button type="button" variant="outline" size="icon-sm" aria-label="Próximo produto" disabled={index < 0 || index >= codes.length - 1} onClick={() => go(codes[index + 1])}><ChevronRight aria-hidden="true" /></Button></div></header>
      <div className="cat-sheet-body" ref={body}>
        {!detail || !sites.data ? problem ? <div className="cat-empty" role="alert"><p>O produto não abriu. {problem}</p><Button variant="outline" onClick={() => { if (failed) retry(); if (sites.error) sites.retry() }}>Tentar de novo</Button></div>
          : <SettingsLoading kind="editor" /> : <>
          {detail.issues.length > 0 && <Alert className="cfg-alert" role="group" aria-label="Para revisar"><TriangleAlert aria-hidden="true" /><AlertTitle>{plural(detail.issues.length, 'alerta para revisar', 'alertas para revisar')}</AlertTitle>
            <AlertDescription><ul className="cfg-issues">{detail.issues.map(issue => <li key={issue}>{issue}</li>)}</ul></AlertDescription></Alert>}
          {suggested && <div className="cat-note"><strong>◇ Sugestão a confirmar</strong><p>Tipo e espécies sugeridos {basisLabel(p!.basis)}{p!.family && ` (${p!.family})`}. {terms.editable ? 'Confira e salve o produto para confirmar.' : 'Ninguém confirmou ainda.'}</p></div>}
          {terms.editable ? <Form key={[code, detail.settings.version, detail.settings.catalogVersion, detail.classifiedAt, detail.criticalityVersion].join('|')} detail={detail} terms={terms} sites={sites.data.sites} busy={!!busy} changed={changed} submit={submit} reloadTerms={reloadTerms} />
            : <Facts detail={detail} terms={terms} sites={sites.data.sites} />}
          {detail.classifiedBy && detail.classifiedAt && <p className="cat-hint cat-signature">Tipo gravado por {detail.classifiedBy} em {stamp(detail.classifiedAt)}.</p>}</>}
      </div>
      <footer className="cat-sheet-foot">{error && <p role="alert" className="cat-error">{error} {conflict && <button type="button" className="cfg-text-button" onClick={() => { setState({ code, dirty: false }); void reload() }}>Recarregar produto</button>}</p>}
        <div><span role="status" className="cat-hint">{!terms.editable ? 'Seu usuário só consulta.' : busy ? '' : dirty ? 'Alterações não salvas' : status.saved ? 'Produto salvo. Menos um pra labuta.' : ''}</span>
          <Button type="button" variant="outline" disabled={busy} onClick={() => go(null)}>Fechar</Button>
          {terms.editable && detail && <Button type="submit" form="cat-product" disabled={busy || !dirty && !suggested}>{busy ? 'Salvando…' : 'Salvar produto'}</Button>}</div></footer>
      <Confirm open={!!leaving} onOpenChange={open => { if (!open) setLeaving(undefined) }}><DialogContent className="cat-dialog"><DialogTitle>Descartar alterações?</DialogTitle>
        <DialogDescription>O que você mudou em {p?.name ?? 'este produto'} ainda não foi salvo.</DialogDescription>
        <DialogFooter><Button variant="outline" onClick={() => setLeaving(undefined)}>Continuar editando</Button>
          <Button variant="destructive" onClick={() => { const to = leaving!.to; setLeaving(undefined); setState({ code, dirty: false }); show(to) }}>Descartar alterações</Button></DialogFooter></DialogContent></Confirm>
    </Dialog.Content></Dialog.Portal></Dialog.Root>
}
