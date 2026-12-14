import { useEffect, useState, type ReactNode } from 'react'
import { CircleCheck, Download, ExternalLink, FileCode2, FileText, TriangleAlert } from 'lucide-react'
import type { Result } from './workflow'
import { Steps } from './Processing'
import { Button } from '@/components/ui/button'
import { Card, CardContent, CardFooter } from '@/components/ui/card'
import { Alert, AlertTitle } from '@/components/ui/alert'
import { download, type Documents } from './documents'
import { complete, formats } from './storage'

export function usePdfUrl(data?: Documents['pdf']) {
  const [preview, setPreview] = useState<{ data: Documents['pdf']; url: string }>()
  useEffect(() => {
    if (!data) {
      setPreview(undefined)
      return
    }
    const url = URL.createObjectURL(new Blob([data], { type: 'application/pdf' }))
    setPreview({ data, url })
    return () => URL.revokeObjectURL(url)
  }, [data])
  return preview && preview.data === data ? preview.url : undefined
}

function PdfLink({ url, processed = false }: { url?: string; processed?: boolean }) {
  return <Button asChild variant="ghost" className="min-h-11">
    <a href={url} target="_blank" rel="noopener noreferrer" aria-label={processed ? 'Visualizar atestos em nova aba' : 'Visualizar PDF em nova aba'}>
      <ExternalLink />{processed ? 'Visualizar atestos' : 'Visualizar PDF'}
    </a>
  </Button>
}

export function CaptureResult({ result, processedUrl, children }: { result: Result; processedUrl?: string; children?: ReactNode }) {
  const { invoice, files, saved, name } = result
  const originalUrl = usePdfUrl(files.pdf)
  const done = saved && complete(saved)
  const fields = [
    ['CNPJ', invoice.cnpj.replace(/^(\d{2})(\d{3})(\d{3})(\d{4})(\d{2})$/, '$1.$2.$3/$4-$5')],
    ['Emissão', invoice.emissao.split('-').reverse().join('/')],
    ['Valor total', invoice.valorTotal.toLocaleString('pt-BR', { style: 'currency', currency: 'BRL' })],
    ['Situação', invoice.situacao],
  ]
  return <Card>
    <CardContent className="grid grid-cols-[minmax(0,1fr)] gap-4">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h2 className="m-0 min-w-0 text-base font-semibold wrap-anywhere">NF-e {invoice.numero} · Série {invoice.serie}</h2>
        <span role="status" className={'flex items-center gap-2 font-medium ' + (done ? 'text-(--action-ink)' : 'text-foreground')}>
          {done ? <><CircleCheck size={18} className={result.fromFolder ? undefined : 'fv-enter-icon'} />PDF e XML salvos</> : result.downloads ? 'Nota capturada' :
            saved ? 'Gravação incompleta' : 'Aguardando gravação'}
        </span>
      </div>
      {invoice.irregular && <Alert variant="destructive"><TriangleAlert /><AlertTitle>
        Situação da nota — {invoice.situacao}. Confira a validade fiscal antes de usar os documentos.
      </AlertTitle></Alert>}
      <dl className="m-0 grid grid-cols-[repeat(auto-fit,minmax(9.25rem,1fr))] gap-x-4 gap-y-3 [&_dd]:m-0">
        <div className="col-span-full"><dt className="text-muted-foreground">Fornecedor</dt>
          <dd className="font-semibold wrap-anywhere">{invoice.fornecedor}</dd></div>
        {fields.map(([label, value]) => <div key={label}>
          <dt className="text-muted-foreground">{label}</dt>
          <dd className="font-medium wrap-anywhere first-letter:uppercase">{value}</dd>
        </div>)}
      </dl>
      <Steps result={result} />
      {result.warning && <p role="status" className="m-0 wrap-anywhere">{result.warning}</p>}
      {children}
      {result.processed && <div className="flex flex-wrap items-center justify-between gap-2">
        <strong className="wrap-anywhere">{name}.pdf</strong>
        <span role="status">{result.downloads ? 'PDF com atestos gerado' : 'PDF com atestos salvo'}</span>
        <PdfLink url={processedUrl} processed />
        <Button variant="outline" onClick={() => download(new Blob([result.processed!.pdf], { type: 'application/pdf' }),
          name + '.pdf')}><Download />Baixar atestos</Button>
      </div>}
      {result.downloads && result.processed && <p className="m-0 text-sm" role="status">
        Confira os downloads do navegador. Se faltar algum arquivo, use o botão Baixar correspondente.
      </p>}
      <p className="m-0 wrap-anywhere text-muted-foreground">{result.downloads ? 'Nome dos arquivos' : 'Pasta'} · <strong className="font-medium text-foreground">{saved?.folder || result.selected || name}</strong></p>
      <div className="divide-y divide-border border-y border-border">
        {formats.filter(format => format !== 'pdf' || !result.processed).map(format => {
          const pdf = format === 'pdf'
          const Icon = pdf ? FileText : FileCode2
          return <div key={format} className="flex flex-wrap items-center justify-between gap-1 py-1">
            <div className="flex items-center gap-2"><Icon size={18} /><strong>{format.toUpperCase()}</strong>
              <span className="text-muted-foreground">{saved?.[format] ? 'Salvo' : result.downloads && result.processed ? 'Conferir download' : 'Pendente'}</span></div>
            <div className="ml-auto flex flex-wrap justify-end">
              {pdf && <PdfLink url={originalUrl} />}
              {(!pdf || result.fromFolder) && <Button variant="ghost" className="min-h-11" aria-label={'Baixar ' + format.toUpperCase()}
                onClick={() => download(new Blob([files[format]], { type: pdf ? 'application/pdf' : 'application/xml' }), name + '.' + format)}>
                <Download />Baixar
              </Button>}
            </div>
          </div>
        })}
      </div>
    </CardContent>
    {!invoice.originalFiscalVerificado && <CardFooter className="border-border text-sm text-muted-foreground">
      XML para consulta. O Fiora não verificou a assinatura digital nem o protocolo de autorização.
    </CardFooter>}
  </Card>
}
