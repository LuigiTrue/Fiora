import { useState, type FormEvent } from 'react'
import { readLimits, saveLimits, type AlertLimits } from '@/api/stockAlerts'
import { useSession } from '@/auth/SessionProvider'
import { Button } from '@/components/ui/button'
import { Card, CardContent } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import { useServiceRead } from '@/lib/useServiceRead'
import { canEditOperations } from '@/modules'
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
  return <form className="cfg-form" onSubmit={submit}><fieldset disabled={!canEdit || state.busy}><legend>Limites da aba Atenção</legend>
    <div className="cfg-pair">
      <label className="cfg-field">Estoque alto: cobertura acima de (dias)
        <Input type="number" name="coverageDays" inputMode="numeric" min={1} max={3650} step={1} required autoComplete="off" value={coverage} onChange={e => setCoverage(e.target.value)} />
        <small>Produto sem consumo em 180 dias entra de qualquer jeito.</small></label>
      <label className="cfg-field">Preço: aumento real acima de (%)
        <Input type="number" name="priceIncrease" inputMode="decimal" min={0} max={1000} step={0.1} required autoComplete="off" value={price} onChange={e => setPrice(e.target.value)} />
        <small>Última compra contra a média de 12 meses corrigida pelo IPCA.</small></label>
    </div></fieldset>
    {state.error && <p role="alert">{state.error}</p>}
    <div className="cfg-actions">{state.message && <span role="status">{state.message}</span>}
      {canEdit ? <Button type="submit" disabled={state.busy}>{state.busy ? 'Salvando…' : 'Salvar limites'}</Button> : <span>Só quem edita o estoque muda os limites.</span>}</div>
  </form>
}

/** Limites configuráveis da Análise de estoque. Valem para todos os usuários. */
export default function AlertSettings() {
  const { user } = useSession()
  const { data, error, retry } = useServiceRead(readLimits)
  if (!data) return error ? <Card><CardContent className="grid gap-3"><p role="alert">Os limites não carregaram. {error}</p>
    <Button className="justify-self-start" variant="outline" onClick={retry}>Tentar de novo</Button></CardContent></Card> : <SettingsLoading kind="account" />
  return <Card><CardContent><LimitsForm limits={data} canEdit={canEditOperations(user?.roles ?? [])} /></CardContent></Card>
}
