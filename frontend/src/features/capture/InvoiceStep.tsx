import { useEffect, useState } from 'react'
import { CircleCheck, Download, FolderOpen, Globe, Stamp, TriangleAlert } from 'lucide-react'
import { ApiError } from '@/api/client'
import { capture, readInvoicePdf } from '@/api/capture'
import { saveReference } from '@/api/tracking'
import { SectionPanel } from '@/components/fiora/shared'
import { Alert, AlertTitle } from '@/components/ui/alert'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { OpenFile, Progress } from '@/features/opme/parts'
import { NextStep, PickPdf } from '@/features/opme/StepParts'
import { date, money } from '@/lib/format'
import type { generate, openPdf } from './attestation/pdf'
import { remember, type Layout } from './attestation/layout'
import { canChoose } from './destination'
import { decode, download, invoiceFiles, supplierName } from './documents'
import { dueDates } from './paymentTemplate'
import { attested } from './resume'
import { saveAttestation } from './storage'
import { readPdf } from './supporting/files'
import { useRun } from './supporting/shared'
import type { StepProps } from './useNote'
import { fromPdf, named, replaceFile, sent, start, type Source } from './workflow'

type Opened = Awaited<ReturnType<typeof openPdf>> & { module: typeof import('./attestation/Editor'); generate: typeof generate }
const origins: Record<Source, string> = { portal: 'Gerado pelo Portal Danfe', arquivo: 'Arquivo escolhido por você', pasta: 'Aberto da pasta da nota' }
const cnpjText = (value: string) => value.replace(/^(\d{2})(\d{3})(\d{3})(\d{4})(\d{2})$/, '$1.$2.$3/$4-$5')

