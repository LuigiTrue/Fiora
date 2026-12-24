import { useEffect, useState } from 'react'
import { applyBulk, previewBulk, restockModes, type BulkAction, type BulkInput as BulkBody, type BulkResult, type CatalogTerms, type RestockMode } from '@/api/productCatalog'
import { Button } from '@/components/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogTitle } from '@/components/ui/dialog'
import { count, plural } from '@/lib/format'
import { failure, SelectField, SpeciesPicker } from './CatalogParts'

export const bulkActions: { value: BulkAction; label: string }[] = [
  { value: 'SetType', label: 'Definir tipo' }, { value: 'AddSpecies', label: 'Adicionar espécies' }, { value: 'RemoveSpecies', label: 'Remover espécies' },
  { value: 'SetRestock', label: 'Definir reposição' }, { value: 'Confirm', label: 'Confirmar sugestões' },
]
type BulkInput = BulkBody & { action: BulkAction }
const products = (n: number) => plural(n, 'produto', 'produtos')

/** O efeito em uma frase, e o que fica de fora em outra. */
function describe(input: BulkInput, r: BulkResult, terms: CatalogTerms) {
  const names = (input.species ?? []).map(id => terms.species.find(s => s.id === id)?.name).join(', ')
  const main = {
    SetType: () => `${products(r.changed)} ${r.changed === 1 ? 'passa' : 'passam'} a ser ${terms.types.find(t => t.id === input.typeId)?.name}.`,
    AddSpecies: () => `Adicionar ${names} a ${products(r.changed)}.`,
    RemoveSpecies: () => `Remover ${names} de ${products(r.changed)}.`,
    SetRestock: () => `${products(r.changed)} ${r.changed === 1 ? 'passa' : 'passam'} para ${restockModes.find(m => m.value === input.restock)?.label}.`,
    Confirm: () => `Gravar a sugestão de ${products(r.changed)}.`,
  }[input.action]()
  const rest = [
    r.same > 0 && (input.action === 'Confirm' ? `${count(r.same)} já ${r.same === 1 ? 'tem' : 'têm'} tipo gravado.` : input.action === 'RemoveSpecies' ? `${count(r.same)} não ${r.same === 1 ? 'tem' : 'têm'}.` : `${count(r.same)} já ${r.same === 1 ? 'está' : 'estão'} assim.`),
    r.noType > 0 && `${products(r.noType)} sem tipo ${r.noType === 1 ? 'fica' : 'ficam'} de fora: defina o tipo antes.`,
    r.confirmed > 0 && (input.action === 'AddSpecies' || input.action === 'RemoveSpecies') && `Em ${count(r.confirmed)}, o tipo sugerido também será gravado.`,
    r.confirmed > 0 && input.action === 'SetType' && 'As espécies sugeridas são gravadas junto.',
  ].filter(Boolean).join(' ')
  return { main: r.changed ? main : 'Nenhum produto muda.', rest }
}

/** Mudança em vários produtos: escolher, ver o efeito calculado pelo servidor e só então aplicar. */
export function CatalogBulk({ action, itemIds, terms, closed, applied }: { action: BulkAction; itemIds: number[]; terms: CatalogTerms; closed: () => void
  applied: (result: BulkResult) => void }) {
  const [type, setType] = useState('')
  const [species, setSpecies] = useState<number[]>([])
  const [restock, setRestock] = useState<RestockMode | ''>('')
  const [state, setState] = useState<{ key?: string; result?: BulkResult; error?: string }>({})
  const [busy, setBusy] = useState(false)
  const input: BulkInput | null = action === 'Confirm' ? { itemIds, action } : action === 'SetType' ? type ? { itemIds, action, typeId: Number(type) } : null
    : action === 'SetRestock' ? restock ? { itemIds, action, restock } : null : species.length ? { itemIds, action, species } : null
  const key = input && JSON.stringify(input)
  useEffect(() => {
    if (!key) return
    const controller = new AbortController()
    previewBulk(JSON.parse(key), controller.signal).then(result => setState({ key, result }))
      .catch(error => { if (!controller.signal.aborted) setState({ key, error: failure(error, 'O efeito não foi calculado. Tenta de novo.') }) })
    return () => controller.abort()
  }, [key])
  const ready = key != null && state.key === key ? state : undefined
  const effect = input && ready?.result && describe(input, ready.result, terms)
  async function apply() {
    if (!input) return
    setBusy(true)
    try { applied(await applyBulk(input)) }
    catch (error) { setState({ key: key ?? undefined, result: ready?.result, error: failure(error, 'A mudança não foi salva. Tenta de novo em alguns segundos.') }); setBusy(false) }
  }
  return <Dialog open onOpenChange={open => { if (!open && !busy) closed() }}><DialogContent className="cat-dialog">
    <DialogTitle>{bulkActions.find(a => a.value === action)?.label}</DialogTitle>
    <DialogDescription>{plural(itemIds.length, 'produto selecionado', 'produtos selecionados')}. Confira o efeito antes de aplicar.</DialogDescription>
    {action === 'SetType' && <SelectField label="Novo tipo" value={type} onChange={setType} disabled={busy} options={[{ value: '', label: 'Escolha o tipo' }, ...terms.types.filter(t => t.active).map(t => ({ value: String(t.id), label: t.name }))]} />}
    {action === 'SetRestock' && <SelectField label="Nova forma de reposição" value={restock} onChange={v => setRestock(v as RestockMode | '')} disabled={busy}
      options={[{ value: '', label: 'Escolha a forma' }, ...restockModes.map(m => ({ value: m.value, label: m.label }))]}
      hint={<>{restockModes.find(m => m.value === restock)?.hint} A tabela de Críticos ainda não usa esta escolha.</>} />}
    {(action === 'AddSpecies' || action === 'RemoveSpecies') && <SpeciesPicker terms={terms} selected={species} onChange={setSpecies} disabled={busy} all={action === 'RemoveSpecies'} />}
    <div className="cat-effect" role="status" data-empty={!input || undefined}>{!input ? 'Escolha acima para ver o efeito.' : effect ? <><strong>{effect.main}</strong>{effect.rest && <p>{effect.rest}</p>}{!!ready?.result?.changed && <p>Dá para desfazer logo depois.</p>}</>
      : ready?.error ? null : 'Contando produto por produto…'}</div>
    {ready?.error && <p role="alert" className="cat-error">{ready.error}</p>}
    <DialogFooter><Button variant="outline" onClick={closed} disabled={busy}>Cancelar</Button>
      <Button onClick={apply} disabled={busy || !ready?.result?.changed}>{busy ? 'Aplicando…' : 'Aplicar mudança'}</Button></DialogFooter>
  </DialogContent></Dialog>
}
