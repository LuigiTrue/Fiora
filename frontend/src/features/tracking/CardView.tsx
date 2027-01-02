import { useCallback, useEffect, useRef, useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import { CircleCheck, CircleDashed, ExternalLink, FileSearch, Hourglass, RefreshCw } from 'lucide-react'
import { ApiError } from '@/api/client'
import { card as readCard, checkTask, type CardDocument, type InvoiceCardPage } from '@/api/tracking'
import { SectionPanel } from '@/components/fiora/shared'
import { PageActions } from '@/components/layout/PageActions'
import { useScreenName } from '@/components/layout/Trail'
import { Button } from '@/components/ui/button'
import { canChoose, destination, permitted } from '@/features/capture/destination'
import { Empty } from '@/features/home-dashboard/parts'
import { BackLink, Progress } from '@/features/opme/parts'
import { date, money, plural, stamp } from '@/lib/format'
import { CardSkeleton, CardStatusTag } from './cardParts'
import { InvoiceProducts } from './InvoiceProducts'
import { useVerification } from './useVerification'
import '@/features/capture/supporting/supporting.css'

const sources: Record<string, string> = { xml: 'XML anexado ao cartão', pdf: 'PDF anexado ao cartão', registro: 'Registro do Fiora' }

/**
 * Página de um cartão. O checklist é o do Trello: marcar aqui marca lá, e a página lê o cartão de novo quando a pessoa volta para
 * esta aba, para trazer o que mudou no Trello. As assinaturas só mudam pelo botão.
 */
export function CardView({ id, edit, username }: { id: string; edit: boolean; username: string }) {
  const [params] = useSearchParams()
  const [page, setPage] = useState<InvoiceCardPage>()
  const [problem, setProblem] = useState('')
  const [loading, setLoading] = useState(true)
  const [note, setNote] = useState('')
  const { busy, problem: failure, report, verify } = useVerification()
  const readAt = useRef(0)
  useScreenName(page?.card.number && 'NF ' + page.card.number)
  const back = new URLSearchParams(params)
  back.delete('cartao')

  const load = useCallback(async (signal?: AbortSignal) => {
    setLoading(true)
    try { const next = await readCard(id, signal); readAt.current = Date.now(); setPage(next); setProblem('') }
    catch (error) {
      if (signal?.aborted) return
      if (error instanceof ApiError && error.status === 404) setPage(undefined)
      setProblem(error instanceof ApiError ? error.message : 'O cartão não carregou. Confira a conexão e tente de novo.')
    } finally { if (!signal?.aborted) setLoading(false) }
  }, [id])
  useEffect(() => {
    const controller = new AbortController()
    void load(controller.signal)
    return () => controller.abort()
  }, [load])
  useEffect(() => {
    if (busy) return
    const returned = () => { if (!document.hidden && Date.now() - readAt.current > 5000) void load() }
    document.addEventListener('visibilitychange', returned)
    return () => document.removeEventListener('visibilitychange', returned)
  }, [busy, load])

  async function synchronize() {
    setNote('')
    // A autorização da pasta precisa do clique, antes de qualquer espera.
    const root = canChoose ? await destination(username).catch(() => undefined) : undefined
    const folder = root && await permitted(root).catch(() => false) ? root : undefined
    const result = await verify({ cardId: id, invoiceId: page?.invoiceId }, folder && (async signal => {
      const { syncDocuments } = await import('@/features/capture/syncDocuments')
      return syncDocuments(folder, { cardId: id }, signal, undefined, username).catch(error => {
        signal.throwIfAborted()
        return error instanceof ApiError ? error.message : 'Os documentos da pasta não foram copiados para o cartão. Tente de novo.'
      })
    }))
    setNote(result.note ?? '')
    await load()
  }

  if (!page && loading) return <><BackLink to={'?' + back}>Todos os cartões</BackLink><CardSkeleton /></>
  if (!page) return <div className="hd-page"><BackLink to={'?' + back}>Todos os cartões</BackLink>
    <section className="stk-panel"><Empty icon={FileSearch} title="Este cartão não abriu">{problem}</Empty>
      <div className="opme-actions" data-align="center"><Button variant="outline" onClick={() => void load()}>Tentar de novo</Button></div></section></div>

  const { card } = page
  const facts = [['Vencimento', card.due && date(card.due)], ['Valor', card.total != null && money(card.total)], ['Cotação', card.quote], ['Série', page.series],
    ['Emissão', page.issued && date(page.issued)], ['Nota identificada por', page.source ? sources[page.source] ?? page.source : 'Ainda não identificada']] as const
  const summary = report && [report.attached ? plural(report.attached, 'documento assinado anexado', 'documentos assinados anexados') + ' no Trello.' : 'Assinaturas verificadas. Nenhum anexo novo no Trello.', note].filter(Boolean).join(' ')
  return <div className="hd-page">
    <PageActions>
      {edit && <div className="card-check"><Button disabled={!!busy} onClick={() => void synchronize()}><RefreshCw aria-hidden="true" />{busy ? 'Sincronizando…' : 'Sincronizar assinaturas'}</Button>
        <small>{card.checkedAt ? 'Última verificação: ' + stamp(card.checkedAt) : 'Nenhuma verificação feita'}</small></div>}
      <Button variant="outline" asChild><a href={card.url} target="_blank" rel="noopener noreferrer"><ExternalLink aria-hidden="true" />Abrir no Trello</a></Button>
    </PageActions>
    <BackLink to={'?' + back}>Todos os cartões</BackLink>
    <SectionPanel title={card.supplier ?? card.title} description={card.number ? 'NF ' + card.number : 'Número da NF não identificado'} action={<CardStatusTag status={card.status} />}>
      <dl className="sd-facts card-facts">{facts.map(([name, value]) => <div key={name}><dt>{name}</dt><dd>{value || 'Sem registro'}</dd></div>)}</dl>
      {(busy || failure || problem || summary || card.problems.length > 0) && <div className="opme-body card-notes">
        <Progress busy={busy} problem={failure || problem} note={summary} />
        {!busy && (card.problems.length > 0 || !!report?.problems.length) && <ul className="opme-problems" aria-label="Avisos da verificação">
          {[...new Set([...card.problems, ...(report?.problems ?? []).filter(text => !card.problems.some(p => text.endsWith(p)))])].map(text => <li key={text}>{text}</li>)}</ul>}
      </div>}
    </SectionPanel>
    <SectionPanel title="Assinaturas" description="O documento só conta como assinado quando todos assinam.">
      <div className="card-docs">{card.documents.map(document => <Signatures key={document.kind} document={document} known={card.status !== 'verificar'} />)}</div>
    </SectionPanel>
    <div className="card-columns">
      <SectionPanel title="Checklist do cartão" description={page.tasks.length ? `${card.tasksDone} de ${plural(card.tasks, 'item concluído', 'itens concluídos')}` : undefined}>
        <Checklist page={page} edit={edit} locked={!!busy} change={setPage} reload={() => void load()} />
      </SectionPanel>
      <SectionPanel title="Produtos da nota">
        <div className="track opme-body">{page.invoiceId ? <InvoiceProducts id={page.invoiceId} edit={edit} />
          : <p className="sd-caption">{edit ? 'O Fiora ainda não tem a ficha desta nota. Use Sincronizar assinaturas para criar e registrar os produtos.' : 'O Fiora ainda não tem a ficha desta nota.'}</p>}</div>
      </SectionPanel>
    </div>
  </div>
}

const kindTitles: Record<string, string> = { nota: 'Nota fiscal', entrada: 'Entrada', cotacao: 'Cotação' }

function Signatures({ document, known }: { document: CardDocument; known: boolean }) {
  const signed = document.signers.filter(s => s.signed).length
  const state = document.status === 'assinado' ? 'Assinada por todos' : document.status === 'aguardando' ? `${signed} de ${plural(document.signers.length, 'assinatura')}`
    : document.status === 'conferir' ? 'Envio sem confirmação' : known ? 'Não enviada' : 'Não verificada'
  const caption = document.status === 'conferir' ? 'O Autentique não confirmou o envio. Confira na Captura.' : document.status === 'semenvio'
    ? known ? 'O Fiora não tem registro de envio para o Autentique.' : 'A nota deste cartão ainda não foi identificada.' : document.sentAt && 'Enviada em ' + stamp(document.sentAt)
  return <section aria-label={kindTitles[document.kind] ?? document.kind} data-tone={document.status === 'assinado' ? 'done' : document.status === 'aguardando' ? 'part' : 'none'}>
    <h3>{document.status === 'assinado' ? <CircleCheck size={16} aria-hidden="true" /> : document.status === 'aguardando' ? <Hourglass size={16} aria-hidden="true" /> : <CircleDashed size={16} aria-hidden="true" />}
      {kindTitles[document.kind] ?? document.kind}<small>{state}</small></h3>
    {document.signers.length > 0 && <ul>{document.signers.map((s, i) => <li key={s.id + i} data-signed={s.signed || undefined}>
      {s.signed ? <CircleCheck size={14} aria-hidden="true" /> : <CircleDashed size={14} aria-hidden="true" />}
      <span><strong>{s.name}</strong><small>{[s.role, s.signed ? 'assinou' : s.turn ? 'falta assinar' : 'assina depois do anterior'].filter(Boolean).join(' · ')}</small></span></li>)}</ul>}
    {caption && <p>{caption}</p>}
  </section>
}

function Checklist({ page, edit, locked, change, reload }: { page: InvoiceCardPage; edit: boolean; locked: boolean; change: (page: InvoiceCardPage) => void; reload: () => void }) {
  // O item já aparece marcado enquanto o Trello confirma; se ele recusar, volta ao que está no cartão.
  const [saving, setSaving] = useState<{ id: string; complete: boolean }>()
  const [problem, setProblem] = useState('')
  async function mark(id: string, complete: boolean) {
    if (saving) return
    setSaving({ id, complete })
    setProblem('')
    try { change(await checkTask(page.card.id, id, complete, AbortSignal.timeout(30000))) }
    catch (error) {
      setProblem(error instanceof ApiError ? error.message : 'O Trello não confirmou a marcação. Confira o item e tente de novo.')
      reload()
    } finally { setSaving(undefined) }
  }
  if (!page.tasks.length) return <div className="opme-body"><p className="sd-caption">O cartão não tem checklist no Trello.</p></div>
  return <div className="opme-body" aria-busy={!!saving}>
    {[...new Set(page.tasks.map(t => t.checklist))].map(name => <fieldset key={name} className="card-tasks" disabled={!edit || locked}>
      <legend>{name}</legend>
      {page.tasks.filter(t => t.checklist === name).map(task => { const complete = saving?.id === task.id ? saving.complete : task.complete
        return <label key={task.id} className="opme-check"><input type="checkbox" checked={complete} aria-disabled={!!saving || undefined} onChange={e => void mark(task.id, e.target.checked)} />
          <span data-done={complete || undefined}>{task.name}</span></label> })}
    </fieldset>)}
    <Progress busy={saving && 'Gravando no Trello…'} problem={problem} note={edit ? undefined : 'Seu perfil só consulta o checklist.'} />
  </div>
}
