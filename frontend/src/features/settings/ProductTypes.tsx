import { useMemo, useState } from 'react'
import { Button } from '@/components/ui/button'
import { useNotifications } from '@/components/layout/Notifications'
import { SegmentedChoice } from '@/components/shared/SegmentedChoice'
import { StockSelect } from '@/features/stock/StockSelect'
import {
  basisLabel, confirmProductTypes, excluded, kindLabels, kindPlurals, kinds, loadProductTypes, saveProductType, species as allSpecies,
  speciesLabels, type ProductKind, type ProductSpecies, type ProductTypeRow,
} from '@/api/productTypes'
import { useServiceRead } from '@/lib/useServiceRead'
import { SettingsLoading } from './SettingsLoading'
import { matches, SearchField } from './SettingsParts'

type View = 'review' | 'saved' | 'excluded' | 'all'
const views: { value: View; label: string }[] = [
  { value: 'review', label: 'A confirmar' }, { value: 'saved', label: 'Gravados' },
  { value: 'excluded', label: 'Fora da reposição' }, { value: 'all', label: 'Todos' },
]
const page = 60
const supplySites = ['997', '998', '1059']
const kindOptions = kinds.map(value => ({ value, label: kindLabels[value] }))
const speciesOptions = [{ value: '', label: 'Sem espécie' }, ...allSpecies.map(value => ({ value, label: speciesLabels[value] }))]
const failure = (error: unknown, fallback: string) => error instanceof Error ? error.message : fallback
const plural = (count: number, one: string, many: string) => `${count.toLocaleString('pt-BR')} ${count === 1 ? one : many}`
const savedOn = (iso: string) => new Date(iso).toLocaleDateString('pt-BR', { timeZone: 'America/Sao_Paulo' })
const inSupply = (p: ProductTypeRow) => p.stocks.some(code => supplySites.includes(code))
const show = (view: View, p: ProductTypeRow) => view === 'all' || (view === 'review' ? p.review
  : view === 'saved' ? p.basis === 'Saved' : excluded(p))

function exclusion(p: ProductTypeRow) {
  if (p.species === 'Controlled') return 'Controlado: fora da reposição'
  return p.directTo997 ? 'Abastecimento direto no 997: fora da reposição' : null
}

function Basis({ product: p, me }: { product: ProductTypeRow; me: string }) {
  if (p.basis === 'Saved') return <>Gravado por {p.updatedBy === me ? 'você' : p.updatedBy || 'alguém da equipe'}{p.updatedAt && ` em ${savedOn(p.updatedAt)}`}</>
  if (p.basis === 'None') return <>Sem sugestão: escolha o tipo</>
  return <>Sugestão {basisLabel(p.basis).toLocaleLowerCase('pt-BR')}{p.review && ': confirme'}</>
}

function TypeRow({ product: p, editable, busy, me, save }: {
  product: ProductTypeRow; editable: boolean; busy: boolean; me: string
  save: (product: ProductTypeRow, kind: ProductKind | null, species: ProductSpecies | null) => Promise<void>
}) {
  const out = exclusion(p)
  const detail = [p.code, p.unit, p.stocks.length ? p.stocks.join(' · ') : 'sem estoque vinculado', p.family && 'MV: ' + p.family].filter(Boolean).join(' · ')
  const speciesLocked = !editable || busy || p.kind == null || p.kind === 'Material'
  return <li className="ptype-row" aria-busy={busy}>
    <span className="cfg-name"><strong>{p.name}</strong><small>{detail}</small></span>
    <div className="ptype-controls">
      {editable
        ? <SegmentedChoice legend={'Tipo de ' + p.name} hideLegend size="sm" value={p.kind} options={kindOptions} disabled={busy}
            onChange={kind => void save(p, kind, kind === 'Material' ? null : p.species)} />
        : <span className="cfg-class">{p.kind ? kindLabels[p.kind] : 'Sem tipo'}</span>}
      {editable
        ? <StockSelect label={'Espécie de ' + p.name} value={p.kind === 'Material' ? '' : p.species ?? ''} options={speciesOptions}
            disabled={speciesLocked} onChange={value => void save(p, p.kind, (value || null) as ProductSpecies | null)} />
        : p.species && <span className="cfg-meta">{speciesLabels[p.species]}</span>}
    </div>
    <p className="ptype-basis">
      <span><Basis product={p} me={me} /></span>
      {out && <span className="ptype-out">{out}</span>}
      {editable && p.basis === 'Saved' && <button type="button" className="cfg-text-button" disabled={busy}
        onClick={() => void save(p, null, null)}>Voltar à sugestão</button>}
      {editable && p.review && p.kind != null && <button type="button" className="cfg-text-button" disabled={busy}
        onClick={() => void save(p, p.kind, p.species)}>Confirmar {kindLabels[p.kind].toLocaleLowerCase('pt-BR')}</button>}
    </p>
  </li>
}

