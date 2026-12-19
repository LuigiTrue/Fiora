import { useState } from 'react'
import { Button } from '@/components/ui/button'
import { Skeleton } from '@/components/ui/skeleton'
import { invoicePayment, saveInvoicePayment, type CardPayment } from '@/api/tracking'
import { problem } from './shared'

// Bloco "Dados para pagamento" da descrição do cartão. A leitura das informações complementares é só sugestão.
export function PaymentEditor({ id }: { id: number }) {
  const [data, setData] = useState<CardPayment>()
  const [text, setText] = useState('')
  const [state, setState] = useState<'idle' | 'loading' | 'saving'>('idle')
  const [message, setMessage] = useState('')
  const [error, setError] = useState('')

  async function load() {
    setState('loading')
    setError('')
    setMessage('')
    try {
      const value = await invoicePayment(id)
      setData(value)
      setText(value.current ?? value.suggested.block)
    } catch (e) { setError(problem(e)) } finally { setState('idle') }
  }

  async function save() {
    setState('saving')
    setError('')
    setMessage('')
    try {
      const value = await saveInvoicePayment(id, text)
      setData(value)
      setText(value.current ?? '')
      setMessage(value.current ? 'Dados gravados na descrição do cartão.' : 'Bloco removido da descrição do cartão.')
    } catch (e) { setError(problem(e)) } finally { setState('idle') }
  }

  const current = data?.current ?? ''
  const suggestion = data?.suggested.block ?? ''
  return <section className="grid gap-2" aria-labelledby={'payment-' + id}>
    <h3 id={'payment-' + id}>Dados para pagamento no cartão</h3>
    {!data ? <>
      <p className="text-muted-foreground">O Fiora procura banco, agência, conta e Pix nas informações complementares. Nem toda NF traz esses dados. Revise antes de gravar.</p>
      {state === 'loading' ? <Skeleton className="h-24 w-full" aria-label="Lendo a descrição do cartão" />
        : <Button variant="outline" size="sm" className="justify-self-start" onClick={() => void load()}>Revisar dados no cartão</Button>}
    </> : <>
      <label className="grid gap-1">Texto entre os marcadores do Fiora na descrição
        <textarea rows={5} maxLength={600} value={text} disabled={state !== 'idle'} onChange={e => { setText(e.target.value); setMessage('') }} />
      </label>
      {!current && !suggestion && <p className="text-muted-foreground">Nenhum dado bancário reconhecido nas informações complementares. Digite, se precisar.</p>}
      <div className="flex flex-wrap justify-end gap-2">
        {suggestion && text !== suggestion && <Button variant="ghost" size="sm" disabled={state !== 'idle'} onClick={() => setText(suggestion)}>Usar a sugestão da NF</Button>}
        <Button size="sm" disabled={state !== 'idle' || text.trim() === current.trim()} onClick={() => void save()}>
          {state === 'saving' ? 'Gravando…' : text.trim() ? 'Gravar no cartão' : 'Remover do cartão'}</Button>
      </div>
    </>}
    {error && <span role="alert">{error}</span>}
    {message && <span role="status">{message}</span>}
  </section>
}
