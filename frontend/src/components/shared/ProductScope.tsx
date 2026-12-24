import { useMemo, useRef, useState, type ReactNode } from 'react'
import { useSearchParams } from 'react-router-dom'
import { Popover } from 'radix-ui'
import { ChevronDown, X } from 'lucide-react'
import { readProductClasses, type ProductClasses } from '@/api/productClasses'
import { Button } from '@/components/ui/button'
import { Skeleton } from '@/components/ui/skeleton'
import { SpeciesPicker } from '@/features/settings/CatalogParts'
import { StockSelect } from '@/features/stock/StockSelect'
import { plural } from '@/lib/format'
import { isScoped, none, readScope, scopeKey, scopeMatcher, scopeTags, writeScope, type Scope } from '@/lib/productScope'
import { ProductScopeContext, type ProductScopeState } from '@/lib/useProductScope'
import { useServiceRead } from '@/lib/useServiceRead'
import './product-scope.css'

const inactive: ProductScopeState = { active: false, key: '', label: '', has: () => true }

/** Os dois campos do filtro geral. Só oferecem os tipos e as espécies que algum produto da pessoa usa. */
export function ProductScopeBar({ classes, scope, change, note, idle = false }: {
  classes: ProductClasses | undefined; scope: Scope; change: (scope: Scope) => void; note?: ReactNode; idle?: boolean
}) {
  const { type, species } = scope
  const bar = useRef<HTMLDivElement>(null)
  /** O botão que tira o filtro some junto com ele: o foco volta para o primeiro campo. */
  const remove = (next: Scope) => { change(next); bar.current?.querySelector('button')?.focus() }
  const tags = scopeTags(scope, classes)
  const chosen = tags.filter(t => t.key === 'especie')
  const untyped = classes?.products.some(p => p.typeId == null)
  const types = [{ value: '', label: 'Todos os tipos' }, ...(classes?.types ?? []).map(t => ({ value: String(t.id), label: t.name })),
    ...(untyped ? [{ value: none, label: 'Sem tipo' }] : [])]
  // O valor do endereço que não está entre as opções continua à vista, para dar para trocar.
  if (type && !types.some(t => t.value === type)) types.push({ value: type, label: tags[0].label })
  const terms = useMemo(() => ({ groups: classes?.groups ?? [],
    species: (classes?.species ?? []).map(s => ({ ...s, groupId: s.groupId ?? null, active: true, inReplenishment: true, system: false, products: 0 })) }), [classes])
  return <div className="product-scope" ref={bar} role="group" aria-label="Filtro por tipo e espécie">
    <span className="product-scope-title" aria-hidden="true">Mostrar</span>
    <StockSelect label="Tipo" value={type} disabled={idle || !classes} onChange={next => change({ ...scope, type: next })} options={types} />
    <Popover.Root>
      <Popover.Trigger className="stk-select" disabled={idle || !classes} aria-label={'Espécies: ' + (chosen.map(t => t.label).join(', ') || 'todas')}>
        <span>{!chosen.length ? 'Todas as espécies' : chosen.length === 1 ? chosen[0].label : plural(chosen.length, 'espécie')}</span>
        <span><ChevronDown size={15} aria-hidden="true" /></span></Popover.Trigger>
      <Popover.Portal><Popover.Content className="cat-popover" align="start" sideOffset={6} collisionPadding={12} aria-label="Filtrar por espécie">
        <p className="cat-hint">No mesmo grupo, vale qualquer uma. Entre grupos, o produto precisa ter as duas.</p>
        <label className="cat-check"><input type="checkbox" checked={species[0] === none} onChange={e => change({ ...scope, species: e.target.checked ? [none] : [] })} /><span>Sem espécie</span></label>
        <SpeciesPicker all terms={terms} selected={species.filter(s => s !== none).map(Number)} onChange={ids => change({ ...scope, species: ids.map(String) })} />
      </Popover.Content></Popover.Portal>
    </Popover.Root>
    {chosen.length > 1 && !idle && chosen.map(tag => <button key={tag.value} type="button" className="product-scope-tag" aria-label={`Tirar a espécie ${tag.label}`}
      onClick={() => remove({ ...scope, species: species.filter(s => s !== tag.value) })}>{tag.label}<X size={13} aria-hidden="true" /></button>)}
    {isScoped(scope) && !idle && <Button variant="outline" size="sm" onClick={() => remove({ type: '', species: [] })}>Limpar tipo e espécie</Button>}
    {idle ? <p className="product-scope-note">Esta aba não lista produtos. O filtro volta a valer nas outras.</p>
      : isScoped(scope) && note && <p className="product-scope-note">{note}</p>}
  </div>
}

/**
 * Filtro geral por tipo e espécie de uma tela: a barra, no alto, e o filtro que as tabelas de dentro leem com `useScoped`.
 * O estado fica no endereço. Enquanto a classificação não chega, com filtro ligado, o conteúdo espera: lista inteira nunca
 * aparece como se fosse a filtrada. `idle` desliga o filtro na aba sem tabela de produtos, sem tirar a barra do lugar; `server` é para a tela
 * em que o servidor filtra; `note` diz o que continua com todos os produtos.
 */
export function ProductScope({ children, note, idle = false, server = false }: { children: ReactNode; note?: ReactNode; idle?: boolean; server?: boolean }) {
  const [params, setParams] = useSearchParams()
  const { data: classes, loading, error, retry } = useServiceRead(readProductClasses)
  const search = params.toString()
  const scope = useMemo(() => readScope(search), [search])
  const key = scopeKey(scope)
  const active = !idle && key !== ''
  const state = useMemo<ProductScopeState>(() => active && classes
    ? { active, key, label: 'Tipo e espécie: ' + scopeTags(scope, classes).map(t => t.label).join(', '), has: scopeMatcher(scope, classes) }
    : inactive, [active, key, scope, classes])
  // O endereço muda numa transição. A escolha aparece na hora, e a seguinte parte dela mesmo com a lista ainda atualizando.
  const [choice, setChoice] = useState({ search, scope })
  const shown = choice.search === search ? choice.scope : scope
  const change = (next: Scope) => {
    setChoice({ search, scope: next })
    setParams(previous => {
      const query = writeScope(new URLSearchParams(previous), next)
      query.delete('pagina')
      return query
    }, { replace: true })
  }
  const waiting = active && !classes && !server
  return <ProductScopeContext.Provider value={state}>
    {error ? <div className="product-scope" role="alert"><p>O filtro por tipo e espécie não carregou.{waiting && ' A lista só aparece com ele ou sem filtro.'}</p>
      <Button variant="outline" size="sm" onClick={retry}>Tentar de novo</Button>
      {active && <Button variant="outline" size="sm" onClick={() => change({ type: '', species: [] })}>Ver sem filtro</Button>}</div>
      : <ProductScopeBar classes={classes} scope={shown} change={change} note={note} idle={idle} />}
    {waiting ? loading && <div role="status" className="product-scope-loading"><span className="sr-only">Separando os produtos do filtro…</span>
      {[0, 1, 2, 3].map(i => <Skeleton key={i} />)}</div> : children}
  </ProductScopeContext.Provider>
}
