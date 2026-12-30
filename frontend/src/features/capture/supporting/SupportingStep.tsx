import { useCallback, useEffect, useState } from 'react'
import { SectionPanel } from '@/components/fiora/shared'
import { Button } from '@/components/ui/button'
import { Skeleton } from '@/components/ui/skeleton'
import { driveStatus, type DriveStatus } from '@/api/drive'
import type { Person } from '@/api/autentique'
import { NextStep } from '@/features/opme/StepParts'
import { defaults, People } from '../signing/People'
import { quotationOf } from '../paymentTemplate'
import type { StepProps } from '../useNote'
import type { Result } from '../workflow'
import { QuotationSection, type SectionState } from './QuotationSection'
import { EntrySection } from './EntrySection'
import './supporting.css'

const email = /^[^\s@]+@[^\s@.]+(?:\.[^\s@.]+)+$/

// O responsável pelo recebimento da NF assina também a cotação e o comprovante de entrada.
function receiver(result: Result, list: Person[]) {
  return result.signing?.signers.find(p => p.field === 'RECEBIMENTO') ??
    result.receipt?.signers.find(s => s.person.field === 'RECEBIMENTO')?.person ?? defaults(list)[0]
}

/** Etapa 3: cotação e comprovante de entrada. Cada um é salvo e enviado por conta própria; nada aqui trava as outras etapas. */
export function SupportingStep({ note, next }: StepProps) {
  const { result, patch, username, settings: { data, error, retry }, registered, report, folder } = note
  const [drive, setDrive] = useState<DriveStatus | null>()
  const [signer, setSigner] = useState<Person>()
  const reportQuotation = useCallback((state: SectionState) => report('cotacao', state), [report])
  const reportEntry = useCallback((state: SectionState) => report('entrada', state), [report])
  useEffect(() => {
    const controller = new AbortController()
    driveStatus(controller.signal).then(setDrive).catch(() => { if (!controller.signal.aborted) setDrive(null) })
    return () => controller.abort()
  }, [])

  const person = signer ?? (data ? receiver(result, data.signers) : undefined)
  const issue = person && (!person.name.trim() || !email.test(person.email.trim())) ? 'Confira o nome e o e-mail do responsável pelo recebimento.' : ''
  const unavailable = !data ? undefined : !data.enabled ? 'A integração com o Autentique está desativada. Os documentos ainda podem ser salvos na pasta.'
    : !data.configured ? 'A credencial do Autentique não foi configurada. Os documentos ainda podem ser salvos na pasta.' : issue || undefined
  const sending = data && person ? { key: result.key, sandbox: data.sandbox,
    signer: { ...person, name: person.name.trim(), email: person.email.trim() } } : undefined
  const mismatch = data && result.receipt && result.receipt.sandbox !== data.sandbox
  const complete = !!registered && (['cotacao', 'entrada'] as const).every(kind => registered[kind]?.status === 'sent' || note.sections[kind].sent)
  return <SectionPanel title="Cotação e comprovante de entrada" description={'Cada um recebe só a assinatura do responsável pelo recebimento' + (data ? ' · ' + (data.sandbox ? 'Sandbox' : 'Produção') : '') + '.'}>
    <div className="opme-body">
      {mismatch && <p className="sd-caption sd-warning">A NF foi enviada em {result.receipt!.sandbox ? 'Sandbox' : 'Produção'}, mas o Autentique está em {data.sandbox ? 'Sandbox' : 'Produção'} agora.</p>}
      {error ? <div role="alert" className="flex flex-wrap items-center gap-2 text-sm">{error}<Button type="button" variant="outline" size="sm" onClick={retry}>Tentar de novo</Button></div>
        : !person ? <Skeleton className="opme-sk-field" aria-label="Carregando o responsável pelo recebimento" />
        : !complete && <People people={[person]} options={data?.signers ?? []} change={list => setSigner(list[0])} />}
      {registered === undefined ? <div className="opme-stack" role="status" aria-label="Carregando a etapa"><Skeleton className="opme-sk-block" /><Skeleton className="opme-sk-block" /></div> : <>
        <QuotationSection result={result} drive={drive} sending={sending} unavailable={unavailable} registered={registered.cotacao}
          quotation={quotationOf(result)} setQuotation={value => patch({ quotationNumber: value })} report={reportQuotation} folder={folder} />
        <EntrySection result={result} username={username} sending={sending} unavailable={unavailable}
          registered={registered.entrada} report={reportEntry} folder={folder} />
      </>}
      {result.card && (note.sections.cotacao.saved || note.sections.entrada.saved) && <p className="sd-caption">O cartão já existe. Use Sincronizar anexos na etapa Cartão no Trello para levar estes documentos.</p>}
      <NextStep next={next} primary={complete}>Ir para o cartão</NextStep>
    </div>
  </SectionPanel>
}
