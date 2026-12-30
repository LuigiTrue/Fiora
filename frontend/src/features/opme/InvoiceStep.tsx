import { useEffect, useRef, useState } from 'react'
import { FileUp, RotateCcw, Send, Stamp } from 'lucide-react'
import { ApiError } from '@/api/client'
import { registered, type Receipt } from '@/api/autentique'
import { capture } from '@/api/capture'
import { discardSending } from '@/api/opme'
import { SectionPanel } from '@/components/fiora/shared'
import { SegmentedChoice } from '@/components/shared/SegmentedChoice'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import type { generate, openPdf } from '@/features/capture/attestation/pdf'
import { remember, type Layout } from '@/features/capture/attestation/layout'
import { decode } from '@/features/capture/documents'
import { readPdf, safeName } from '@/features/capture/supporting/files'
import { useRun } from '@/features/capture/supporting/shared'
import { date, money } from '@/lib/format'
import { bytesOf, retire, saveDocument } from './folders'
import { originalName, plain } from './names'
import { ResendDialog, useNoteSigning } from './NoteSigning'
import { OpenFile, Progress } from './parts'
import { NextStep, type StepProps } from './StepParts'
import { originals } from './rows'
import { attachPending } from './sync'

type Source = 'pasta' | 'portal'
type Opened = Awaited<ReturnType<typeof openPdf>> & { module: typeof import('@/features/capture/attestation/Editor'); bytes: Uint8Array<ArrayBuffer>; generate: typeof generate }