/** Etapa 1: confere a nota, escolhe onde salvar e posiciona os três atestos no PDF. */
export function InvoiceStep({ note, next, chooseRoot }: StepProps & { chooseRoot: () => Promise<string | undefined> }) {
  const { result, patch, username, folder } = note
  const { invoice, processed } = result
  const { busy, problem, setProblem, run } = useRun()
  const [supplier, setSupplier] = useState(() => result.name.slice(0, -String(invoice.numero).length - 1))
  // Sem fornecedor no PDF, o nome digitado vale também para o título do cartão e o envio.
  const [unnamed] = useState(!invoice.fornecedor)
  const [editor, setEditor] = useState<Opened>()
  const [operation, setOperation] = useState('')
  const [failed, setFailed] = useState('')
  useEffect(() => () => { if (editor) void editor.pdf.destroy() }, [editor])
  const done = sent(result)
  const fixed = named(result)
  // O PDF aberto da pasta já traz os atestos. Refazer por cima deles deixaria duas marcações.
  const stamped = !!processed && processed.pdf === result.files.pdf
  const choosing = !result.destination && !!result.choices?.length
  const supplied = supplierName(supplier).length > 1
  const Editor = editor?.module.default

  function rename(value: string) {
    setSupplier(value.toUpperCase())
    patch({ name: supplierName(value) + ' ' + invoice.numero, documentTitle: undefined, ...(unnamed ? { invoice: { ...invoice, fornecedor: value.trim().toUpperCase() } } : {}) })
  }

  async function open() {
    await run('Abrindo a nota…', async signal => {
      const [module, tools] = await Promise.all([import('./attestation/Editor'), import('./attestation/pdf')])
      const document = await tools.openPdf(result.files.pdf, signal)
      setFailed('')
      // A disposição anterior só serve se couber nas páginas do PDF aberto agora.
      if (result.draft?.fields.some(f => f.page > document.pages.length + Number(result.draft!.extra))) patch({ draft: undefined })
      setEditor({ ...document, module, generate: tools.generate })
    }, 60, 'A nota não abriu. Confira o PDF e tente de novo.')
  }

  async function confirm(layout: Layout) {
    if (!editor) return
    patch({ draft: layout })
    setFailed('')
    setOperation('Gerando o PDF com atestos…')
    try {
      const signal = AbortSignal.timeout(120000)
      const directory = await folder()
      const made = await editor.generate(result.files.pdf, editor.pdf, editor.pages, layout, signal)
      let warning = result.warning
      if (directory) {
        setOperation('Gravando os arquivos na pasta…')
        await saveAttestation(directory, result.name, result.key, { pdf: made.pdf, xml: result.files.xml }, signal)
        if (invoice.tracked) await saveReference(result.key, result.name + '.pdf').catch(() => { warning = 'Arquivos salvos. O nome do PDF não foi registrado no acompanhamento.' })
      } else for (const file of invoiceFiles(result.name, result.files, made.pdf)) download(file, file.name)
      remember(username, layout, editor.pages)
      patch({ processed: made, warning, downloads: !directory, ...(directory ? { saved: { folder: directory.name, pdf: true, xml: !!result.files.xml } } : {}) })
      setEditor(undefined)
    } catch (error) {
      setFailed(error instanceof Error && error.constructor === Error || error instanceof ApiError ? error.message : 'O PDF com atestos não foi gravado. Confira a pasta e tente de novo.')
    } finally { setOperation('') }
  }

  const regenerate = () => run('Buscando a nota no Portal Danfe…', async signal => {
    try {
      const { pdf, xml, ...found } = await capture(result.key, signal)
      patch(replaceFile(result, start(result.key, found, decode({ pdf, xml }), result.name, 'portal')))
    } catch (error) {
      signal.throwIfAborted()
      throw new Error((error instanceof ApiError ? error.message : 'O Portal Danfe não respondeu.') + ' O arquivo atual continua em uso.')
    }
  })
  const replace = (file: File) => run('Lendo o PDF escolhido…', async signal => {
    const bytes = await readPdf(file)
    const read = await readInvoicePdf(file, result.key, signal)
    patch({ ...replaceFile(result, fromPdf({ ...read, chave: read.chave ?? result.key }, bytes, file.name)), processed: await attested(bytes).catch(() => undefined) })
  })

  const due = dueDates(result)
  const facts: [string, string | undefined][] = [['Número e série', 'NF ' + invoice.numero + ' · Série ' + invoice.serie], ['CNPJ', cnpjText(invoice.cnpj)],
    ['Emissão', invoice.emissao ? date(invoice.emissao) : undefined], ['Total', invoice.valorTotal != null ? money(invoice.valorTotal) : undefined],
    ['Vencimento', due.length ? due.map(day => date(day)).join(', ') : undefined], ['Situação', invoice.situacao]]
  return <SectionPanel title="Preparar a nota para assinatura" description="Dois atestos e um recebimento no PDF da nota.">
    <div className="opme-body">
      {invoice.irregular && result.source !== 'pasta' && <Alert variant="destructive"><TriangleAlert aria-hidden="true" /><AlertTitle className="wrap-anywhere">
        Situação da nota: {invoice.situacao}. Confira a validade fiscal antes de usar os documentos.</AlertTitle></Alert>}
      <div className="opme-columns">
        <div className="opme-stack">
          <label className="opme-field">Nome do fornecedor nos arquivos<Input autoComplete="off" spellCheck={false} maxLength={60} value={supplier} disabled={!!busy || fixed} onChange={e => rename(e.target.value)} />
            {fixed ? <small>Os arquivos desta nota já usam este nome.</small> : !supplied && <small data-warning>O PDF não trouxe o fornecedor. Digite o nome para continuar.</small>}</label>
          {choosing && <fieldset className="opme-stack nf-folders" disabled={!!busy}>
            <legend>Onde salvar a NF {invoice.numero}?</legend>
            {(result.choices!.includes(result.name) ? result.choices! : [...result.choices!, '']).map(option => <label key={option} className="sd-option">
              <input type="radio" name="nf-destination" checked={result.selected === option} onChange={() => patch({ selected: option })} />
              <span>{option || 'Criar a pasta ' + result.name}</span></label>)}
            <small>Já há pasta com este número. Confira o fornecedor: os documentos dela também seguem para o cartão.</small>
          </fieldset>}
          <div className="nf-place"><p className="sd-caption">{result.destination ? 'Pasta: ' + result.destination.name
            : result.root ? 'Pasta padrão: ' + result.root.name + (choosing ? '' : '. O Fiora cria a pasta ' + result.name + ' ao salvar.')
            : canChoose ? 'Sem pasta escolhida, os arquivos são baixados pelo navegador.' : 'Este navegador não grava em pastas: os arquivos são baixados. Para salvar na pasta padrão, use o Chrome ou o Edge.'}</p>
            {canChoose && !result.destination && <Button type="button" size="sm" variant="ghost" disabled={!!busy} onClick={() => void chooseRoot().then(text => setProblem(text ?? ''))}><FolderOpen aria-hidden="true" />{result.root ? 'Trocar pasta' : 'Selecionar pasta'}</Button>}</div>
        </div>
        <dl className="sd-facts opme-facts">{facts.map(([label, value]) => <div key={label}><dt>{label}</dt><dd>{value ?? 'Não identificado'}</dd></div>)}</dl>
      </div>
      <div className="opme-done"><span><strong>{processed ? result.name + '.pdf' : result.fileName ?? 'NF ' + invoice.numero + '.pdf'}</strong>
        <small>{done ? 'Enviada para assinatura' : processed ? 'Com atestos, pronta para assinatura' : origins[result.source]}</small></span>
        <OpenFile file={new Blob([processed?.pdf ?? result.files.pdf], { type: 'application/pdf' })}>Ver PDF</OpenFile>
        {processed && <Button type="button" size="sm" variant="ghost" onClick={() => download(new Blob([processed.pdf], { type: 'application/pdf' }), result.name + '.pdf')}><Download aria-hidden="true" />Baixar PDF</Button>}
        {result.files.xml && <Button type="button" size="sm" variant="ghost" onClick={() => download(new Blob([result.files.xml!], { type: 'application/xml' }), result.name + '.xml')}><Download aria-hidden="true" />Baixar XML</Button>}
        {!done && <PickPdf pick={file => void replace(file)} disabled={!!busy} label="nota fiscal">Usar outro PDF</PickPdf>}
        {!done && result.source !== 'portal' && <Button type="button" size="sm" variant="ghost" disabled={!!busy} onClick={() => void regenerate()}><Globe aria-hidden="true" />Gerar no Portal Danfe</Button>}</div>
      <Progress busy={busy} problem={problem} note={result.warning ?? (stamped && !done ? 'Este PDF já tem os atestos. Para refazer, gere a nota no Portal Danfe ou use o PDF original.' : undefined)} />
      <div className="opme-actions">
        <Button variant={processed ? 'outline' : 'default'} disabled={done || stamped || !!busy || !supplied || (choosing && result.selected === undefined)} onClick={() => void open()}>
          {done ? <CircleCheck aria-hidden="true" /> : <Stamp aria-hidden="true" />}{done ? 'Atestos concluídos' : processed ? 'Refazer atestos' : 'Posicionar atestos'}</Button>
        <NextStep next={next} primary={!!processed || done}>Ir para assinatura</NextStep>
      </div>
    </div>
    {Editor && editor && <Editor pdf={editor.pdf} pages={editor.pages} username={username} step="Etapa 1 de 4" operation={operation} problem={failed}
      result={{ draft: result.draft, invoice: { numero: invoice.numero, serie: invoice.serie, fornecedor: invoice.fornecedor || supplier } }}
      cancel={layout => { patch({ draft: layout }); setEditor(undefined) }} confirm={layout => void confirm(layout)} />}
  </SectionPanel>
}
