import { useState } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { Tabs } from 'radix-ui'
import { CircleCheck, CircleDashed, ExternalLink, FileCheck2, FolderSearch, Landmark, TriangleAlert } from 'lucide-react'
import type { OpmeKind, OpmeProcess } from '@/api/opme'
import { SectionPanel } from '@/components/fiora/shared'
import { Alert, AlertDescription, AlertTitle } from '@/components/ui/alert'
import { Button } from '@/components/ui/button'
import { PageTabList } from '@/components/ui/PageTabList'
import type { Destination } from '@/features/capture/destination'
import { Empty } from '@/features/home-dashboard/parts'
import { date } from '@/lib/format'
import { CardStep } from './CardStep'
import { DocumentsStep } from './DocumentsStep'
import { InvoiceStep } from './InvoiceStep'
import { SigningStep } from './SigningStep'
import { ProcessSkeleton } from './OpmeSkeleton'
import { kindLabels, kinds, monthKey, monthLabel } from './names'
import { useScreenName } from '@/components/layout/Trail'
import { BackLink, FolderNotice, Progress, StageList, StatusTag, type Stage } from './parts'
import { firstPending, rowsOf, type Row } from './rows'
import type { FolderState } from './useFolder'
import { useProcess } from './useProcess'
import type { StepProps } from './StepParts'
import type { YearState } from './useYear'

const tabs = [{ id: 'nota', label: '1. Nota fiscal' }, { id: 'documentos', label: '2. Documentos' }, { id: 'cartao', label: '3. Cartão no Trello' }, { id: 'assinaturas', label: '4. Assinaturas' }]

export function ProcessView({ username, state, root, data, id, year, month }: { username: string; state: FolderState; root?: Destination; data: YearState; id: string; year: number; month: number }) {
  const back = '?mes=' + monthKey(year, month)
  // A lista é relida em segundo plano; a pasta aberta fica com a primeira leitura para não perder o que está em andamento.
  const [row, setRow] = useState<Row>()
  const found = rowsOf(data.months?.find(m => m.month === month), data.records.filter(p => p.month === month)).find(r => r.id === id)
  if (!row && found && !data.loading) setRow(found)
  const waiting = state.access === 'verificando' || data.loading
  return <div className="hd-page">
    <BackLink to={back}>{monthLabel(year, month)}</BackLink>
    <FolderNotice state={state} purpose="O Fiora precisa dela para abrir os documentos do paciente." />
    {row ? <Process key={row.id + (root ? '1' : '0')} username={username} root={root} row={row} year={year} month={month} back={back} />
      : waiting ? <ProcessSkeleton /> : <section className="stk-panel"><Empty icon={FolderSearch} title={'Esta pasta não está em ' + monthLabel(year, month).toLowerCase()}>
        {data.problem ?? 'Ela pode ter sido renomeada ou movida. Volte para a lista do mês e abra de novo.'}</Empty></section>}
  </div>
}