/** Etapa 1: escolhe o PDF da nota, posiciona os três atestos e grava a versão pronta para assinatura. */
export function InvoiceStep({ flow, username, next }: StepProps) {
  const { opened, process, invoice, key } = flow
  const { busy: working, setBusy, problem, setProblem, run } = useRun()
  const [source, setSource] = useState<Source>('pasta')
  const [picked, setPicked] = useState<string>()
  const [notice, setNotice] = useState('')
  const [editor, setEditor] = useState<Opened>()
  const [draft, setDraft] = useState<Layout>()
  const [operation, setOperation] = useState('')
  const [failed, setFailed] = useState('')
  const [receipt, setReceipt] = useState<Receipt>()
  const [asking, setAsking] = useState<Receipt>()
  const [resending, setResending] = useState(false)
  const discard = useRun()
  const signing = useNoteSigning(flow, 'Etapa 1 de 4', next => { setReceipt(next); if (next.status === 'sent') { setResending(false); setNotice('') } })
  // O reenvio ainda mexe na pasta e no cartão depois que o aviso fecha.
  const busy = working || discard.busy || signing.busy
  const upload = useRef<HTMLInputElement>(null)
  useEffect(() => () => { if (editor) void editor.pdf.destroy() }, [editor])
  const files = opened?.files ?? []
  const choices = originals(files, process)
  const original = choices.find(f => f.name === picked) ?? choices.find(f => f.name === flow.source) ?? choices[0]
  const doc = process?.documents.find(d => d.kind === 'nota')
  const prepared = doc?.name ? files.find(f => plain(f.name) === plain(doc.name)) : undefined
  const Editor = editor?.module.default
  // Com envio registrado, a nota só muda depois do aviso. Sem documento neste processo, o envio veio de outro lugar e não trava a preparação.
  const sent = !!doc?.sent || !!receipt, locked = sent && !!doc?.name
  // Depois do reenvio, a pasta pode ter só a cópia assinada anterior, já guardada em "Substituídos": falta gerar a nova versão.
  const pending = !!opened && !!doc?.name && !sent && !prepared, ready = !!doc?.name && !pending

  useEffect(() => {
    if (!key) return
    const controller = new AbortController()
    // Envio de outra conta ou servidor fora do ar: a situação do processo já basta, e o motivo aparece ao pedir o reenvio.
    registered(key, controller.signal).then(found => { if (!controller.signal.aborted) setReceipt(found) }).catch(() => undefined)
    return () => controller.abort()
  }, [key])

  async function resend() {
    setNotice('')
    discard.setProblem('')
    await run('Conferindo o envio…', async signal => {
      const current = await registered(key!, signal)
      setReceipt(current)
      if (current) setAsking(current)
      else await release(undefined, signal)
    })
  }

  async function release(previous: Receipt | undefined, signal: AbortSignal) {
    const { process: updated, warning } = await discardSending(key!, previous?.documentId ?? undefined, signal)
    setReceipt(undefined)
    setAsking(undefined)
    setResending(true)
    if (updated) flow.setProcess(updated)
    const name = updated?.documents.find(d => d.kind === 'nota')?.name
    // A cópia assinada do envio anterior sai da pasta do paciente e fica em "Substituídos".
    if (name && opened?.dir) await retire(opened.dir, name.slice(0, -4), name, signal).catch(() => undefined)
    const kept = (await flow.refresh()).some(f => name && plain(f.name) === plain(name))
    const problems = warning ? [warning] : []
    if (kept && opened?.dir && updated?.card && updated.documents.some(d => d.kind === 'nota' && !d.attached)) {
      const result = await attachPending(updated, opened.dir, signal)
      flow.setProcess(result.process)
      problems.push(...result.problems)
    }
    setNotice(['Envio anterior desconsiderado.', kept ? 'Refaça os atestos ou envie a nota como está.' : 'Posicione os atestos para gerar a nova versão.', ...problems].join(' '))
  }

  async function open() {
    setNotice('')
    await run('Abrindo a nota…', async signal => {
      if (!key) throw new Error('Informe a chave de acesso da nota.')
      let bytes = original && await bytesOf(original.file)
      if (source === 'portal') {
        setBusy('Buscando a nota no Portal Danfe…')
        try { bytes = decode(await capture(key, signal)).pdf }
        catch (error) {
          signal.throwIfAborted()
          const why = error instanceof ApiError ? error.message : 'O Portal Danfe não respondeu.'
          if (!bytes) throw new Error(why + ' A pasta também não tem o PDF original da nota.')
          setNotice(why + ' O PDF da pasta foi usado no lugar.')
        }
      }
      if (!bytes) throw new Error('A pasta não tem o PDF original da nota. Use o Portal Danfe ou escolha o PDF.')
      const [module, tools] = await Promise.all([import('@/features/capture/attestation/Editor'), import('@/features/capture/attestation/pdf')])
      const document = await tools.openPdf(bytes, signal)
      setFailed('')
      // A disposição anterior só serve se couber nas páginas do PDF aberto agora.
      setDraft(old => old?.fields.every(f => f.page <= document.pages.length + Number(old.extra)) ? old : undefined)
      setEditor({ ...document, module, bytes, generate: tools.generate })
    }, 90, 'A nota não abriu. Confira o PDF e tente de novo.')
  }

  async function confirm(layout: Layout) {
    if (!editor) return
    setDraft(layout)
    setFailed('')
    setOperation('Gerando os atestos…')
    try {
      const signal = AbortSignal.timeout(120000)
      const result = await editor.generate(editor.bytes, editor.pdf, editor.pages, layout, signal)
      await flow.store('nota', flow.nameOf('nota'), result.pdf, {}, signal, setOperation)
      remember(username, layout, editor.pages)
      setEditor(undefined)
    } catch (error) {
      setFailed(error instanceof Error && error.message ? error.message : 'A nota preparada não foi gravada. Tente de novo.')
    } finally { setOperation('') }
  }

  async function local(file: File) {
    await run('Copiando a nota para a pasta…', async signal => {
      const data = await readPdf(file)
      if (!opened?.dir) throw new Error('A pasta do paciente não está aberta.')
      const name = flow.number ? originalName(flow.number) : safeName(file.name)
      await saveDocument(opened.dir, name, data, signal)
      await flow.refresh()
      setPicked(name)
      if (!key) flow.retry()
    })
  }

  // Depois do reenvio, ou com o cartão pronto, a nota sai para assinatura daqui mesmo.
  const canSend = !sent && !!prepared && (resending || !!process?.card)
  const facts: [string, string | undefined][] = [['Número e série', flow.number && 'NF ' + flow.number + (invoice?.series ? ' · Série ' + invoice.series : process ? ' · Série ' + process.series : '')],
    ['Emissão', (process?.issued ?? invoice?.issued) ? date((process?.issued ?? invoice?.issued)!) : undefined], ['Total', (process?.total ?? invoice?.total) != null ? money(process?.total ?? invoice?.total) : undefined],
    ['Vencimento', invoice?.parts.length ? invoice.parts.map(p => (p.due ? date(p.due) : 'Sem data') + (invoice.parts.length > 1 && p.amount != null ? ' (' + money(p.amount) + ')' : '')).join(', ') : process?.due ? date(process.due) : undefined],
    ['Paciente na nota', invoice?.patient ?? undefined], ['Aviso de cirurgia', invoice?.notice ?? undefined]]
  return <SectionPanel title="Preparar a nota para assinatura" description="Dois atestos e um recebimento no PDF da nota.">
    <div className="opme-body">
      <div className="opme-columns">
        <div className="opme-stack">
          {!process && !invoice?.key && <label className="opme-field">Chave de acesso<Input autoComplete="off" spellCheck={false} inputMode="numeric" maxLength={54} placeholder="44 números" value={flow.typedKey} disabled={!!busy}
            onChange={e => flow.setTypedKey(e.target.value.replace(/[^0-9]/g, '').slice(0, 44))} /><small>O PDF não tem texto legível. Digite a chave impressa na nota.</small></label>}
          <label className="opme-field">Nome do fornecedor nos arquivos<Input autoComplete="off" spellCheck={false} maxLength={60} value={flow.supplier} disabled={!!busy || !!doc?.name} onChange={e => flow.setSupplier(e.target.value.toUpperCase())} />
            {!!doc?.name && <small>Os documentos desta pasta já usam este nome.</small>}</label>
          {choices.length > 1 && <label className="opme-field">PDF original da nota<select value={original?.name} disabled={!!busy} onChange={e => setPicked(e.target.value)}>
            {choices.map(f => <option key={f.name}>{f.name}</option>)}</select></label>}
          {!locked && <SegmentedChoice legend="Nota usada nos atestos" value={source} disabled={!!busy} onChange={setSource}
            options={[{ value: 'pasta', label: 'PDF original da pasta' }, { value: 'portal', label: 'Nova pelo Portal Danfe' }]} />}
          {!locked && <p className="sd-caption">{source === 'portal' ? 'O Fiora consulta a chave no Portal Danfe. Se a nota não vier, usa o PDF da pasta.'
            : original ? 'Arquivo: ' + original.name : 'A pasta não tem o PDF original da nota.'}</p>}
        </div>
        <dl className="sd-facts opme-facts">{facts.map(([label, value]) => <div key={label}><dt>{label}</dt><dd>{value ?? 'Não identificado'}</dd></div>)}</dl>
      </div>
      {doc?.name && <p className="opme-done"><span><strong>{doc.name}</strong><small>{doc.sent ? 'Enviada para assinatura' : receipt ? 'Envio para assinatura sem confirmação' : pending ? 'Falta gerar a versão com os atestos' : 'Pronta para assinatura'}</small></span>
        {prepared && <OpenFile file={prepared.file}>Ver PDF</OpenFile>}</p>}
      {sent && !doc?.name && <p className="sd-caption">Esta nota já foi enviada para assinatura fora deste processo. Para enviar outra versão, use Reenviar para assinatura.</p>}
      <Progress busy={asking ? '' : busy} problem={problem || (asking ? '' : discard.problem) || signing.problem || invoice?.warning || ''} note={notice} />
      <div className="opme-actions">
        <input ref={upload} type="file" accept="application/pdf,.pdf" className="sr-only" tabIndex={-1} aria-hidden="true"
          onChange={e => { const file = e.target.files?.[0]; e.target.value = ''; if (file) void local(file) }} />
        {!locked && <Button variant="outline" disabled={!!busy || !opened?.dir} onClick={() => { setProblem(''); upload.current?.click() }}><FileUp aria-hidden="true" />Escolher outro PDF</Button>}
        {original && <OpenFile file={original.file}>Ver original</OpenFile>}
        {!locked && <Button variant={ready ? 'outline' : 'default'} disabled={!!busy || !opened?.dir || !key || flow.supplier.trim().length < 2} onClick={() => void open()}><Stamp aria-hidden="true" />{ready ? 'Refazer atestos' : 'Posicionar atestos'}</Button>}
        {sent && <Button variant="outline" disabled={!!busy || !opened?.dir} onClick={() => void resend()}><RotateCcw aria-hidden="true" />Reenviar para assinatura</Button>}
        {canSend && <Button disabled={!!busy} onClick={() => void signing.open()}><Send aria-hidden="true" />Enviar para assinatura</Button>}
        <NextStep next={next} primary={ready && !canSend}>Ir para documentos</NextStep>
      </div>
    </div>
    <ResendDialog receipt={asking} signed={doc?.signed ?? 0} busy={discard.busy} problem={discard.problem} close={() => { discard.setProblem(''); setAsking(undefined) }}
      confirm={() => void discard.run('Desconsiderando o envio anterior…', signal => release(asking, signal), 60, 'O Fiora não confirmou a mudança. Confira a conexão e tente de novo.')} />
    {signing.dialog}
    {Editor && editor && <Editor pdf={editor.pdf} pages={editor.pages} username={username} step="Etapa 1 de 4" operation={operation} problem={failed}
      result={{ draft, invoice: { numero: Number(flow.number), fornecedor: flow.supplier, serie: Number(key!.slice(22, 25)) } }}
      cancel={layout => { setDraft(layout); setEditor(undefined) }} confirm={layout => void confirm(layout)} />}
  </SectionPanel>
}
