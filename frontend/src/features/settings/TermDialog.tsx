import { useCallback, useState, type FormEvent } from 'react'
import { Link } from 'react-router-dom'
import { applyBulk, loadCatalog, removeTerm, saveTerm, type CatalogTerms, type TermKind } from '@/api/productCatalog'
import { step } from '@/api/productSettings'
import { Button } from '@/components/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogTitle } from '@/components/ui/dialog'
import { Input } from '@/components/ui/input'
import { similarTerm } from '@/lib/catalogFilters'
import { plural } from '@/lib/format'
import { useReload, useSettled } from '@/lib/useReload'
import { failure, SelectField } from './CatalogParts'
import { More } from './SettingsParts'

export const termNames: Record<TermKind, { one: string; label: string }> = {
  tipos: { one: 'tipo', label: 'Nome do tipo' }, especies: { one: 'espécie', label: 'Nome da espécie' }, grupos: { one: 'grupo', label: 'Nome do grupo' },
}
type Marks = Record<number, boolean>

/** Produtos da espécie; com busca, qualquer produto do catálogo. As marcas valem ao salvar. */
function SpeciesProducts({ id, name, editable, adding, marks, setMarks }: { id: number; name: string; editable: boolean; adding: boolean; marks: Marks; setMarks: (marks: Marks) => void }) {
  const [text, setText] = useState('')
  const [limit, setLimit] = useState(step)
  const search = useSettled(text.trim())
  const query = search ? new URLSearchParams({ busca: search }).toString() : `especie=${id}`
  const read = useCallback((signal: AbortSignal) => loadCatalog(query, limit, signal), [query, limit])
  const { value: page, error, loading, retry } = useReload(read)
  return <section className="cat-linked" aria-labelledby="cat-linked-title"><h3 id="cat-linked-title">Classificar pela espécie</h3>
    <p className="cat-hint">{editable ? `Busque qualquer produto e marque os que são ${name}. Sem busca, aparecem os que já são.` : 'Produtos que usam esta espécie.'}</p>
    <Input type="search" aria-label="Buscar produto por nome ou código" placeholder="Buscar produto por nome ou código" autoComplete="off" value={text} onChange={e => { setText(e.target.value); setLimit(step) }} />
    {error && <p role="alert" className="cat-error">Os produtos não carregaram. {error} <button type="button" className="cfg-text-button" onClick={retry}>Tentar de novo</button></p>}
    {!page ? !error && <p className="cat-hint" role="status">Contando cada caixinha…</p> : <div className="cat-linked-list" aria-busy={loading || undefined}>
      {page.products.map(p => { const has = p.species.includes(id); return <label className="cat-check" key={p.itemId}>
        {editable && <input type="checkbox" checked={marks[p.itemId] ?? has} disabled={p.typeId == null || (!adding && !has)}
          onChange={e => { const { [p.itemId]: _, ...rest } = marks; setMarks(e.target.checked === has ? rest : { ...rest, [p.itemId]: e.target.checked }) }} />}
        <span>{p.name}<small>{p.code}{p.typeId == null && ' · Sem tipo: defina o tipo antes'}</small></span></label> })}
      {!page.total && <p className="cat-hint">{search ? 'Nenhum produto com esse nome ou código.' : 'Nenhum produto com esta espécie ainda.'}</p>}
      <More shown={page.products.length} total={page.total} limit={limit} busy={loading} more={setLimit} /></div>}
  </section>
}

