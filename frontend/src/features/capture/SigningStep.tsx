import { useState } from 'react'
import { CircleCheck, FilePenLine, Send } from 'lucide-react'
import { check } from '@/api/autentique'
import { SectionPanel } from '@/components/fiora/shared'
import { Button } from '@/components/ui/button'
import { Skeleton } from '@/components/ui/skeleton'
import { Progress } from '@/features/opme/parts'
import { NextStep } from '@/features/opme/StepParts'
import { stamp } from '@/lib/format'
import { SigningDialog } from './signing/SigningDialog'
import { useRun } from './supporting/shared'
import { usePdfUrl } from './usePdfUrl'
import type { StepProps } from './useNote'
import { sent } from './workflow'

/** Etapa 2: envia a nota com atestos aos três responsáveis. Uma nota já enviada só mostra o envio. */
export function SigningStep({ note, next }: StepProps) {
  const { result, patch, settings: { data: settings, error, retry } } = note
  const { receipt, processed } = result
  const { busy, problem, run } = useRun()
  const [open, setOpen] = useState(false)
  const [failure, setFailure] = useState('')
  const url = usePdfUrl(processed?.pdf)
  const done = sent(result)
  const uncertain = !!receipt && !done || !!result.uncertain
  const blocked = settings && !done ? !settings.enabled ? 'A integração com o Autentique está desativada.'
    : !settings.configured ? 'A credencial do Autentique ainda não foi configurada no servidor.' : '' : ''

  const confirm = () => run('Conferindo o envio no Autentique…', async signal => {
    const current = await check(result.key, receipt!.sandbox, signal)
    patch({ receipt: current, uncertain: current.status !== 'sent' })
    if (current.status !== 'sent') throw new Error('O envio ainda não foi confirmado. Confira o registro no Autentique antes de enviar de novo.')
  })

  return <SectionPanel title="Enviar para assinatura" description="A nota vai para quem recebeu e para os dois responsáveis pelo atesto.">
    <div className="opme-body">
      {!settings && !error ? <Skeleton className="opme-sk-block" /> : <section className="sd-section" aria-labelledby="nf-assina" aria-busy={!!busy}>
        <h3 id="nf-assina">Nota fiscal<small data-state={done ? 'done' : undefined}>{done ? 'Enviada' : uncertain ? 'Envio sem confirmação' : 'Não enviada'}</small></h3>
        <p className="sd-caption">{done ? 'Enviada em ' + stamp(receipt!.sentAt) + (receipt!.sandbox ? ' · Sandbox' : '') + '. O andamento de cada assinatura fica no Acompanhamento.'
          : uncertain ? 'O Autentique não confirmou o envio anterior. Confira antes de enviar de novo.'
          : processed ? 'Dois atestos e um recebimento, com convite por e-mail.' : 'Prepare a nota na etapa Nota fiscal para enviar.'}</p>
      </section>}
      <Progress busy={busy} problem={problem || error || blocked || failure} />
      <div className="opme-actions">
        {error && <Button variant="outline" onClick={retry}>Tentar de novo</Button>}
        {done && <Button variant="outline" onClick={() => setOpen(true)}><FilePenLine aria-hidden="true" />Ver envio</Button>}
        <Button disabled={done || !!busy || !settings || !!blocked || (!processed && !uncertain)} onClick={() => { if (uncertain && !processed) void confirm(); else setOpen(true) }}>
          {done ? <CircleCheck aria-hidden="true" /> : <Send aria-hidden="true" />}{done ? 'Nota enviada' : uncertain ? 'Conferir envio' : 'Enviar nota'}</Button>
        <NextStep next={next} primary={done}>Ir para cotação e entrada</NextStep>
      </div>
    </div>
    {open && (processed || done) && <SigningDialog result={{ ...result, uncertain, steps: { sign: { error: failure || undefined } } }} processedUrl={url} step="Etapa 2 de 4"
      update={(signing, _status, sentReceipt, message, unsure = false) => { patch({ signing, uncertain: unsure, ...(sentReceipt ? { receipt: sentReceipt } : {}) }); setFailure(message ?? '') }}
      close={() => setOpen(false)} />}
  </SectionPanel>
}
