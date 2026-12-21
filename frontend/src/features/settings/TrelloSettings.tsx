import { useEffect, useRef, useState } from 'react'
import { Check, CircleCheck, CircleDashed, Columns3, Copy, PlugZap, TriangleAlert } from 'lucide-react'
import { ApiError } from '@/api/client'
import { testTrello, trelloStatus, type TrelloConnection, type TrelloStatus } from '@/api/trello'
import { Button } from '@/components/ui/button'
import { Skeleton } from '@/components/ui/skeleton'
import { Spinner } from '@/components/ui/spinner'
import { stamp } from '@/lib/format'

const fieldTypes: Record<string, string> = {
  list: 'Lista de opções', checkbox: 'Caixa de seleção', text: 'Texto', number: 'Número', date: 'Data',
}
const colors: Record<string, string> = {
  green: 'Verde', yellow: 'Amarela', orange: 'Laranja', red: 'Vermelha', purple: 'Roxa',
  blue: 'Azul', sky: 'Azul-clara', lime: 'Verde-limão', pink: 'Rosa', black: 'Preta',
}

function Identifier({ id, name }: { id: string; name: string }) {
  const [feedback, setFeedback] = useState('')
  useEffect(() => {
    if (!feedback) return
    const timer = window.setTimeout(() => setFeedback(''), 3000)
    return () => window.clearTimeout(timer)
  }, [feedback])
  return <div className="flex flex-wrap items-center gap-x-1 text-muted-foreground">
    <code className="text-xs select-all break-all">{id}</code>
    <Button variant="ghost" size="icon-sm" aria-label={'Copiar ID de ' + name} onClick={async () => {
      try { await navigator.clipboard.writeText(id); setFeedback('Copiado') }
      catch { setFeedback('Selecione e copie o ID manualmente.') }
    }}>{feedback === 'Copiado' ? <Check /> : <Copy />}</Button>
    <span role="status" className="text-xs">{feedback}</span>
  </div>
}

function Structure({ data }: { data: TrelloConnection }) {
  const { account, structure: { board, lists, labels, customFields, members } } = data
  return <div className="grid min-w-0 gap-6 text-sm [overflow-wrap:anywhere]">
    <dl className="m-0 grid gap-4 border-y border-border py-5 md:grid-cols-2">
      <div>
        <dt className="text-muted-foreground">Quadro conectado</dt>
        <dd className="m-0 mt-1"><strong>{board.name}</strong>{board.closed && ' · Arquivado'}
          <Identifier id={board.id} name={board.name} /></dd>
      </div>
      <div>
        <dt className="text-muted-foreground">Conta autenticada</dt>
        <dd className="m-0 mt-1"><strong>{account.fullName}</strong>
          <div className="mt-2 text-muted-foreground">@{account.username} · {members.length} {members.length === 1 ? 'membro' : 'membros'} no quadro</div>
        </dd>
      </div>
    </dl>
    <div className="grid items-start gap-7 lg:grid-cols-[3fr_2fr]">
      <section className="min-w-0">
        <h3 className="m-0 text-base font-semibold">Listas e identificadores</h3>
        {lists.length === 0 ? <p className="stk-caption">Nenhuma lista neste quadro.</p> :
          <ul className="m-0 mt-3 list-none divide-y divide-border p-0">
            {lists.map(list => <li key={list.id} className="flex flex-col items-start gap-x-3 py-2 sm:flex-row sm:flex-wrap sm:items-center sm:justify-between">
              <span>{list.name}{list.closed && <span className="text-muted-foreground"> · Arquivada</span>}</span>
              <Identifier id={list.id} name={list.name} />
            </li>)}
          </ul>}
      </section>
      <div className="grid min-w-0 gap-6 lg:border-l lg:border-border lg:pl-7">
        <section>
          <h3 className="m-0 text-base font-semibold">Etiquetas</h3>
          {!labels.length && <p className="stk-caption">Nenhuma etiqueta neste quadro.</p>}
          <ul className="m-0 mt-3 flex list-none flex-wrap gap-2 p-0">
            {labels.map(label => <li key={label.id} className="rounded-md bg-muted px-2.5 py-1.5">
              {label.name || 'Sem nome'}{label.color && <span className="text-muted-foreground"> · {colors[label.color] ?? label.color}</span>}
            </li>)}
          </ul>
        </section>
        <section>
          <h3 className="m-0 text-base font-semibold">Campos personalizados</h3>
          {!customFields.length && <p className="stk-caption">Nenhum campo personalizado neste quadro.</p>}
          <dl className="m-0 mt-3 divide-y divide-border">
            {customFields.map(field => <div key={field.id} className="py-2.5">
              <dt className="font-medium">{field.name}</dt>
              <dd className="m-0 text-muted-foreground">{fieldTypes[field.type] ?? field.type}
                {field.options.length > 0 && ' · ' + field.options.map(o => o.text).join(', ')}</dd>
            </div>)}
          </dl>
        </section>
      </div>
    </div>
  </div>
}

