import { useCallback, useState, type FormEvent } from 'react'
import { loadProductPrices, saveProductPrice, type PriceMonth, type Product } from '@/api/productSettings'
import { useNotifications } from '@/components/layout/Notifications'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { Skeleton } from '@/components/ui/skeleton'
import { monthLabel, priceOrigin } from '@/features/stock/priceSource'
import { brl, qty } from '@/features/stock/presentation'
import { useServiceRead } from '@/lib/useServiceRead'

function Weighting({ row }: { row: PriceMonth }) {
  if (row.source !== 'StockEntries' || row.received == null) return null
  return <p className="cfg-meta">{row.opening == null
    ? `Média das notas: ${qty(row.received)} recebidos. Sem fotografia do estoque no início do mês, o saldo anterior não entrou na conta.`
    : row.previousPrice == null
      ? `Média das notas: ${qty(row.received)} recebidos, sem saldo anterior com valor.`
      : `Ponderado: ${qty(row.opening)} em estoque a ${brl(row.previousPrice)} + ${qty(row.received)} recebidos com nota.`}</p>
}

export function PriceForm({ product, editable }: { product: Product; editable: boolean }) {
  const read = useCallback((signal: AbortSignal) => loadProductPrices(product.id, signal), [product.id])
  const { data, error, retry } = useServiceRead(read)
  const { notify } = useNotifications()
  const [selected, setSelected] = useState<string>()
  const [draft, setDraft] = useState<{ month: string; value: string }>()
  const [busy, setBusy] = useState(false)
  const [message, setMessage] = useState('')
  if (error) return <section className="cfg-form" aria-labelledby={'preco-' + product.id}>
    <h3 id={'preco-' + product.id} className="cfg-legend">Valor unitário</h3>
    <p role="alert">Os valores do produto não carregaram. {error}</p>
    <Button type="button" variant="outline" onClick={retry}>Tentar novamente</Button></section>
  if (!data) return <div className="cfg-form" role="status"><span className="sr-only">Buscando os valores do produto…</span>
    <div aria-hidden="true" className="cfg-price-loading"><Skeleton className="cfg-sk-heading" /><Skeleton /><Skeleton /></div></div>

  const month = selected ?? data.months[0].month
  const row = data.months.find(m => m.month === month) ?? data.months[0]
  const value = draft?.month === month ? draft.value : row.manual?.toString() ?? ''
  const unit = data.millilitersPerPackage ? `embalagem de ${qty(data.millilitersPerPackage)} mL` : data.unit
  async function save(unitPrice: number | null) {
    setBusy(true)
    setMessage('')
    try {
      await saveProductPrice(product.id, month, unitPrice)
      notify(unitPrice == null ? `Valor manual de ${monthLabel(month)} removido. Vale de novo a regra automática.` : `Valor de ${monthLabel(month)} salvo.`)
      setDraft(undefined)
      retry()
    } catch (failure) { setMessage(failure instanceof Error ? failure.message : 'O valor não foi salvo. Tenta de novo em alguns segundos.') }
    finally { setBusy(false) }
  }
  function submit(event: FormEvent) {
    event.preventDefault()
    void save(Number(value))
  }
  return <form className="cfg-form cfg-price" onSubmit={submit}>
    <fieldset disabled={busy}><legend>Valor unitário</legend>
      <div className="export-fields cfg-price-fields">
        <label className="cfg-field">Competência<select aria-label="Competência do valor" value={month} onChange={e => { setSelected(e.target.value); setMessage('') }}>
          {data.months.map(m => <option key={m.month} value={m.month}>{monthLabel(m.month)}{m.manual != null ? ' · manual' : ''}</option>)}</select></label>
        <label className="cfg-field">Valor manual (R$ por {unit})<Input type="number" inputMode="decimal" required disabled={!editable} min="0.000001" max="999999999999" step="0.000001"
          value={value} onChange={e => setDraft({ month, value: e.target.value })} /></label>
      </div>
      <div aria-live="polite">
        <p className="cfg-price-current"><strong>{brl(row.price)}</strong> <span className="cfg-meta">{priceOrigin(row.source, row.origin, month)}</span></p>
        <Weighting row={row} />
        {row.manual != null && row.manualBy && <p className="cfg-meta">Informado por {row.manualBy}{row.manualAt ? ' em ' + new Date(row.manualAt).toLocaleDateString('pt-BR') : ''}.</p>}
      </div>
    </fieldset>
    <ol className="cfg-price-history" tabIndex={0} aria-label="Valor vigente nos últimos 12 meses">
      {data.months.map(m => <li key={m.month} aria-current={m.month === month ? 'true' : undefined}>
        <span>{monthLabel(m.month)}</span><strong>{brl(m.price)}</strong><small>{priceOrigin(m.source, m.origin, m.month)}</small></li>)}
    </ol>
    <footer className="export-actions"><p className="cfg-meta">{editable
      ? 'O valor manual vale para a competência e para os meses seguintes sem outro valor. Ordem: manual, relatório financeiro, entradas, mês anterior.'
      : 'Seu perfil tem acesso de consulta.'}</p>
      {editable && <span className="cfg-price-actions">
        {row.manual != null && <Button type="button" variant="outline" disabled={busy} onClick={() => void save(null)}>Remover valor manual</Button>}
        <Button type="submit" disabled={busy || value === ''}>{busy ? 'Salvando…' : 'Salvar valor'}</Button></span>}</footer>
    {message && <p role="alert">{message}</p>}
  </form>
}
