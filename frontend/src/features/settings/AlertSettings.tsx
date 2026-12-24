import { useState, type FormEvent } from 'react'
import { readLimits, saveLimits, type AlertLimits } from '@/api/stockAlerts'
import { useSession } from '@/auth/SessionProvider'
import { SectionPanel } from '@/components/fiora/shared'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { useServiceRead } from '@/lib/useServiceRead'
import { can } from '@/modules'
import { SettingsLoading } from './SettingsLoading'

function LimitsForm({ limits, canEdit }: { limits: AlertLimits; canEdit: boolean }) {
  const [coverage, setCoverage] = useState(String(limits.coverageDays))
  const [price, setPrice] = useState(String(limits.priceIncrease))
  const [state, setState] = useState({ busy: false, message: '', error: '' })
  async function submit(event: FormEvent) {
    event.preventDefault()
    setState({ busy: true, message: '', error: '' })
    try {
      await saveLimits({ coverageDays: Number(coverage), priceIncrease: Number(price) })
      setState({ busy: false, message: 'Limites salvos. A aba Atenção já usa os novos.', error: '' })
    } catch (error) { setState({ busy: false, message: '', error: error instanceof Error ? error.message : 'Os limites não foram salvos. Confere a conexão e tenta de novo.' }) }
  }
  return <form onSubmit={submit}><fieldset className="cat-alerts" disabled={!canEdit || state.busy}><legend className="sr-only">Limites dos alertas</legend>
    <div><p className="eyebrow">ESTOQUE ALTO</p><h3>Cobertura acima do limite</h3>
      <div className="cat-field"><label htmlFor="cfg-coverage">Estoque alto: cobertura acima de (dias)</label>
        <Input id="cfg-coverage" type="number" name="coverageDays" inputMode="numeric" min={1} max={3650} step={1} required autoComplete="off" value={coverage} onChange={e => setCoverage(e.target.value)} />
        <p className="cat-hint">Produto sem consumo em 180 dias entra de qualquer jeito.</p></div></div>
    <div><p className="eyebrow">AUMENTO DE PREÇO</p><h3>Variação acima do limite</h3>
      <div className="cat-field"><label htmlFor="cfg-price">Preço: aumento real acima de (%)</label>
        <Input id="cfg-price" type="number" name="priceIncrease" inputMode="decimal" min={0} max={1000} step={0.1} required autoComplete="off" value={price} onChange={e => setPrice(e.target.value)} />
        <p className="cat-hint">Última compra contra a média de 12 meses, já descontada a inflação (IPCA).</p></div></div></fieldset>
    {state.error && <p role="alert" className="cat-error cat-inset">{state.error}</p>}
    <div className="cat-actions"><span role="status" className="cat-hint">{state.message || (canEdit ? 'Valem para todo o Fiora.' : '')}</span>
      {canEdit ? <Button type="submit" disabled={state.busy}>{state.busy ? 'Salvando…' : 'Salvar limites'}</Button> : <span className="cat-hint">Só muda os limites quem altera cadastros e tem todos os estoques e tipos liberados.</span>}</div>
  </form>
}

/** Limites configuráveis da Análise de estoque. Valem para todos os usuários. */
export default function AlertSettings() {
  const { user } = useSession()
  const { data, error, retry } = useServiceRead(readLimits)
  if (!data && !error) return <SettingsLoading kind="account" />
  return <SectionPanel title="Alertas" description="Limites da aba Atenção, iguais para todos os produtos.">{data ? <LimitsForm limits={data} canEdit={can(user, 'CatalogEdit') && user!.complete} />
    : <div className="cat-empty" role="alert"><p>Os limites não carregaram. {error}</p><Button variant="outline" onClick={retry}>Tentar de novo</Button></div>}</SectionPanel>
}
