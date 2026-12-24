import { useEffect, useRef, useState } from 'react'
import { Popover } from 'radix-ui'
import { ChevronDown, SlidersHorizontal, X } from 'lucide-react'
import type { CatalogTerms } from '@/api/productCatalog'
import { Button } from '@/components/ui/button'
import { StockSelect } from '@/features/stock/StockSelect'
import { catalogTags, criticalities, extraFilters, restocks, situations, supplyStock } from '@/lib/catalogFilters'
import { useSettled } from '@/lib/useReload'
import { SearchField } from './SettingsParts'
import { SpeciesPicker } from './CatalogParts'

type Stock = { code: string; name: string }
const choices = (map: Record<string, string>, all: string) => [{ value: '', label: all }, ...Object.entries(map).map(([value, label]) => ({ value, label }))]

function Select({ label, ...props }: Parameters<typeof StockSelect>[0]) {
  return <div className="cat-field"><span aria-hidden="true">{label}</span><StockSelect label={label} {...props} /></div>
}

/** Busca que espera a digitação parar e acompanha a limpeza feita por fora. */
function Search({ value, commit }: { value: string; commit: (value: string) => void }) {
  const [text, setText] = useState(value)
  const settled = useSettled(text.trim())
  const sent = useRef(value), latest = useRef(commit)
  useEffect(() => { latest.current = commit })
  useEffect(() => { if (value !== sent.current) { sent.current = value; setText(value) } }, [value])
  useEffect(() => { if (settled !== sent.current) { sent.current = settled; latest.current(settled) } }, [settled])
  return <div className="cat-field cat-field-search"><span aria-hidden="true">Buscar</span><SearchField label="Buscar por nome ou código" value={text} change={setText} /></div>
}

export function CatalogFilters({ terms, stocks, filters, apply, clear }: { terms: CatalogTerms; stocks: Stock[]; filters: URLSearchParams
  apply: (key: string, values: string[]) => void; clear: () => void }) {
  const [more, setMore] = useState(() => extraFilters.some(key => filters.has(key)))
  const value = (key: string) => filters.get(key) ?? ''
  const one = (key: string) => (next: string) => apply(key, next ? [next] : [])
  const species = filters.getAll('especie')
  const tags = catalogTags(filters, { ...terms, stocks })
  return <>
    <div className="cat-filters">
      <Search value={value('busca')} commit={one('busca')} />
      <Select label="Tipo" value={value('tipo')} onChange={one('tipo')} options={[{ value: '', label: 'Todos os tipos' }, ...terms.types.map(t => ({ value: String(t.id), label: t.name }))]} />
      <Select label="Situação" value={value('situacao')} onChange={one('situacao')} options={choices(situations, 'Todas as situações')} />
      <Button variant="outline" aria-expanded={more} aria-controls="cat-mais-filtros" onClick={() => setMore(!more)}><SlidersHorizontal aria-hidden="true" />{more ? 'Menos filtros' : 'Mais filtros'}</Button>
    </div>
    {more && <div className="cat-extra" id="cat-mais-filtros">
      <div className="cat-field"><span aria-hidden="true">Espécies</span><Popover.Root>
        <Popover.Trigger className="stk-select" aria-label="Espécies"><span>{species.length === 0 ? 'Todas as espécies' : species[0] === 'sem' ? 'Sem espécie' : species.length === 1 ? tags.find(t => t.key === 'especie')?.label : `${species.length} espécies`}</span><span><ChevronDown size={15} aria-hidden="true" /></span></Popover.Trigger>
        <Popover.Portal><Popover.Content className="cat-popover" align="start" sideOffset={6} collisionPadding={12} aria-label="Filtrar por espécie">
          <p className="cat-hint">No mesmo grupo, vale qualquer uma. Entre grupos, o produto precisa ter as duas.</p>
          <label className="cat-check"><input type="checkbox" checked={species[0] === 'sem'} onChange={e => apply('especie', e.target.checked ? ['sem'] : [])} /><span>Sem espécie</span></label>
          <SpeciesPicker all terms={terms} selected={species.filter(s => s !== 'sem').map(Number)} onChange={ids => apply('especie', ids.map(String))} />
        </Popover.Content></Popover.Portal></Popover.Root></div>
      <Select label="Criticidade" value={value('criticidade')} onChange={one('criticidade')} options={choices(criticalities, 'Todas as criticidades')} />
      <Select label="Forma de reposição" value={value('reposicao')} onChange={one('reposicao')} options={choices(restocks, 'Todas as formas')} />
      <Select label="Estoque vinculado" value={value('estoque')} onChange={one('estoque')} options={[{ value: '', label: 'Todos os estoques' }, { value: supplyStock, label: 'Reposição (997, 998 e 1059)' },
        ...stocks.map(s => ({ value: s.code, label: s.name === s.code ? s.code : `${s.code} · ${s.name}` }))]} />
    </div>}
    {tags.length > 0 && <div className="cat-tags">{tags.map(t =>
      <button type="button" key={t.key + t.value} aria-label={`Tirar filtro ${t.label}`} onClick={() => apply(t.key, filters.getAll(t.key).filter(v => v !== t.value))}>{t.label}<X size={13} aria-hidden="true" /></button>)}
      <Button variant="link" size="sm" onClick={clear}>Limpar filtros</Button></div>}
  </>
}
