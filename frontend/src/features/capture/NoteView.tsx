import { useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import { Tabs } from 'radix-ui'
import { ArrowLeft, CircleCheck, CircleDashed, ExternalLink, FileCheck2 } from 'lucide-react'
import type { SupportingKind } from '@/api/supporting'
import { SectionPanel } from '@/components/fiora/shared'
import { Button } from '@/components/ui/button'
import { PageTabList } from '@/components/ui/PageTabList'
import { Progress, StageList, type Stage } from '@/features/opme/parts'
import { CardStep, ExistingCard } from './CardStep'
import { InvoiceStep } from './InvoiceStep'
import { SigningStep } from './SigningStep'
import { SupportingStep } from './supporting/SupportingStep'
import { useNote, type NoteState } from './useNote'
import { firstPending, sent, steps, type Result, type StepId } from './workflow'

const tabs = steps.map(({ id, label }) => ({ id, label }))

/** Nota aberta na Captura: situação dos documentos e as quatro etapas, com passagem livre entre elas. */
export function NoteView({ result, patch, username, leave, chooseRoot }: {
  result: Result; patch: (change: Partial<Result>) => void; username: string; leave: () => void; chooseRoot: () => Promise<string | undefined> }) {
  const note = useNote(result, patch, username)
  const { card } = note
  const [params, setParams] = useSearchParams()
  const [initial] = useState(() => firstPending(result))
  const step: StepId = steps.find(s => s.id === params.get('etapa'))?.id ?? initial
  // Uma etapa visitada continua montada: sair dela não perde o que foi preenchido nem interrompe um envio.
  const [visited, setVisited] = useState<StepId[]>([step])
  if (!visited.includes(step)) setVisited([...visited, step])
  const go = (value: string) => setParams(old => { const next = new URLSearchParams(old); next.set('etapa', value); return next }, { replace: true })
  const panel = (id: StepId) => ({ value: id, forceMount: visited.includes(id) || undefined, className: 'data-[state=inactive]:hidden' }) as const

  return <div className="hd-page">
    <button type="button" className="opme-back" onClick={leave}><ArrowLeft size={15} aria-hidden="true" />Buscar outra nota</button>
    <SectionPanel title={result.invoice.fornecedor || 'Fornecedor não identificado'} description={'NF ' + result.invoice.numero + ' · Série ' + result.invoice.serie}
      action={result.card && step !== 'cartao' && <Button size="sm" variant="outline" asChild><a href={result.card.url} target="_blank" rel="noopener noreferrer"><ExternalLink aria-hidden="true" />Abrir cartão</a></Button>}>
      <StageList label="Andamento da nota" stages={stagesOf(note)} />
      {/* A etapa do cartão mostra o próprio andamento. */}
      {step !== 'cartao' && card.busy && <div className="opme-body"><Progress busy={card.busy} /></div>}
    </SectionPanel>
    {card.asking && step !== 'cartao' && <ExistingCard card={card} accept={() => { card.accept(); go('cartao') }} />}
    <Tabs.Root className="opme-steps" value={step} onValueChange={go}>
      <PageTabList label="Etapas da nota" tabs={tabs} />
      <Tabs.Content {...panel('nota')}><InvoiceStep note={note} chooseRoot={chooseRoot} next={() => go('assinatura')} /></Tabs.Content>
      <Tabs.Content {...panel('assinatura')}><SigningStep note={note} next={() => go('documentos')} /></Tabs.Content>
      <Tabs.Content {...panel('documentos')}><SupportingStep note={note} next={() => go('cartao')} /></Tabs.Content>
      <Tabs.Content {...panel('cartao')}><CardStep note={note} /></Tabs.Content>
    </Tabs.Root>
  </div>
}

function stagesOf({ result, registered, sections, card }: NoteState): Stage[] {
  const state = (text: string, tone: Stage['tone']) => ({ text, tone, Icon: tone === 'done' ? CircleCheck : tone === 'part' ? FileCheck2 : CircleDashed })
  const support = (kind: SupportingKind) => registered?.[kind]?.status === 'sent' || sections[kind].sent ? state('Enviada para assinatura', 'done') : sections[kind].saved ? state('Salva, sem envio', 'part') : state('Pendente', 'none')
  return [
    { id: 'nota', label: 'Nota fiscal', ...(sent(result) ? state('Enviada para assinatura', 'done') : result.processed ? state('Com atestos, falta enviar', 'part') : state('Sem atestos', 'none')) },
    { id: 'cotacao', label: 'Cotação', ...support('cotacao') },
    { id: 'entrada', label: 'Entrada', ...support('entrada') },
    { id: 'cartao', label: 'Cartão no Trello', ...(result.card ? state(card.partial ? 'Falta o checklist' : 'Vinculado', card.partial ? 'part' : 'done') : card.asking && card.plan?.card ? state('Já existe um cartão', 'part') : state('Pendente', 'none')) },
  ]
}
