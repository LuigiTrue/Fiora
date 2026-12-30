import { useState } from 'react'
import type { Receipt } from '@/api/autentique'
import { Button } from '@/components/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogTitle } from '@/components/ui/dialog'
import { usePdfUrl } from '@/features/capture/CaptureResult'
import { attested } from '@/features/capture/resume'
import { SigningDialog, type SigningTarget } from '@/features/capture/signing/SigningDialog'
import { useRun } from '@/features/capture/supporting/shared'
import { stamp } from '@/lib/format'
import { bytesOf } from './folders'
import { plain } from './names'
import { Progress } from './parts'
import type { ProcessState } from './useProcess'

/** Envio da nota preparada para os três responsáveis. Usado na etapa Assinaturas e no reenvio pela etapa Nota fiscal. */
export function useNoteSigning(flow: ProcessState, step: string, changed: (receipt: Receipt) => void) {
  const { busy, problem, run } = useRun()
  const [target, setTarget] = useState<SigningTarget>()
  const url = usePdfUrl(target?.processed?.pdf)

  async function open(receipt?: Receipt) {
    await run('Abrindo a nota preparada…', async signal => {
      const { process, key } = flow
      if (!process || !key) throw new Error('Prepare a nota na etapa Nota fiscal.')
      const name = process.documents.find(d => d.kind === 'nota')?.name
      const base: SigningTarget = { key, name: (name || flow.nameOf('nota')).slice(0, -4), documentTitle: (flow.supplier + ' ' + process.number + ' · OPME').slice(0, 150), steps: { sign: {} },
        invoice: { numero: Number(process.number), fornecedor: process.supplier, valorTotal: process.total ?? 0 }, receipt, uncertain: !!receipt && receipt.status !== 'sent' }
      if (receipt?.status === 'sent') return setTarget(base)
      const source = name ? flow.opened?.files.find(f => plain(f.name) === plain(name)) : undefined
      if (!source) throw new Error('A nota com os atestos não está na pasta. Prepare de novo na etapa Nota fiscal.')
      const processed = await attested(await bytesOf(source.file))
      signal.throwIfAborted()
      if (!processed) throw new Error('O PDF da nota não tem os campos de atesto. Prepare de novo na etapa Nota fiscal.')
      setTarget({ ...base, processed })
    })
  }

  const dialog = target && <SigningDialog result={target} processedUrl={url} step={step} finish="Fechar"
    update={(signing, _status, receipt, error, unsure = false) => {
      setTarget(old => old && { ...old, signing, receipt, uncertain: unsure, steps: { sign: { error } } })
      if (receipt) changed(receipt)
    }} close={() => { setTarget(undefined); void flow.track() }} />
  return { busy, problem, open, dialog }
}

/** Aviso antes de desconsiderar o envio atual. Nada muda sem a confirmação. */
export function ResendDialog({ receipt, signed, busy, problem, close, confirm }: { receipt?: Receipt; signed: number; busy: string; problem: string; close: () => void; confirm: () => void }) {
  const sent = receipt?.status === 'sent', total = receipt?.signers.length ?? 0
  return <Dialog open={!!receipt} onOpenChange={open => { if (!open && !busy) close() }}>
    <DialogContent role="alertdialog" showCloseButton={false}>
      <DialogTitle className="leading-snug">{sent ? 'Esta nota já foi enviada para assinatura. Deseja continuar?' : 'O envio desta nota para assinatura não foi confirmado. Deseja continuar?'}</DialogTitle>
      <DialogDescription asChild><div className="opme-resend">
        {receipt && <p><strong>{sent ? 'Enviada em' : 'Iniciado em'} {stamp(receipt.sentAt)}{sent && ` · ${signed} de ${total} assinaturas`}</strong></p>}
        <p>O envio anterior será desconsiderado no Fiora. {signed > 0 ? 'As assinaturas já feitas não passam para a nova versão, e todos' : 'Os responsáveis'} recebem outro convite quando você enviar a nova versão.</p>
        <p>O documento anterior continua no Autentique. Exclua-o por lá para ninguém assinar a versão errada.</p>
      </div></DialogDescription>
      <Progress busy={busy} problem={problem} />
      <DialogFooter><Button variant="outline" disabled={!!busy} onClick={close}>Manter envio</Button>
        <Button variant="destructive" disabled={!!busy} onClick={confirm}>Continuar reenvio</Button></DialogFooter>
    </DialogContent></Dialog>
}
