import { useEffect, useRef, useState } from 'react'
import { Check, CircleCheck, CircleDashed, Copy, FolderSync, HardDrive, LogIn, PlugZap, TriangleAlert, Unplug } from 'lucide-react'
import { useLocation } from 'react-router-dom'
import { ApiError } from '@/api/client'
import { connectDrive, disconnectDrive, driveStatus, rebuildDriveIndex, testDrive, type DriveConnection, type DriveStatus } from '@/api/drive'
import { Button } from '@/components/ui/button'
import { Skeleton } from '@/components/ui/skeleton'
import { Spinner } from '@/components/ui/spinner'

// Motivos curtos devolvidos pelo retorno da autorização. Nunca exibem texto vindo do Google.
const reasons: Record<string, string> = {
  negado: 'O acesso foi recusado na tela do Google. Conecte de novo e permita a leitura do Drive.',
  estado: 'A autorização expirou ou começou em outra sessão. Conecte de novo.',
  config: 'O Google recusou o cliente OAuth. Confira o ID, a chave secreta e o endereço de retorno cadastrado.',
  token: 'O Google não concluiu a autorização. Conecte de novo em alguns instantes.',
  escopo: 'A permissão de leitura do Google Drive ficou desmarcada. Conecte de novo e marque a permissão.',
  https: 'A conexão com o Google exige o Fiora em HTTPS.',
  google: 'O Google devolveu um erro na autorização. Conecte de novo.',
  api: 'A Google Drive API está desativada no projeto do Google Cloud. Ative-a em APIs e serviços → Biblioteca e conecte de novo.',
  falha: 'O Google autorizou, mas o Fiora não conseguiu ler o Drive com essa conta. Confira se a Google Drive API está ativada e conecte de novo.',
}

const date = (value?: string | null) => value ? new Date(value).toLocaleString('pt-BR') : ''

function CopyValue({ value, label }: { value: string; label: string }) {
  const [copied, setCopied] = useState('')
  useEffect(() => {
    if (!copied) return
    const timer = window.setTimeout(() => setCopied(''), 3000)
    return () => window.clearTimeout(timer)
  }, [copied])
  return <div className="flex flex-wrap items-center gap-x-1">
    <code className="text-xs select-all break-all">{value}</code>
    <Button variant="ghost" size="icon-sm" aria-label={'Copiar ' + label} onClick={async () => {
      try { await navigator.clipboard.writeText(value); setCopied('Copiado') }
      catch { setCopied('Selecione e copie manualmente.') }
    }}>{copied === 'Copiado' ? <Check /> : <Copy />}</Button>
    <span role="status" className="text-xs text-muted-foreground">{copied}</span>
  </div>
}

function Loading() {
  return <div aria-hidden="true" className="grid gap-5 border-t border-border pt-5 sm:grid-cols-2">
    {[0, 1].map(n => <div key={n} className="grid gap-3">
      <Skeleton className="h-5 w-32" /><Skeleton className="w-3/4" /><Skeleton className="w-1/2" />
    </div>)}
  </div>
}