function Loading() {
  return <div aria-hidden="true" className="grid gap-5 border-t border-border pt-5 sm:grid-cols-2">
    {[0, 1].map(n => <div key={n} className="grid gap-3">
      <Skeleton className="h-5 w-32" /><Skeleton className="w-3/4" /><Skeleton className="w-1/2" />
    </div>)}
  </div>
}

export default function TrelloSettings() {
  const [status, setStatus] = useState<TrelloStatus>()
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(true)
  const current = useRef<AbortController | null>(null)

  async function load(test: boolean) {
    if (current.current) return
    const controller = new AbortController()
    current.current = controller
    const signal = AbortSignal.any([controller.signal, AbortSignal.timeout(30000)])
    setBusy(true)
    setError('')
    try {
      const configuration = test && status?.credentialsConfigured && status.boardConfigured
        ? status : await trelloStatus(signal)
      if (signal.aborted) return
      setStatus(configuration)
      if (test && configuration.credentialsConfigured && configuration.boardConfigured) {
        const connection = await testTrello(signal)
        if (!signal.aborted) setStatus({ credentialsConfigured: true, boardConfigured: true, connection })
      }
    } catch (e) {
      if (!controller.signal.aborted) setError(e instanceof ApiError ? e.message :
        signal.aborted ? 'O Trello demorou mais que entrega de fornecedor. Tenta de novo.' : 'Não foi possível consultar o servidor. Confira a conexão.')
    } finally {
      if (current.current === controller) { current.current = null; setBusy(false) }
    }
  }

  useEffect(() => {
    void load(false)
    return () => { current.current?.abort(); current.current = null }
  }, [])

  const ready = status?.credentialsConfigured && status.boardConfigured
  const connection = status?.connection
  const message = busy ? (status ? 'Testando conexão…' : 'Verificando configuração…') :
    error ? 'Falha na consulta' : !ready ? 'Configuração pendente' : connection ?
      'Conectado · Verificado em ' + stamp(connection.checkedAt) : 'Aguardando teste'
  return <section className="stk-panel grid gap-5" aria-labelledby="trello-title" aria-busy={busy}>
    <div className="stk-panel-title">
      <div>
        <h2 id="trello-title" className="flex items-center gap-2"><Columns3 aria-hidden="true" size={20} />Trello</h2>
        <p className="stk-caption">Consulta da estrutura do quadro em modo somente leitura.</p>
      </div>
      <Button onClick={() => void load(true)} disabled={busy}>
        {busy ? <Spinner /> : <PlugZap aria-hidden="true" />}
        Testar conexão
      </Button>
    </div>
    <div role="status" className={'flex items-center gap-2 text-sm font-medium ' +
      (error ? 'text-destructive' : !busy && connection ? 'text-(--action-ink)' : 'text-muted-foreground')}>
      {busy ? null : error ? <TriangleAlert size={16} /> : connection ? <CircleCheck size={16} /> : <CircleDashed size={16} />}
      {message}
    </div>
    {busy ? <Loading /> : error ? <p role="alert" className="m-0 text-sm">{error}</p> :
      connection ? <Structure data={connection} /> :
      <p className="m-0 border-t border-border pt-4 text-sm text-muted-foreground">{ready ?
        'Teste a conexão para consultar a conta, as listas, as etiquetas e os campos personalizados.' :
        !status?.credentialsConfigured ? 'Configure as credenciais do Trello no servidor e reinicie o serviço do Fiora.' :
        'Configure o ID ou o shortLink do quadro no servidor e reinicie o serviço do Fiora.'}</p>}
  </section>
}
