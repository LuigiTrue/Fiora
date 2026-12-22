import { useCallback, useState } from 'react'
import { Button } from '@/components/ui/button'
import { useNotifications } from '@/components/layout/Notifications'
import { SegmentedChoice } from '@/components/shared/SegmentedChoice'
import { StockSelect } from '@/features/stock/StockSelect'
import {
  basisLabel, confirmProductTypes, kindLabels, kindPlurals, kinds, loadProductTypes, saveProductType, species as allSpecies,
  speciesLabels, type ProductKind, type ProductSpecies, type ProductTypeRow, type ProductTypeView,
} from '@/api/productTypes'
import { step } from '@/api/productSettings'
import { count, plural } from '@/lib/format'
import { useReload, useSettled } from '@/lib/useReload'
import { unitLabel } from '@/lib/units'
import { SettingsLoading } from './SettingsLoading'
import { More, SearchField } from './SettingsParts'

const views: { value: ProductTypeView; label: string }[] = [
  { value: 'Review', label: 'A confirmar' }, { value: 'Saved', label: 'Gravados' },
  { value: 'Excluded', label: 'Fora da reposição' }, { value: 'All', label: 'Todos' },
]
const kindOptions = kinds.map(value => ({ value, label: kindLabels[value] }))
const speciesOptions = [{ value: '', label: 'Sem espécie' }, ...allSpecies.map(value => ({ value, label: speciesLabels[value] }))]
const failure = (error: unknown, fallback: string) => error instanceof Error ? error.message : fallback
const savedOn = (iso: string) => new Date(iso).toLocaleDateString('pt-BR', { timeZone: 'America/Sao_Paulo' })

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
  const detail = [p.code, unitLabel(p.unit), p.stocks.length ? p.stocks.join(' · ') : 'sem estoque vinculado', p.family && 'MV: ' + p.family].filter(Boolean).join(' · ')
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