/** Cria, altera, desativa ou exclui um tipo, uma espécie ou um grupo. `existing` recebe o cadastro que já existia com nome parecido. */
export function TermDialog({ kind, id, terms, closed, saved, existing }: { kind: TermKind; id: number | null; terms: CatalogTerms; closed: () => void
  saved: (id: number | null, message: string) => void | Promise<void>; existing?: (id: number) => void }) {
  const { one, label } = termNames[kind]
  const editable = terms.termsEditable
  const type = kind === 'tipos' ? terms.types.find(t => t.id === id) : undefined
  const species = kind === 'especies' ? terms.species.find(s => s.id === id) : undefined
  const list: { id: number; name: string }[] = kind === 'tipos' ? terms.types : kind === 'especies' ? terms.species : terms.groups
  const current = list.find(t => t.id === id)
  const system = type?.system || species?.system || false
  const uses = kind === 'grupos' ? terms.species.filter(s => s.groupId === id).length : (type ?? species)?.products ?? 0
  const usesLabel = kind === 'grupos' ? plural(uses, 'espécie', 'espécies') : plural(uses, 'produto', 'produtos')
  const [name, setName] = useState(current?.name ?? '')
  const [warehouse, setWarehouse] = useState(type?.warehouse ?? false)
  const [group, setGroup] = useState(String(species?.groupId ?? ''))
  const [inReplenishment, setInReplenishment] = useState(species?.inReplenishment ?? true)
  const [active, setActive] = useState((type ?? species)?.active ?? true)
  const [marks, setMarks] = useState<Marks>({})
  const [keep, setKeep] = useState(false)
  const [removing, setRemoving] = useState(false)
  const [state, setState] = useState({ busy: false, error: '' })
  const similar = name.trim() && name.trim() !== current?.name ? similarTerm(name, list.filter(t => t.id !== id)) : undefined
  const added = Object.keys(marks).filter(key => marks[Number(key)]).map(Number), dropped = Object.keys(marks).filter(key => !marks[Number(key)]).map(Number)
  const blocked = system ? 'O Fiora sugere com este cadastro: não dá para excluir.' : uses > 0 ? kind === 'grupos' ? 'Mova as espécies antes de excluir.' : 'Em uso: desative em vez de excluir.' : ''

  async function run(action: () => Promise<void>, fallback: string) {
    setState({ busy: true, error: '' })
    try { await action() } catch (error) { setState({ busy: false, error: failure(error, fallback) }) }
  }
  function submit(event: FormEvent) {
    event.preventDefault()
    // O diálogo abre de dentro do formulário do produto: o envio não pode subir até ele.
    event.stopPropagation()
    if (similar?.same) return setState({ busy: false, error: `Já existe ${similar.term.name}. Use o cadastro que já está lá.` })
    if (similar && !keep) return setState({ busy: false, error: 'Há um nome parecido. Use o que existe ou marque que quer manter o novo.' })
    void run(async () => {
      const next = await saveTerm(kind, id, kind === 'tipos' ? { name, warehouse, active } : kind === 'especies' ? { name, groupId: group ? Number(group) : null, inReplenishment, active } : { name })
      if (added.length) await applyBulk({ itemIds: added, action: 'AddSpecies', species: [next] })
      if (dropped.length) await applyBulk({ itemIds: dropped, action: 'RemoveSpecies', species: [next] })
      await saved(next, `${one[0].toUpperCase() + one.slice(1)} ${id == null ? kind === 'especies' ? 'criada' : 'criado' : kind === 'especies' ? 'salva' : 'salvo'}: ${name.trim()}.`)
    }, `O cadastro não foi salvo. Tenta de novo em alguns segundos.`)
  }
  const { busy, error } = state
  return <Dialog open onOpenChange={open => { if (!open && !busy) closed() }}><DialogContent className="cat-dialog cat-term" data-wide={species ? true : undefined}>
    {removing ? <><DialogTitle>Excluir {current?.name}?</DialogTitle><DialogDescription>{kind === 'grupos' ? 'Nenhuma espécie está neste grupo.' : 'Nenhum produto usa este cadastro.'} A exclusão não pode ser desfeita.</DialogDescription>
      {error && <p role="alert" className="cat-error">{error}</p>}
      <DialogFooter><Button variant="outline" disabled={busy} onClick={() => setRemoving(false)}>Manter {one}</Button>
        <Button variant="destructive" disabled={busy} onClick={() => id != null && void run(async () => { await removeTerm(kind, id); await saved(null, `${current?.name} foi excluíd${kind === 'especies' ? 'a' : 'o'}.`) }, 'O cadastro não foi excluído. Tenta de novo.')}>{busy ? 'Excluindo…' : `Excluir ${one}`}</Button></DialogFooter></>
    : <form onSubmit={submit}>
      <DialogTitle>{id == null ? 'Criar' : editable ? 'Editar' : 'Consultar'} {one}</DialogTitle>
      <DialogDescription>{id != null ? kind === 'grupos' ? `${usesLabel} neste grupo.` : `${usesLabel} com ${kind === 'especies' ? 'esta espécie' : 'este tipo'}.`
        : kind === 'tipos' ? 'O tipo diz quem abastece o produto. Cada produto tem um só.' : kind === 'especies' ? 'A espécie descreve o produto. Um produto pode ter várias.' : 'O grupo só organiza a lista de espécies.'}</DialogDescription>
      <fieldset className="cat-form" disabled={!editable || busy}><legend className="sr-only">Cadastro</legend>
        <div className="cat-field"><label htmlFor="cat-term-name">{label}</label><Input id="cat-term-name" required maxLength={80} autoComplete="off" value={name} onChange={e => { setName(e.target.value); setKeep(false); setState({ busy: false, error: '' }) }} /></div>
        {similar && <div className="cat-note"><p>Já existe <strong>{similar.term.name}</strong>. Usar esse?</p>
          {existing && <Button type="button" variant="outline" size="sm" onClick={() => existing(similar.term.id)}>Usar {similar.term.name}</Button>}
          {!similar.same && <label className="cat-check"><input type="checkbox" checked={keep} onChange={e => setKeep(e.target.checked)} /><span>Manter o novo nome mesmo assim</span></label>}</div>}
        {current && name.trim() !== current.name && uses > 0 && !similar && <p className="cat-note">Renomear atualiza {usesLabel}.</p>}
        <div className="cat-pair">
          {kind === 'tipos' && <SelectField label="Quem abastece" value={warehouse ? 'almoxarifado' : 'caf'} disabled={system} onChange={v => setWarehouse(v === 'almoxarifado')} options={[{ value: 'caf', label: 'CAF' }, { value: 'almoxarifado', label: 'Almoxarifado' }]}
            hint={type && warehouse !== type.warehouse && uses > 0 ? `Os pedidos de ${usesLabel} passam a ir para ${warehouse ? 'o Almoxarifado' : 'a CAF'}.` : undefined} />}
          {kind === 'especies' && <SelectField label="Grupo" value={group} onChange={setGroup} options={[{ value: '', label: 'Outras (sem grupo)' }, ...terms.groups.map(g => ({ value: String(g.id), label: g.name }))]} />}
          {kind !== 'grupos' && id != null && <SelectField label="Situação" value={active ? 'ativo' : 'desativado'} disabled={system} onChange={v => setActive(v === 'ativo')}
            options={[{ value: 'ativo', label: kind === 'especies' ? 'Ativa' : 'Ativo' }, { value: 'desativado', label: kind === 'especies' ? 'Desativada' : 'Desativado' }]}
            hint={active ? undefined : 'Fica nos produtos atuais, mas não aparece para novos.'} />}
        </div>
        {system && <p className="cat-hint">O Fiora usa este cadastro nas sugestões: {kind === 'tipos' ? 'só o nome pode mudar.' : 'dá para mudar nome, grupo e reposição.'}</p>}
        {kind === 'especies' && <><label className="cat-check"><input type="checkbox" checked={inReplenishment} onChange={e => setInReplenishment(e.target.checked)} /><span>Entra na Reposição
          <small>{inReplenishment ? 'Os produtos seguem as regras normais.' : 'O produto sai da Reposição, mesmo que tenha outras espécies.'}</small></span></label>
          {species && inReplenishment !== species.inReplenishment && uses > 0 && <p className="cat-note">{inReplenishment ? 'Podem voltar para' : 'Saem de'} Reposição: {usesLabel}.</p>}</>}
      </fieldset>
      {species && <SpeciesProducts id={species.id} name={species.name} editable={editable} adding={species.active && active} marks={marks} setMarks={setMarks} />}
      {(added.length > 0 || dropped.length > 0) && <p className="cat-note" role="status">Ao salvar: {[added.length > 0 && `${plural(added.length, 'produto ganha', 'produtos ganham')} a espécie`, dropped.length > 0 && `${plural(dropped.length, 'produto perde', 'produtos perdem')} a espécie`].filter(Boolean).join(' e ')}.</p>}
      {error && <p role="alert" className="cat-error">{error}</p>}
      <DialogFooter>{editable && id != null && <div className="cat-delete"><Button type="button" variant="ghost" size="sm" disabled={busy || !!blocked} onClick={() => setRemoving(true)}>Excluir {one}</Button>{blocked && <small>{blocked}</small>}</div>}
        {kind !== 'grupos' && id != null && uses > 0 && <Button asChild variant="link" size="sm"><Link to={kind === 'tipos' ? `/Configuracoes?tipo=${id}` : `/Configuracoes?especie=${id}`} onClick={closed}>Ver na lista</Link></Button>}
        <Button type="button" variant="outline" disabled={busy} onClick={closed}>{editable ? 'Cancelar' : 'Fechar'}</Button>
        {editable && <Button type="submit" disabled={busy}>{busy ? 'Salvando…' : `Salvar ${one}`}</Button>}</DialogFooter>
    </form>}
  </DialogContent></Dialog>
}