function Types({ initial, editable, me }: { initial: ProductTypeRow[]; editable: boolean; me: string }) {
  const [rows, setRows] = useState(initial)
  const [query, setQuery] = useState('')
  const [scope, setScope] = useState(true)
  const [view, setView] = useState<View>(() => initial.some(p => p.review && inSupply(p)) ? 'review' : 'all')
  const [limit, setLimit] = useState(page)
  const [busy, setBusy] = useState<number>()
  const [bulk, setBulk] = useState<'confirm' | 'saving'>()
  const [announcement, setAnnouncement] = useState('')
  // Quem acabou de mudar continua na lista até trocar o filtro, para dar tempo de corrigir um clique errado.
  const [touched, setTouched] = useState<ReadonlySet<number>>(new Set())
  const { notify } = useNotifications()
  const scoped = useMemo(() => scope ? rows.filter(inSupply) : rows, [rows, scope])
  const records = scoped.filter(p => (show(view, p) || touched.has(p.itemId)) && matches(query, p.name, p.code))
  const pending = scoped.filter(p => p.review).length
  const confirmable = view === 'review' ? records.filter(p => p.review && p.kind != null) : []
  const counts = kinds.map(kind => ({ kind, count: scoped.filter(p => p.kind === kind && !excluded(p)).length }))
  const out = scoped.filter(excluded).length
  const locked = bulk === 'saving'

  function replace(changed: ProductTypeRow[]) {
    const byId = new Map(changed.map(p => [p.itemId, p]))
    setRows(current => current.map(p => byId.get(p.itemId) ?? p))
  }
  async function save(p: ProductTypeRow, kind: ProductKind | null, species: ProductSpecies | null) {
    setBusy(p.itemId)
    try {
      await saveProductType(p.itemId, kind, species)
      const s = p.suggestion
      replace([kind == null
        ? { ...p, kind: s.kind, species: s.species, basis: s.basis, review: s.review, updatedBy: null, updatedAt: null }
        : { ...p, kind, species, basis: 'Saved', review: false, updatedBy: me, updatedAt: new Date().toISOString() }])
      setTouched(current => new Set(current).add(p.itemId))
      setAnnouncement(kind == null ? `${p.name}: tipo apagado, vale a sugestão.`
        : `${p.name}: ${kindLabels[kind]}${species ? ', ' + speciesLabels[species] : ''} gravado.`)
    } catch (error) { notify(failure(error, 'O tipo não foi gravado. Tenta de novo em alguns segundos.'), 'error') }
    finally { setBusy(undefined) }
  }
  async function confirmAll() {
    setBulk('saving')
    try {
      const targets = confirmable
      const { confirmed } = await confirmProductTypes(targets.map(p => p.itemId))
      const now = new Date().toISOString()
      replace(targets.map(p => ({ ...p, basis: 'Saved', review: false, updatedBy: me, updatedAt: now })))
      notify(confirmed === 0 ? 'Esses produtos já tinham tipo gravado.' : `${plural(confirmed, 'tipo gravado', 'tipos gravados')}. Menos labuta na reposição.`)
    } catch (error) { notify(failure(error, 'As sugestões não foram gravadas. Tenta de novo em alguns segundos.'), 'error') }
    finally { setBulk(undefined) }
  }
  function changeView(next: string) { setView(next as View); setLimit(page); setBulk(undefined); setTouched(new Set()) }

  return <section className="cfg-panel ptype-panel"><header className="cfg-table-head"><div><h2>Tipos de produto</h2>
    <p className="cfg-meta" role="status">{plural(records.length, 'produto', 'produtos')} · {plural(pending, 'a confirmar', 'a confirmar')}</p>
    <p className="cfg-meta">O tipo separa a reposição em medicamentos, soros e materiais e diz a quem pedir quando o Fracionamento não tem: medicamentos e soros, à CAF; materiais, ao Almoxarifado. Controlados e itens de abastecimento direto no 997 ficam fora da reposição.</p>
    <p className="cfg-meta ptype-counts">{scope ? 'Nos estoques da reposição' : 'No catálogo'}: {counts.map(c => plural(c.count, kindLabels[c.kind], kindPlurals[c.kind]).toLocaleLowerCase('pt-BR')).join(' · ')} · {plural(out, 'fora da reposição', 'fora da reposição')}</p></div>
    <div className="cfg-filters"><SearchField label="Buscar produto por nome ou código" value={query} change={value => { setQuery(value); setLimit(page) }} />
      <StockSelect label="Mostrar produtos" value={view} onChange={changeView} options={views} />
      <Button type="button" size="sm" variant={scope ? 'secondary' : 'outline'} aria-pressed={scope} title="Produtos vinculados ao 997, 998 ou 1059"
        onClick={() => { setScope(!scope); setLimit(page); setTouched(new Set()) }}>Só os da reposição</Button></div></header>

    {editable && confirmable.length > 1 && <div className="cfg-subhead-row ptype-bulk">
      <p className="cfg-meta">Confira a lista e corrija o que estiver errado. O resto dá pra gravar de uma vez.</p>
      {bulk !== 'confirm' && <Button type="button" size="sm" variant="outline" disabled={locked || busy != null} aria-busy={locked}
        onClick={() => setBulk('confirm')}>{locked ? 'Gravando…' : `Confirmar sugestões (${confirmable.length.toLocaleString('pt-BR')})`}</Button>}
    </div>}
    {bulk === 'confirm' && <div className="cfg-bulk-confirm" role="group" aria-label="Confirmar as sugestões listadas">
      <p className="cfg-meta">Gravar a sugestão dos {confirmable.length.toLocaleString('pt-BR')} produtos listados? Os sem sugestão continuam a confirmar. Depois dá pra mudar um por um.</p>
      <div className="cfg-bulk-actions">
        <Button type="button" size="sm" autoFocus onClick={() => void confirmAll()}>Gravar {confirmable.length.toLocaleString('pt-BR')}</Button>
        <Button type="button" size="sm" variant="ghost" onClick={() => setBulk(undefined)}>Cancelar</Button>
      </div>
    </div>}

    <p className="sr-only" aria-live="polite">{announcement}</p>
    {records.length > 0 && <ul className="ptype-list" aria-label="Produtos e tipos" aria-busy={locked}>
      {records.slice(0, limit).map(p => <TypeRow key={p.itemId} product={p} editable={editable} me={me}
        busy={busy === p.itemId || locked} save={save} />)}
    </ul>}
    {records.length > limit && <div className="ptype-more"><p className="cfg-meta">Mostrando {limit.toLocaleString('pt-BR')} de {records.length.toLocaleString('pt-BR')}.</p>
      <Button type="button" variant="outline" size="sm" onClick={() => setLimit(limit + page)}>Mostrar mais {Math.min(page, records.length - limit)}</Button></div>}
    {!records.length && <p className="cfg-empty">{query
      ? <>Nada com esse nome. Confere o código, que zero à esquerda conta. <button onClick={() => setQuery('')}>Limpar busca</button></>
      : view === 'review' ? <>Sem novidade: nenhum produto a confirmar. <button onClick={() => changeView('all')}>Mostrar todos</button></>
      : scoped.length ? 'Nenhum produto neste filtro.'
      : scope ? <>Nenhum produto vinculado ao 997, 998 ou 1059. Vincule em Estoques. <button onClick={() => setScope(false)}>Mostrar o catálogo</button></>
      : 'O catálogo está vazio. Exporte o espelho de estoque para carregar os produtos.'}</p>}
  </section>
}

export default function ProductTypes({ username }: { username: string }) {
  const { data, loading, error, retry } = useServiceRead(loadProductTypes)
  if (loading) return <SettingsLoading kind="catalog" />
  if (error || !data) return <section className="stk-panel"><p role="alert">Os tipos de produto não carregaram. {error}</p>
    <Button variant="outline" onClick={retry}>Tentar novamente</Button></section>
  return <Types initial={data.products} editable={data.editable} me={username} />
}