export default function ProductTypes({ username: me }: { username: string }) {
  // Sem lista escolhida, o servidor abre nos que faltam confirmar ou, sem nenhum, em todos.
  const [asked, setAsked] = useState<ProductTypeView>()
  const [catalog, setCatalog] = useState(false)
  const [limit, setLimit] = useState(step)
  const [query, setQuery] = useState('')
  const search = useSettled(query.trim())
  const read = useCallback((signal: AbortSignal) => loadProductTypes({ view: asked, catalog, search, limit }, signal), [asked, catalog, search, limit])
  const { value: page, error, loading, retry, reload } = useReload(read)
  // Quem acabou de mudar continua na lista até trocar o filtro, para dar tempo de corrigir um clique errado.
  const [held, setHeld] = useState<ProductTypeRow[]>([])
  const [busy, setBusy] = useState<number>()
  const [bulk, setBulk] = useState<'confirm' | 'saving'>()
  const [announcement, setAnnouncement] = useState('')
  const { notify } = useNotifications()
  if (!page) return error ? <section className="stk-panel"><p role="alert">Os tipos de produto não carregaram. {error}</p>
    <Button variant="outline" onClick={retry}>Tentar de novo</Button></section> : <SettingsLoading kind="catalog" />

  const { view, counts, editable } = page
  const kept = new Set(held.map(p => p.itemId))
  const rows = [...held, ...page.products.filter(p => !kept.has(p.itemId))]
  const done = new Set(held.filter(p => !p.review).map(p => p.itemId))
  const confirmable = page.confirmable.filter(id => !done.has(id))
  const locked = bulk === 'saving'
  const totals = kinds.map(kind => plural({ Medication: counts.medications, Solution: counts.solutions, Material: counts.materials }[kind], kindLabels[kind], kindPlurals[kind]).toLocaleLowerCase('pt-BR'))

  // Trocar o recorte volta ao começo da lista e solta quem ficou nela.
  function restart(next: ProductTypeView = view) {
    setAsked(next)
    setLimit(step)
    setHeld([])
    setBulk(undefined)
  }
  async function replace(changed: ProductTypeRow[]) {
    const byId = new Map(changed.map(p => [p.itemId, p]))
    setHeld(rows.map(p => byId.get(p.itemId) ?? p))
    // A lista aberta pelo servidor fica fixa: confirmar o último produto não troca a tela de lista.
    if (asked) await reload()
    else setAsked(view)
  }
  async function save(p: ProductTypeRow, kind: ProductKind | null, species: ProductSpecies | null) {
    setBusy(p.itemId)
    try {
      await saveProductType(p.itemId, kind, species)
      const s = p.suggestion
      await replace([kind == null
        ? { ...p, kind: s.kind, species: s.species, basis: s.basis, review: s.review, updatedBy: null, updatedAt: null }
        : { ...p, kind, species, basis: 'Saved', review: false, updatedBy: me, updatedAt: new Date().toISOString() }])
      setAnnouncement(kind == null ? `${p.name}: tipo apagado, vale a sugestão.`
        : `${p.name}: ${kindLabels[kind]}${species ? ', ' + speciesLabels[species] : ''} gravado.`)
    } catch (error) { notify(failure(error, 'O tipo não foi gravado. Tenta de novo em alguns segundos.'), 'error') }
    finally { setBusy(undefined) }
  }
  async function confirmAll() {
    setBulk('saving')
    try {
      const targets = new Set(confirmable)
      const { confirmed } = await confirmProductTypes(confirmable)
      const now = new Date().toISOString()
      await replace(rows.filter(p => targets.has(p.itemId)).map(p => ({ ...p, basis: 'Saved', review: false, updatedBy: me, updatedAt: now })))
      notify(confirmed === 0 ? 'Esses produtos já tinham tipo gravado.' : `${plural(confirmed, 'tipo gravado', 'tipos gravados')}. Menos labuta na reposição.`)
    } catch (error) { notify(failure(error, 'As sugestões não foram gravadas. Tenta de novo em alguns segundos.'), 'error') }
    finally { setBulk(undefined) }
  }

  return <section className="cfg-panel ptype-panel" aria-busy={loading || undefined}><header className="cfg-table-head"><div><h2>Tipos de produto</h2>
    <p className="cfg-meta" role="status">{plural(page.total, 'produto', 'produtos')} · {count(counts.review)} a confirmar</p>
    <p className="cfg-meta">O tipo diz a quem pedir: medicamentos e soros, à CAF; materiais, ao Almoxarifado.</p>
    <p className="cfg-meta ptype-counts">{catalog ? 'No catálogo' : 'Na reposição'}: {totals.join(' · ')} · {count(counts.excluded)} fora</p></div>
    <div className="cfg-filters"><SearchField label="Buscar produto por nome ou código" value={query} change={value => { setQuery(value); restart() }} />
      <StockSelect label="Mostrar produtos" value={view} onChange={next => restart(next as ProductTypeView)} options={views} />
      <Button type="button" size="sm" variant={catalog ? 'outline' : 'secondary'} aria-pressed={!catalog} title="Produtos vinculados ao 997, 998 ou 1059"
        onClick={() => { setCatalog(!catalog); restart() }}>Só os da reposição</Button></div></header>
    {error && <p className="cfg-empty" role="alert">A lista não atualizou. {error} <button type="button" onClick={retry}>Tentar de novo</button></p>}

    {editable && confirmable.length > 1 && <div className="cfg-subhead-row ptype-bulk">
      <p className="cfg-meta">Corrija o que estiver errado e grave o resto de uma vez.</p>
      {bulk !== 'confirm' && <Button type="button" size="sm" variant="outline" disabled={locked || busy != null} aria-busy={locked}
        onClick={() => setBulk('confirm')}>{locked ? 'Gravando…' : `Confirmar sugestões (${count(confirmable.length)})`}</Button>}
    </div>}
    {bulk === 'confirm' && <div className="cfg-bulk-confirm" role="group" aria-label="Confirmar as sugestões da lista">
      <p className="cfg-meta">Gravar a sugestão dos {count(confirmable.length)} produtos da lista? Depois dá pra mudar um por um.</p>
      <div className="cfg-bulk-actions">
        <Button type="button" size="sm" autoFocus onClick={() => void confirmAll()}>Gravar {count(confirmable.length)}</Button>
        <Button type="button" size="sm" variant="ghost" onClick={() => setBulk(undefined)}>Cancelar</Button>
      </div>
    </div>}

    <p className="sr-only" aria-live="polite">{announcement}</p>
    {rows.length > 0 && <ul className="ptype-list" aria-label="Produtos e tipos" aria-busy={locked}>
      {rows.map(p => <TypeRow key={p.itemId} product={p} editable={editable} me={me}
        busy={busy === p.itemId || locked} save={save} />)}
    </ul>}
    <More shown={page.products.length} total={page.total} limit={limit} busy={loading} more={next => { setAsked(view); setLimit(next) }} />
    {!rows.length && <p className="cfg-empty">{query
      ? <>Nada com esse nome. Confere o código, que zero à esquerda conta. <button type="button" onClick={() => { setQuery(''); restart() }}>Limpar busca</button></>
      : view === 'Review' ? <>Sem novidade: nenhum produto a confirmar. <button type="button" onClick={() => restart('All')}>Mostrar todos</button></>
      : page.scope ? 'Nenhum produto neste filtro.'
      : !catalog ? <>Nenhum produto vinculado ao 997, 998 ou 1059. Vincule em Estoques. <button type="button" onClick={() => { setCatalog(true); restart() }}>Mostrar o catálogo</button></>
      : 'O catálogo está vazio. Exporte o espelho de estoque para carregar os produtos.'}</p>}
  </section>
}
