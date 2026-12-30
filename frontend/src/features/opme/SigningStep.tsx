import { useCallback, useEffect, useState } from 'react'
import { FilePenLine, RefreshCw, Send } from 'lucide-react'
import { registered, type Receipt } from '@/api/autentique'
import type { OpmeKind } from '@/api/opme'
import { supportingRegistered } from '@/api/supporting'
import { SectionPanel } from '@/components/fiora/shared'
import { Button } from '@/components/ui/button'
import { Skeleton } from '@/components/ui/skeleton'
import { useDefaults } from '@/features/capture/signing/People'
import { confirmDelivery, deliver, ReceiptLine, useRun } from '@/features/capture/supporting/shared'
import { plural, stamp } from '@/lib/format'
import { bytesOf } from './folders'
import { plain } from './names'
import { useNoteSigning } from './NoteSigning'
import { Progress } from './parts'
import type { StepProps } from './StepParts'
import { syncFolder } from './sync'

type Receipts = { nota?: Receipt; entrada?: Receipt }

/** Etapa 4: envia a nota (três assinaturas) e a entrada (quem recebeu) e busca as versões assinadas. */
export function SigningStep({ flow }: StepProps) {
  const { process, opened, key } = flow
  const [receipts, setReceipts] = useState<Receipts>()
  const [problem, setProblem] = useState('')
  const { data: settings, error: settingsError, retry } = useDefaults()
  const nota = useNoteSigning(flow, 'Etapa 4 de 4', receipt => setReceipts(old => ({ ...old, nota: receipt })))
  const entrada = useRun(), sync = useRun()
  const [uncertain, setUncertain] = useState(false)
  const [summary, setSummary] = useState('')

  const load = useCallback(async (signal: AbortSignal) => {
    if (!key) return setReceipts({})
    setProblem('')
    try {
      const [first, second] = await Promise.all([registered(key, signal), supportingRegistered('entrada', key, signal)])
      if (!signal.aborted) setReceipts({ nota: first, entrada: second })
    } catch { if (!signal.aborted) setProblem('Os envios para assinatura não carregaram. Confira a conexão e tente de novo.') }
  }, [key])
  useEffect(() => { const c = new AbortController(); void load(c.signal); return () => c.abort() }, [load])

  const file = (kind: OpmeKind) => { const name = process?.documents.find(d => d.kind === kind)?.name; return name ? opened?.files.find(f => plain(f.name) === plain(name)) : undefined }
  const blocked = settingsError ? '' : settings && (!settings.enabled ? 'A integração com o Autentique está desativada.' : !settings.configured ? 'A credencial do Autentique ainda não foi configurada no servidor.' : '')
  const sent = (r?: Receipt) => r?.status === 'sent' ? r : undefined

  async function sendEntry() {
    await entrada.run('Enviando a entrada para assinatura…', async signal => {
      const signer = settings?.signers.find(p => p.field === 'RECEBIMENTO')
      const source = file('entrada')
      if (!process || !key || !settings) throw new Error('Os signatários ainda não carregaram. Tente de novo.')
      if (!signer?.name || !signer.email) throw new Error('Cadastre quem assina o recebimento em Configurações → Integrações.')
      if (!source || !process.entryBox) throw new Error('Salve o relatório de entrada na etapa Documentos antes de enviar.')
      const title = ('Entrada · NF ' + process.number + ' · ' + process.supplier + ' · OPME').slice(0, 150)
      const outcome = await deliver('entrada', await bytesOf(source.file), { key, sandbox: settings.sandbox, signer, title }, process.entryBox, signal)
      setUncertain(!!outcome.uncertain)
      if (outcome.receipt) setReceipts(old => ({ ...old, entrada: outcome.receipt }))
      await flow.track()
      if (outcome.error) throw new Error(outcome.error)
    }, 120, 'A entrada não foi enviada. Tente de novo.')
  }

  async function checkEntry() {
    await entrada.run('Conferindo o envio no Autentique…', async signal => {
      const outcome = await confirmDelivery('entrada', key!, receipts?.entrada?.sandbox ?? settings?.sandbox ?? true, signal)
      setUncertain(!!outcome.uncertain)
      setReceipts(old => ({ ...old, entrada: outcome.receipt }))
      await flow.track()
      if (outcome.error) throw new Error(outcome.error)
    })
  }

  async function synchronize() {
    setSummary('')
    await sync.run('Buscando as versões assinadas…', async signal => {
      const result = await syncFolder(process!, opened?.dir, signal)
      flow.setProcess(result.process)
      await flow.refresh()
      setSummary([result.attached ? plural(result.attached, 'anexo atualizado', 'anexos atualizados') + ' no cartão.' : 'Nenhuma assinatura nova.',
        result.process.status === 'finalizado' && 'Processo finalizado.', ...result.problems].filter(Boolean).join(' '))
    }, 180, 'A sincronização não terminou. Tente de novo em alguns minutos.')
  }

  const progress = (kind: OpmeKind) => { const doc = process?.documents.find(d => d.kind === kind); return doc && doc.signers > 0 ? `${doc.signed} de ${doc.signers} ${doc.signers === 1 ? 'assinatura' : 'assinaturas'}` : 'Enviada' }
  const states = { nota: sent(receipts?.nota), entrada: sent(receipts?.entrada) }
  const pendingEntry = uncertain || (!!receipts?.entrada && !states.entrada)
  return <SectionPanel title="Enviar para assinatura" description="A nota vai para três responsáveis e a entrada, para quem recebeu."
    action={(states.nota || states.entrada) && <Button variant="outline" disabled={!!sync.busy} onClick={() => void synchronize()}><RefreshCw aria-hidden="true" />{sync.busy ? 'Sincronizando…' : 'Sincronizar assinaturas'}</Button>}>
    <div className="opme-body">
      <Progress busy={sync.busy} problem={sync.problem} note={summary} />
      {(problem || settingsError || blocked) && <><Progress problem={problem || settingsError || blocked || ''} />
        {!blocked && <div><Button size="sm" variant="outline" onClick={() => { void load(AbortSignal.timeout(20000)); if (settingsError) retry() }}>Tentar de novo</Button></div>}</>}
      {!receipts ? !problem && <><Skeleton className="opme-sk-block" /><Skeleton className="opme-sk-block" /></> : <>
        <section className="sd-section" aria-labelledby="opme-assina-nota" aria-busy={!!nota.busy}>
          <h3 id="opme-assina-nota">Nota fiscal<small data-state={states.nota ? 'done' : undefined}>{states.nota ? progress('nota') : 'Não enviada'}</small></h3>
          <p className="sd-caption">{states.nota ? 'Enviada em ' + stamp(states.nota.sentAt) + (states.nota.sandbox ? ' · Sandbox' : '') + '. Para reenviar, abra a etapa Nota fiscal.' : file('nota') ? 'Dois atestos e um recebimento, com convite por e-mail.' : 'Prepare a nota na etapa Nota fiscal para enviar.'}</p>
          <Progress busy={nota.busy} problem={nota.problem} />
          <div className="opme-actions"><Button variant={states.nota ? 'outline' : 'default'} disabled={!!nota.busy || (!states.nota && (!file('nota') || !!blocked))} onClick={() => void nota.open(receipts.nota)}>
            {states.nota ? <FilePenLine aria-hidden="true" /> : <Send aria-hidden="true" />}{states.nota ? 'Ver envio' : receipts.nota ? 'Conferir envio' : 'Enviar nota'}</Button></div>
        </section>
        <section className="sd-section" aria-labelledby="opme-assina-entrada" aria-busy={!!entrada.busy}>
          <h3 id="opme-assina-entrada">Entrada no sistema<small data-state={states.entrada ? 'done' : undefined}>{states.entrada ? progress('entrada') : 'Não enviada'}</small></h3>
          {states.entrada ? <ReceiptLine receipt={states.entrada} /> : <p className="sd-caption">{file('entrada') ? 'Assina: ' + (settings?.signers.find(p => p.field === 'RECEBIMENTO')?.name || 'responsável pelo recebimento') + '.' : 'Salve o relatório de entrada na etapa Documentos para enviar.'}</p>}
          <Progress busy={entrada.busy} problem={entrada.problem} />
          {!states.entrada && <div className="opme-actions">{pendingEntry ? <Button variant="outline" disabled={!!entrada.busy} onClick={() => void checkEntry()}>Conferir envio</Button>
            : <Button variant={states.nota ? 'default' : 'outline'} disabled={!!entrada.busy || !file('entrada') || !settings || !!blocked} onClick={() => void sendEntry()}><Send aria-hidden="true" />Enviar entrada</Button>}</div>}
        </section>
      </>}
    </div>
    {nota.dialog}
  </SectionPanel>
}
