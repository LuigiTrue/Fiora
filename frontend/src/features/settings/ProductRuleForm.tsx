import { useState, type FormEvent } from 'react'
import { saveProductSettings, type Catalog, type Product } from '@/api/productSettings'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'

export function RuleForm({ product, catalog, saved, busy, setBusy }: {
  product: Product; catalog: Catalog; saved: () => Promise<void>; busy: boolean; setBusy: (busy: boolean) => void
}) {
  const rule = product.settings
  const [correct, setCorrect] = useState(rule.targetUnit !== null)
  const [source, setSource] = useState(rule.sourceUnit ?? product.unit)
  const [target, setTarget] = useState(rule.targetUnit ?? '')
  const [factor, setFactor] = useState(String(rule.factor))
  const [priceFactor, setPriceFactor] = useState(String(rule.priceFactor))
  const [useMinimum, setUseMinimum] = useState(rule.minimum !== null)
  const [minimum, setMinimum] = useState(rule.minimum?.toString() ?? '')
  const [site, setSite] = useState(rule.minimumLocationId?.toString() ?? '')
  const [defaultStock, setDefaultStock] = useState(rule.defaultStock ?? '')
  const [direct, setDirect] = useState(rule.directTo997 == null ? '' : rule.directTo997 ? 'direct' : 'transfer')
  const [message, setMessage] = useState('')
  async function submit(event: FormEvent) {
    event.preventDefault()
    setBusy(true)
    setMessage('')
    try {
      await saveProductSettings(product.id, { version: rule.version, defaultStock: defaultStock || null,
        catalogVersion: rule.catalogVersion, directTo997: direct === '' ? null : direct === 'direct', sourceUnit: correct ? source.trim() : null,
        targetUnit: correct ? target.trim() : null, factor: correct ? Number(factor) : 1,
        priceFactor: correct ? Number(priceFactor) : 1, minimum: useMinimum ? Number(minimum) : null, minimumLocationId: useMinimum && site ? Number(site) : null })
      await saved()
    } catch (error) { setMessage(error instanceof Error ? error.message : 'A regra do produto não foi salva. Tenta de novo em alguns segundos.') }
    finally { setBusy(false) }
  }
  return <form onSubmit={submit} className="cfg-form export-form">
    <fieldset disabled={busy || !catalog.editable}><legend>Reposição</legend>
      <div className="export-fields"><label className="cfg-field">Estoque padrão<select aria-label="Estoque padrão" value={defaultStock} required={direct === 'direct'}
        onChange={e => setDefaultStock(e.target.value)}><option value="">Sem vínculo</option>
        {rule.defaultStock && !['997','998','1059'].includes(rule.defaultStock) && <option value={rule.defaultStock}>{rule.defaultStock} · fora da reposição</option>}
        {['997','998','1059'].map(code => <option key={code} value={code} disabled={direct === 'direct' && code !== '997'}>{code}</option>)}</select></label>
        <label className="cfg-field">Forma de abastecimento<select aria-label="Forma de abastecimento" value={direct} onChange={e => {
          setDirect(e.target.value)
          if (e.target.value === 'direct') setDefaultStock('997')
        }}><option value="">Usar classificação do catálogo</option><option value="transfer">Reposição permitida</option>
          <option value="direct">Direto no 997 (inclui psicotrópicos)</option></select></label></div>
      <p className="cfg-meta">O consumo diário do produto pertence ao estoque padrão selecionado.</p>
    </fieldset>
    <fieldset disabled={busy || !catalog.editable}>
      <legend>Interpretação do espelho</legend>
      <label className="cfg-check"><input type="checkbox" checked={correct} onChange={e => setCorrect(e.target.checked)} />Corrigir a unidade na exportação</label>
      {correct && <><div className="export-fields">
        <label className="cfg-field">Unidade no PDF<Input value={source} required maxLength={100} onChange={e => setSource(e.target.value)} /></label>
        <label className="cfg-field">Unidade correta<Input placeholder="Ex. galão" value={target} required maxLength={100} onChange={e => setTarget(e.target.value)} /></label>
        <label className="cfg-field">Quantidade por unidade do PDF<Input type="number" required min="0.000001" max="1000000" step="0.000001" value={factor} onChange={e => setFactor(e.target.value)} /></label>
        <label className="cfg-field">Multiplicador do preço unitário<Input type="number" required min="0.000001" max="1000000" step="0.000001" value={priceFactor} onChange={e => setPriceFactor(e.target.value)} /></label>
      </div><p className="cfg-meta" aria-live="polite">{target && factor && source ? `1 ${source} no PDF equivale a ${factor} ${target} no estoque. Multiplique o preço por ${priceFactor || "…"} para valorar cada ${target}.` : 'Informe a equivalência usada para cada unidade do PDF.'}</p></>}
    </fieldset>
    <fieldset disabled={busy || !catalog.editable}><legend>Estoque mínimo</legend>
      <label className="cfg-check"><input type="checkbox" checked={useMinimum} onChange={e => setUseMinimum(e.target.checked)} />Acompanhar mínimo deste produto</label>
      {useMinimum && <div className="export-fields"><label className="cfg-field">Quantidade mínima ({correct ? target || 'unidade correta' : product.unit})<Input type="number" required min="0.001" step="0.001" value={minimum} onChange={e => setMinimum(e.target.value)} /></label>
        <label className="cfg-field">Aplicar ao estoque<select aria-label="Aplicar ao estoque" value={site} onChange={e => setSite(e.target.value)}><option value="">Todos os estoques (saldo total)</option>{catalog.locations.map(s => <option key={s.id} value={s.id}>{s.name} · {s.code}</option>)}</select></label></div>}
    </fieldset>
    <footer className="export-actions"><p className="cfg-meta">{catalog.editable ? 'A correção de unidade entra em vigor na próxima exportação do espelho PDF.' : 'Seu perfil tem acesso de consulta.'}</p>
      {catalog.editable && <Button type="submit" disabled={busy}>{busy ? 'Salvando…' : 'Salvar configuração'}</Button>}</footer>
    {message && <p role="alert">{message}</p>}
  </form>
}
