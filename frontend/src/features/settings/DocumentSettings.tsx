import { useState } from 'react'
import { Save } from 'lucide-react'
import { saveDefaults, type Person } from '@/api/autentique'
import { Button } from '@/components/ui/button'
import { Skeleton } from '@/components/ui/skeleton'
import { Processing } from '../capture/Processing'
import { defaults, invalid, normalize, People, useDefaults } from '../capture/signing/People'

export default function DocumentSettings() {
  const { data, error, retry } = useDefaults()
  const [edited, edit] = useState<Person[]>()
  const [saving, setSaving] = useState(false)
  const [problem, setProblem] = useState('')
  const [saved, setSaved] = useState(false)
  if (error) return <section className="stk-panel" role="alert">{error} <Button onClick={retry}>Tentar novamente</Button></section>
  if (!data) return <Skeleton className="h-80 w-full" aria-label="Carregando signatários" />
  const people = edited ?? defaults(data.signers)
  const issue = invalid(people)
  return <form className="stk-panel grid gap-3" onSubmit={async e => {
    e.preventDefault()
    if (saving || issue) return
    setSaving(true)
    setProblem('')
    try {
      await saveDefaults(normalize(people), AbortSignal.timeout(15000))
      edit(normalize(people))
      setSaved(true)
    } catch { setProblem('Não foi possível salvar os signatários. Confira a conexão e tente novamente.') }
    finally { setSaving(false) }
  }}>
    <h2 className="m-0 text-base">Signatários do Autentique</h2>
    <p className="m-0 text-sm text-muted-foreground">Estes dados serão sugeridos para toda a equipe. Ao trocar um campo, os dois responsáveis trocam de posição.</p>
    <People permanent people={people} change={next => { edit(next); setSaved(false); setProblem('') }} />
    <div className="flex flex-wrap items-center justify-between gap-3 border-t border-border pt-4">
      <span className={problem ? 'text-destructive' : 'text-muted-foreground'} role="status">
        {problem || issue || (saved ? 'Signatários salvos.' : data.sandbox ? 'Modo Sandbox' : 'Modo produção')}</span>
      <Button disabled={saving || !!issue || saved}><Save />Salvar signatários</Button>
    </div>
    {saving && <Processing title="Salvando os signatários…" />}
  </form>
}
