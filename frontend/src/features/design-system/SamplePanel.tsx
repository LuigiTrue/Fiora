import { useState, type FormEvent } from 'react'
import { RotateCcw } from 'lucide-react'
import { useLabReducedMotion } from './useLabReducedMotion'
import CountUp from '@/components/effects/CountUp'
import { MetricCard } from '@/components/shared/MetricCard'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'

const initialSamples = ['Amostra de referência', 'Amostra de contraste']
export function SamplePanel() {
  const [samples, setSamples] = useState(initialSamples)
  const [name, setName] = useState('')
  const [message, setMessage] = useState('')
  const [error, setError] = useState('')
  const [play, setPlay] = useState(0)
  const reducedMotion = useLabReducedMotion()

  function addSample(event: FormEvent) {
    event.preventDefault()
    const label = name.trim()
    if (!label) {
      setError('Digite um nome para a amostra.')
      return
    }
    setSamples(current => [...current, label])
    setName('')
    setError('')
    setMessage('Amostra adicionada à tabela.')
  }

  return (
    <section id="componentes" aria-labelledby="components-title" className="scroll-mt-6 border-t border-border pt-8">
      <h2 id="components-title" className="text-2xl font-semibold tracking-tight">Componentes em uso</h2>
      <div className="mt-6 grid gap-8 md:grid-cols-[minmax(0,1fr)_minmax(13rem,0.6fr)]">
        <div>
          <h3 className="mb-4 text-lg font-medium">Formulário</h3>
          <form onSubmit={addSample} noValidate>
            <label className="text-sm font-medium" htmlFor="sample-name">Nome da amostra</label>
            <Input className="mt-2" id="sample-name" value={name} required maxLength={60}
              placeholder="Ex. Amostra de leitura" aria-invalid={Boolean(error)}
              aria-describedby={error ? 'sample-error' : undefined}
              onChange={event => { setName(event.target.value); setError(''); setMessage('') }} />
            {error && <p id="sample-error" role="alert" className="mt-2 text-sm text-destructive">{error}</p>}
            <div className="mt-4 flex flex-wrap gap-2">
              <Button type="submit">Adicionar à tabela</Button>
              <Button type="button" variant="outline" disabled={!name}
                onClick={() => { setName(''); setError(''); setMessage('Campo limpo.') }}>Limpar</Button>
            </div>
            <p role="status" className="mt-2 min-h-5 text-sm text-muted-foreground">{message}</p>
          </form>
        </div>
        <div className="space-y-3">
          <MetricCard label="Amostras na tabela" value={samples.length}
            visualValue={play > 0 && !reducedMotion
              ? <CountUp key={play} to={samples.length} trigger="load" duration={0.4} />
              : undefined} />
          <Button type="button" variant="outline" disabled={reducedMotion} onClick={() => setPlay(n => n + 1)}>
            <RotateCcw aria-hidden="true" /> Testar animação
          </Button>
          {reducedMotion && <p className="text-sm text-muted-foreground">Movimento reduzido pelo sistema.</p>}
        </div>
      </div>
      <table className="mt-7 w-full table-fixed border-collapse text-left text-sm">
        <caption className="mb-3 text-left text-lg font-medium">Amostras da sessão</caption>
        <thead className="bg-muted text-muted-foreground">
          <tr><th scope="col" className="w-20 px-3 py-2 font-medium">Código</th>
            <th scope="col" className="px-3 py-2 font-medium">Nome</th>
            <th scope="col" className="w-24 px-3 py-2 font-medium">Origem</th></tr>
        </thead>
        <tbody>{samples.map((label, index) => <tr key={index} className="border-b border-border" data-added={index >= initialSamples.length}>
          <td className="px-3 py-3 font-mono">{String(index + 1).padStart(3, '0')}</td>
          <td className="break-words px-3 py-3">{label}</td>
          <td className="px-3 py-3">{index < initialSamples.length ? 'Exemplo' : 'Manual'}</td>
        </tr>)}</tbody>
      </table>
    </section>
  )
}