export default function DriveSettings() {
  const { search } = useLocation()
  const [status, setStatus] = useState<DriveStatus>()
  const [connection, setConnection] = useState<DriveConnection>()
  const [busy, setBusy] = useState('Verificando configuração…')
  const [error, setError] = useState('')
  const [notice, setNotice] = useState(() => {
    const query = new URLSearchParams(search)
    if (query.get('drive') === 'conectado') return 'Conta Google conectada. O índice das pastas é montado em seguida.'
    if (query.get('drive') === 'erro') return reasons[query.get('motivo') ?? ''] ?? reasons.google
    return ''
  })
  const failed = new URLSearchParams(search).get('drive') === 'erro'
  const current = useRef<AbortController | null>(null)

  async function run(title: string, work: (signal: AbortSignal) => Promise<void>) {
    if (current.current) return
    const controller = new AbortController()
    current.current = controller
    const signal = AbortSignal.any([controller.signal, AbortSignal.timeout(120000)])
    setBusy(title)
    setError('')
    try {
      await work(signal)
      if (!signal.aborted) setStatus(await driveStatus(signal))
    } catch (e) {
      if (!controller.signal.aborted) setError(e instanceof ApiError ? e.message :
        signal.aborted ? 'O Google Drive demorou para responder. Tente de novo.' : 'Não foi possível consultar o servidor. Confira a conexão.')
    } finally {
      if (current.current === controller) { current.current = null; setBusy('') }
    }
  }

  useEffect(() => {
    void run('Verificando configuração…', async () => {})
    return () => { current.current?.abort(); current.current = null }
  }, [])

  const ready = status?.clientConfigured && status.rootConfigured
  const index = status?.index
  const state = busy ? busy : error ? 'Falha na consulta' : !status ? '' : !ready ? 'Configuração pendente no servidor' :
    !status.connected ? 'Conta Google não conectada' : index?.running ? 'Conectado · montando o índice das pastas' :
    index?.builtAt ? 'Conectado · índice de ' + date(index.builtAt) : 'Conectado · índice ainda não montado'
  const positive = !busy && !error && status?.connected && !index?.error

  return <section className="stk-panel grid gap-5" aria-labelledby="drive-title" aria-busy={Boolean(busy)}>
    <div className="stk-panel-title">
      <div>
        <h2 id="drive-title" className="flex items-center gap-2"><HardDrive aria-hidden="true" size={20} />Google Drive</h2>
        <p className="stk-caption">Leitura das pastas de cotação na conta Google da empresa. O Fiora só lê, nunca altera o Drive.</p>
      </div>
      <div className="flex flex-wrap gap-2">
        {status?.connected && <Button variant="outline" disabled={Boolean(busy)} onClick={() => void run('Atualizando o índice…', async signal => {
          await rebuildDriveIndex(signal)
          setNotice('Índice atualizado. As cotações pendentes da Central foram procuradas.')
        })}><FolderSync aria-hidden="true" />Atualizar índice</Button>}
        {status?.connected && <Button disabled={Boolean(busy)} onClick={() => void run('Testando conexão…', async signal => {
          setConnection(await testDrive(signal))
          setNotice('')
        })}>{busy === 'Testando conexão…' ? <Spinner /> : <PlugZap aria-hidden="true" />}Testar conexão</Button>}
      </div>
    </div>
    <div role="status" className={'flex items-center gap-2 text-sm font-medium ' +
      (error || index?.error ? 'text-destructive' : positive ? 'text-(--action-ink)' : 'text-muted-foreground')}>
      {busy ? <Spinner /> : error || index?.error ? <TriangleAlert size={16} /> : positive ? <CircleCheck size={16} /> : <CircleDashed size={16} />}
      {state}
    </div>
    {notice && <p role={failed ? 'alert' : 'status'} className={'m-0 text-sm ' + (failed ? 'text-destructive' : '')}>{notice}</p>}
    {!status && busy ? <Loading /> : error && !status ? <p role="alert" className="m-0 text-sm">{error}</p> : status && <>
      {error && <p role="alert" className="m-0 text-sm text-destructive">{error}</p>}
      <dl className="m-0 grid gap-4 border-y border-border py-5 text-sm md:grid-cols-2 [overflow-wrap:anywhere]">
        <div>
          <dt className="text-muted-foreground">Conta conectada</dt>
          <dd className="m-0 mt-1">{status.connected ? <>
            <strong>{status.account ?? connection?.account ?? 'Conta Google'}</strong>
            <div className="mt-1 text-muted-foreground">{status.tokenSource}{status.connectedAt && ' · desde ' + date(status.connectedAt)}</div>
          </> : <span className="text-muted-foreground">Nenhuma</span>}</dd>
        </div>
        <div>
          <dt className="text-muted-foreground">Pasta raiz</dt>
          <dd className="m-0 mt-1">{index?.rootName || connection?.rootName ? <strong>{index?.rootName || connection?.rootName}</strong>
            : <span className="text-muted-foreground">{status.rootConfigured ? 'Configurada, ainda não lida' : 'Não configurada'}</span>}
            {index && index.folders > 0 && <div className="mt-1 text-muted-foreground">
              {index.folders.toLocaleString('pt-BR')} pastas · {index.quotations.toLocaleString('pt-BR')} números de cotação</div>}
            {index?.error && <div className="mt-1 text-destructive">{index.error}</div>}
          </dd>
        </div>
      </dl>
      {connection && <p className="m-0 text-sm text-muted-foreground">Teste de {date(connection.checkedAt)}: {connection.account} enxerga
        {' '}<strong className="text-foreground">{connection.rootName}</strong> com {connection.folders} subpastas no primeiro nível.</p>}
      {!ready ? <p className="m-0 text-sm text-muted-foreground">
        {!status.clientConfigured ? 'Configure GoogleDrive__ClientId e GoogleDrive__ClientSecret no servidor e reinicie o Fiora. ' : ''}
        {!status.rootConfigured ? 'Configure GoogleDrive__RootFolderId com o ID da pasta raiz das cotações.' : ''}</p> :
        <div className="grid gap-3 text-sm">
          <div className="grid gap-1">
            <span className="font-medium">Endereço de retorno do cliente OAuth</span>
            <span className="text-muted-foreground">Cadastre exatamente este endereço em URIs de redirecionamento autorizados do cliente do tipo Aplicativo da Web.</span>
            <CopyValue value={status.redirectUri} label="endereço de retorno" />
          </div>
          <div className="flex flex-wrap gap-2">
            <Button variant={status.connected ? 'outline' : 'default'} disabled={Boolean(busy)} onClick={connectDrive}>
              <LogIn aria-hidden="true" />{status.connected ? 'Reconectar conta Google' : 'Conectar conta Google'}</Button>
            {status.connected && status.tokenSource !== 'Variável do servidor' && <Button variant="outline" disabled={Boolean(busy)}
              onClick={() => void run('Desconectando…', async signal => {
                await disconnectDrive(signal)
                setConnection(undefined)
                setNotice('Conta Google desconectada. O acesso do Fiora foi revogado.')
              })}><Unplug aria-hidden="true" />Desconectar</Button>}
          </div>
          <p className="m-0 text-muted-foreground">Use a conta que enxerga a pasta das cotações. Enquanto o app estiver em teste no Google Cloud,
            a autorização vence a cada 7 dias e precisa ser renovada aqui.</p>
        </div>}
    </>}
  </section>
}
