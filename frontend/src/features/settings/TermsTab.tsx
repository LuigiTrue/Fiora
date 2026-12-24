import { useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import { ArrowDown, ArrowUp, Plus, Tags } from 'lucide-react'
import { loadTerms, orderGroups, type CatalogTerms, type TermKind } from '@/api/productCatalog'
import { SectionPanel } from '@/components/fiora/shared'
import { SegmentedChoice } from '@/components/shared/SegmentedChoice'
import { useNotifications } from '@/components/layout/Notifications'
import { Button } from '@/components/ui/button'
import { Empty } from '@/features/home-dashboard/parts'
import { count, plural } from '@/lib/format'
import { useReload } from '@/lib/useReload'
import { failure } from './CatalogParts'
import { SettingsLoading } from './SettingsLoading'
import { matches, SearchField } from './SettingsParts'
import { TermDialog, termNames } from './TermDialog'

const lists: { value: TermKind; label: string }[] = [{ value: 'tipos', label: 'Tipos' }, { value: 'especies', label: 'Espécies' }, { value: 'grupos', label: 'Grupos' }]
const products = (n: number) => plural(n, 'produto', 'produtos')

function Types({ rows, editable, open }: { rows: CatalogTerms['types']; editable: boolean; open: (id: number) => void }) {
  return <div className="cat-scroll" role="region" aria-label="Tipos de produto" tabIndex={0}><table className="data-table cat-table cat-terms"><caption className="sr-only">Tipos de produto</caption>
    <thead><tr><th scope="col">Tipo de produto</th><th scope="col">Quem abastece</th><th scope="col" className="numeric">Produtos</th><th scope="col">Situação</th><th scope="col"><span className="sr-only">Ação</span></th></tr></thead>
    <tbody>{rows.map(t => <tr key={t.id}><th scope="row" className="cat-name">{t.name}</th><td data-label="Quem abastece">{t.warehouse ? 'Almoxarifado' : 'CAF'}</td>
      <td data-label="Produtos" className="numeric">{count(t.products)}</td><td data-label="Situação" className={t.active ? undefined : 'cat-none'}>{t.active ? 'Ativo' : 'Desativado'}</td>
      <td className="cat-go"><Button variant="ghost" size="sm" onClick={() => open(t.id)}>{editable ? 'Editar' : 'Consultar'}<span className="sr-only"> {t.name}</span></Button></td></tr>)}</tbody></table></div>
}

function Species({ rows, groups, editable, open }: { rows: CatalogTerms['species']; groups: CatalogTerms['groups']; editable: boolean; open: (id: number) => void }) {
  return <div className="cat-groups">{[...groups, { id: null, name: 'Outras' }].map(g => {
    const items = rows.filter(s => s.groupId === g.id)
    return items.length > 0 && <section key={g.id ?? 'outras'} aria-label={g.name}><header><h3>{g.name}</h3><span>{plural(items.length, 'espécie', 'espécies')}</span></header>
      <ul>{items.map(s => <li key={s.id}><span className="cat-term-name">{s.name}<small>{products(s.products)}{!s.active && ' · Desativada'}</small></span>
        <span className={s.inReplenishment ? 'cat-hint' : 'cat-out'}>{s.inReplenishment ? 'Na Reposição' : 'Fora da Reposição'}</span>
        <Button variant="ghost" size="sm" onClick={() => open(s.id)}>{editable ? 'Editar' : 'Consultar'}<span className="sr-only"> {s.name}</span></Button></li>)}</ul></section>
  })}</div>
}

function Groups({ terms, visible, open, reload }: { terms: CatalogTerms; visible: CatalogTerms['groups']; open: (id: number) => void; reload: () => Promise<void> }) {
  const { notify } = useNotifications()
  const [busy, setBusy] = useState(false)
  async function move(index: number, by: number) {
    const ids = terms.groups.map(g => g.id);
    [ids[index], ids[index + by]] = [ids[index + by], ids[index]]
    setBusy(true)
    try { await orderGroups(ids); await reload() }
    catch (error) { notify(failure(error, 'A ordem não foi salva. Tenta de novo.'), 'error'); await reload() }
    finally { setBusy(false) }
  }
  return <ol className="cat-order" aria-label="Grupos de espécies" aria-busy={busy || undefined}>{visible.map(g => {
    const index = terms.groups.indexOf(g)
    return <li key={g.id}><span className="cat-term-name">{g.name}<small>{plural(terms.species.filter(s => s.groupId === g.id).length, 'espécie', 'espécies')}</small></span>
      {terms.termsEditable && <><Button variant="ghost" size="icon" aria-label={`Subir ${g.name}`} disabled={!index} onClick={() => !busy && void move(index, -1)}><ArrowUp aria-hidden="true" /></Button>
        <Button variant="ghost" size="icon" aria-label={`Descer ${g.name}`} disabled={index === terms.groups.length - 1} onClick={() => !busy && void move(index, 1)}><ArrowDown aria-hidden="true" /></Button></>}
      <Button variant="ghost" size="sm" onClick={() => open(g.id)}>{terms.termsEditable ? 'Editar' : 'Consultar'}<span className="sr-only"> {g.name}</span></Button></li>
  })}</ol>
}

/** Classificação: tipos, espécies e grupos. A lista aberta fica em `?lista=`. Tipo novo define quem vê o produto: só o administrador cria. */
export default function TermsTab({ admin }: { admin: boolean }) {
  const { value: terms, error, retry, reload } = useReload(loadTerms)
  const [params, setParams] = useSearchParams()
  const kind = lists.find(l => l.value === params.get('lista'))?.value ?? 'tipos'
  const [query, setQuery] = useState('')
  const [dialog, setDialog] = useState<{ id: number | null }>()
  const { notify } = useNotifications()
  if (!terms) return error ? <SectionPanel title="Classificação"><div className="cat-empty" role="alert"><p>A classificação não carregou. {error}</p><Button variant="outline" onClick={retry}>Tentar de novo</Button></div></SectionPanel>
    : <SettingsLoading kind="catalog" />
  const { one } = termNames[kind]
  const open = (id: number | null) => setDialog({ id })
  const found = <T extends { name: string }>(rows: T[]) => rows.filter(r => matches(query, r.name))
  const total = kind === 'tipos' ? found(terms.types).length : kind === 'especies' ? found(terms.species).length : found(terms.groups).length
  return <><SectionPanel title="Classificação" description="Tipos dizem quem abastece. Espécies descrevem o produto."
    action={terms.termsEditable && (admin || kind !== 'tipos') && <Button onClick={() => open(null)}><Plus aria-hidden="true" />Criar {one}</Button>}>
    <div className="cat-toolbar"><SegmentedChoice legend="Lista" hideLegend value={kind} options={lists} onChange={next => {
      setQuery('')
      setParams(current => { const to = new URLSearchParams(current); if (next === 'tipos') to.delete('lista'); else to.set('lista', next); return to }, { replace: true })
    }} />
      <SearchField label={`Buscar ${one}`} value={query} change={setQuery} /></div>
    {total === 0 ? query ? <Empty icon={Tags} title="Nada com esse nome">Tente outra palavra ou limpe a busca.</Empty> : <Empty icon={Tags} title={`Nenhum${kind === 'especies' ? 'a' : ''} ${one} ainda`}>Sem novidade, por enquanto.</Empty>
      : kind === 'tipos' ? <Types rows={found(terms.types)} editable={terms.termsEditable} open={open} />
      : kind === 'especies' ? <Species rows={found(terms.species)} groups={terms.groups} editable={terms.termsEditable} open={open} />
      : <Groups terms={terms} visible={found(terms.groups)} open={open} reload={reload} />}
    <p className="cat-total">{kind === 'grupos' ? 'A ordem daqui vale nos filtros e no cadastro do produto.' : 'Renomear atualiza todos os produtos de uma vez.'}</p>
  </SectionPanel>
  {dialog && <TermDialog key={kind + dialog.id} kind={kind} id={dialog.id} terms={terms} closed={() => setDialog(undefined)}
    saved={async (_, message) => { setDialog(undefined); notify(message); await reload() }} />}</>
}