function Process({ username, root, row, year, month, back }: { username: string; root?: Destination; row: Row; year: number; month: number; back: string }) {
  const flow = useProcess({ root, year, month, row })
  const { process, opened, notices, elsewhere } = flow
  // Só o número: o nome do paciente não vai para o caminho, que fica guardado no navegador.
  useScreenName(flow.number && 'Processo da NF ' + flow.number)
  const [params, setParams] = useSearchParams()
  const [initial] = useState(() => firstPending(row.process))
  const [accepted, setAccepted] = useState(false)
  const step = tabs.find(t => t.id === params.get('etapa'))?.id ?? initial
  const go = (value: string) => setParams(old => { const next = new URLSearchParams(old); next.set('etapa', value); return next }, { replace: true })
  const tracing = !!flow.key && !process && !notices && !accepted
  const registered = !accepted && !process && (!!elsewhere || !!notices?.length)
  const props = (following?: string): StepProps => ({ flow, username, next: following ? () => go(following) : undefined })

  if ((flow.reading && !opened) || (flow.reading && !flow.invoice && !process) || tracing) return <ProcessSkeleton />
  return <>
    <SectionPanel title={flow.patient} description={[process?.surgery ?? flow.invoice?.surgery ? 'Procedimento em ' + date((process?.surgery ?? flow.invoice?.surgery)!) : flow.day && 'Dia ' + flow.day,
      flow.number && 'NF ' + flow.number, flow.supplier].filter(Boolean).join(' · ')}
      action={<div className="opme-selects"><StatusTag status={process?.status ?? 'naoiniciado'} />
        {process?.card && <Button size="sm" variant="outline" asChild><a href={process.card.url} target="_blank" rel="noopener noreferrer"><ExternalLink aria-hidden="true" />Abrir cartão</a></Button>}</div>}>
      <Documents process={process} />
      {(flow.problem || (root && opened && !opened.dir)) && <div className="opme-body"><Progress problem={flow.problem || 'A pasta “' + row.folder + '” não foi localizada. Ela pode ter sido renomeada ou movida.'} />
        <div><Button variant="outline" size="sm" onClick={flow.retry}>Abrir de novo</Button></div></div>}
    </SectionPanel>

    {registered ? <Alert><TriangleAlert aria-hidden="true" />
      <AlertTitle>Já há um registro desta nota. Deseja continuar?</AlertTitle>
      <AlertDescription>
        {elsewhere && <p>A NF {elsewhere.number} está no processo da pasta “{elsewhere.folder}”, em {monthLabel(elsewhere.year, elsewhere.month).toLowerCase()}. Continuar traz o processo para esta pasta.</p>}
        {notices?.map(text => <p key={text}>{text}</p>)}
        <div className="opme-actions"><Button variant="outline" asChild><Link to={back}>Voltar para o mês</Link></Button>
          <Button onClick={() => setAccepted(true)}>Continuar processo</Button></div>
      </AlertDescription></Alert>
      : <Tabs.Root className="opme-steps" value={step} onValueChange={go}>
        <PageTabList label="Etapas do processo" tabs={tabs} />
        <Tabs.Content value="nota"><InvoiceStep {...props('documentos')} /></Tabs.Content>
        <Tabs.Content value="documentos"><DocumentsStep {...props('cartao')} /></Tabs.Content>
        <Tabs.Content value="cartao"><CardStep {...props('assinaturas')} /></Tabs.Content>
        <Tabs.Content value="assinaturas"><SigningStep {...props()} /></Tabs.Content>
      </Tabs.Root>}
  </>
}

/** Os cinco anexos do cartão, com o ponto em que cada um está. */
function Documents({ process }: { process?: OpmeProcess }) {
  function stateOf(kind: OpmeKind): Omit<Stage, 'id' | 'label'> {
    const doc = process?.documents.find(d => d.kind === kind)
    if (kind === 'boleto' && !doc?.name && process?.payment) return { text: 'Dados na descrição', tone: 'done', Icon: Landmark }
    if (doc?.sent && doc.signers > 0 && doc.signed >= doc.signers) return { text: doc.attached ? 'Assinado, no cartão' : 'Assinado, falta anexar', tone: doc.attached ? 'done' : 'part', Icon: doc.attached ? CircleCheck : FileCheck2 }
    if (doc?.sent) return { text: `Assinaturas: ${doc.signed} de ${doc.signers}`, tone: 'part', Icon: FileCheck2 }
    if (doc?.attached && (kind === 'nota' || kind === 'entrada')) return { text: 'No cartão, sem assinatura', tone: 'part', Icon: FileCheck2 }
    if (doc?.name) return { text: doc.attached ? 'No cartão' : 'Na pasta', tone: doc.attached ? 'done' : 'part', Icon: doc.attached ? CircleCheck : FileCheck2 }
    return { text: 'Pendente', tone: 'none', Icon: CircleDashed }
  }
  return <StageList label="Documentos do cartão" stages={kinds.map(kind => ({ id: kind, label: kindLabels[kind], ...stateOf(kind) }))} />
}
