import { useCallback, useState, type FormEvent } from 'react'
import { ExternalLink, FileUp, FolderSync } from 'lucide-react'
import { closeSolicitation, readSolicitations, sweepSolicitations, uploadSolicitation, type Solicitation,
  type SolicitationOverview } from '@/api/solicitations'
import { Button } from '@/components/ui/button'
import { Dialog, DialogClose, DialogContent, DialogDescription, DialogTitle, DialogTrigger } from '@/components/ui/dialog'
import { Input } from '@/components/ui/input'
import { Skeleton } from '@/components/ui/skeleton'
import { SegmentedChoice } from '@/components/shared/SegmentedChoice'
import { useNotifications } from '@/components/layout/Notifications'
import { date, qty, Table } from '@/features/stock/presentation'
import { useServiceRead } from '@/lib/useServiceRead'
import { money } from '@/lib/format'

/** Último preço como o Soul MV imprime: comprimidos chegam a 4 casas (R$ 0,0270). */
const unitPrice = (value: number) => value.toLocaleString('pt-BR', { style: 'currency', currency: 'BRL', minimumFractionDigits: 2, maximumFractionDigits: 4 })

type View = 'open' | 'all'
const statusNames: Record<string, string> = { Aberta: 'Em aberto', Parcial: 'Entrega parcial', Entregue: 'Entregue', Encerrada: 'Encerrada' }
const plural = (n: number, one: string, many: string) => `${n} ${n === 1 ? one : many}`
const when = (iso: string) => new Date(iso).toLocaleString('pt-BR', { dateStyle: 'short', timeStyle: 'short' })

function Upload({ done }: { done: () => Promise<void> }) {
  const [open, setOpen] = useState(false)
  const [file, setFile] = useState<File>()
  const [quotation, setQuotation] = useState('')
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)
  const { notify } = useNotifications()
  async function submit(event: FormEvent) {
    event.preventDefault()
    if (!file) return
    setBusy(true)
    setError('')
    try {
      const result = await uploadSolicitation(file, quotation)
      setOpen(false)
      notify(result.message)
      await done()
    } catch (e) { setError(e instanceof Error ? e.message : 'O PDF não foi lido. Tente de novo.') }
    finally { setBusy(false) }
  }
  return <Dialog open={open} onOpenChange={next => { setOpen(next); if (next) { setFile(undefined); setQuotation(''); setError('') } }}>
    <DialogTrigger asChild><Button variant="outline" size="sm"><FileUp />Enviar PDF</Button></DialogTrigger>
    <DialogContent className="kit-dialog"><DialogTitle>Enviar solicitação de compra</DialogTitle>
      <DialogDescription>Use quando o arquivo não estiver na pasta da cotação no Drive. É o relatório de solicitação de compra gerado no Soul MV, em PDF.</DialogDescription>
      <form className="kit-form" onSubmit={submit}><fieldset disabled={busy} className="poc-form">
        <label className="kit-field">Arquivo PDF<Input required type="file" accept="application/pdf,.pdf" onChange={e => setFile(e.target.files?.[0])} /></label>
        <label className="kit-field">Cotação<Input required inputMode="numeric" maxLength={7} pattern="[0-9]{7}" placeholder="7 dígitos" value={quotation}
          onChange={e => setQuotation(e.target.value.replace(/[^0-9]/g, ''))} aria-describedby="sol-quote-help" />
          <small id="sol-quote-help" className="po-caption">O relatório do Soul MV não traz a cotação. Informe os 7 dígitos para a NF da cotação encontrar esta solicitação.</small></label>
        {error && <p role="alert" className="kit-error">{error}</p>}
        <footer className="kit-actions"><DialogClose asChild><Button type="button" variant="outline">Cancelar</Button></DialogClose>
          <Button type="submit" disabled={!file}>{busy ? 'Lendo o PDF…' : 'Ler e guardar'}</Button></footer>
      </fieldset></form>
    </DialogContent></Dialog>
}

function Close({ item, done }: { item: Solicitation; done: () => Promise<void> }) {
  const { notify } = useNotifications()
  async function toggle() {
    try {
      await closeSolicitation(item.id, !item.closed)
      notify(item.closed ? `Solicitação ${item.number} reaberta.` : `Solicitação ${item.number} encerrada. O saldo dela sai da lista de abertas.`)
      await done()
    } catch (e) { notify(e instanceof Error ? e.message : 'Não deu certo. Tente de novo.') }
  }
  if (item.closed) return <Button variant="ghost" size="sm" onClick={() => void toggle()}>Reabrir</Button>
  return <Dialog><DialogTrigger asChild><Button variant="ghost" size="sm">Encerrar</Button></DialogTrigger>
    <DialogContent><DialogTitle>Encerrar a solicitação {item.number}?</DialogTitle>
      <DialogDescription>Use quando o saldo não vier mais, como um item cancelado no Soul MV. Ela sai da lista de abertas, mas as NFs já conferidas continuam registradas.</DialogDescription>
      <footer className="kit-actions"><DialogClose asChild><Button variant="outline">Manter aberta</Button></DialogClose>
        <DialogClose asChild><Button onClick={() => void toggle()}>Encerrar</Button></DialogClose></footer>
    </DialogContent></Dialog>
}

function Card({ item, editable, done }: { item: Solicitation; editable: boolean; done: () => Promise<void> }) {
  const pending = item.lines.filter(l => l.pending).length
  const title = `Solicitação ${item.number}`
  return <article className="sol-card" aria-labelledby={`sol-${item.id}`}>
    <header className="sol-head">
      <div>
        <h4 id={`sol-${item.id}`}>{title}{item.quotation && <span className="sol-quote"> · cotação {item.quotation}</span>}</h4>
        <p className="stk-code">{[item.issuedOn && 'Emitida em ' + date(item.issuedOn), item.deadline && 'entrega até ' + date(item.deadline),
          item.requester, item.reason, plural(item.lines.length, 'item', 'itens') + (pending && pending < item.lines.length ? `, ${pending} com saldo` : ''),
          item.total != null && money(item.total)].filter(Boolean).join(' · ')}</p>
        {item.mvStatus && <p className="stk-code">No Soul MV, ao imprimir: {item.mvStatus.toLowerCase()}</p>}
      </div>
      <span className="poc-status" data-status={item.status}>{statusNames[item.status] ?? item.status}</span>
    </header>
    <Table title={'Itens da ' + title} columns={['Produto', 'Solicitado', 'Entregue', 'Falta']} numeric={[1, 2, 3]}>
      {item.lines.map(l => <tr key={l.id} data-pending={l.pending || undefined}>
        <th scope="row"><strong>{l.description}</strong><small className="stk-code">{[l.code, l.abc && 'classe ' + l.abc, l.unit && 'em ' + l.unit].filter(Boolean).join(' · ')}</small>
          {l.lastSupplier && <small className="stk-code">Última compra: {l.lastSupplier}{l.lastPrice != null && ', ' + unitPrice(l.lastPrice) + ' cada'}
            {l.lastPurchaseOn && ' em ' + date(l.lastPurchaseOn)}</small>}</th>
        <td data-label="Solicitado" className="numeric">{qty(l.quantity)}</td>
        <td data-label="Entregue" className="numeric">{qty(l.delivered)}</td>
        <td data-label="Falta" className="numeric">{l.missing > 0 ? qty(l.missing) : '—'}</td>
      </tr>)}
    </Table>
    <footer className="sol-foot">
      <p className="stk-code">{item.invoices.length === 0 ? 'Nenhuma NF conferida ainda.'
        : 'NFs conferidas: ' + item.invoices.map(i => `${i.number} (${i.supplier}${i.outside ? `, ${plural(i.outside, 'item', 'itens')} fora da solicitação` : ''})`).join('; ')}
        {item.warning && <><br />{item.warning}</>}</p>
      <div className="sol-actions">
        {item.fileUrl ? <Button asChild variant="ghost" size="sm"><a href={item.fileUrl} target="_blank" rel="noopener noreferrer"><ExternalLink />Abrir no Drive</a></Button>
          : <span className="stk-code">{item.source} · {item.fileName}</span>}
        {editable && <Close item={item} done={done} />}
      </div>
    </footer>
  </article>
}

function Loading() {
  return <section className="poc-block" aria-busy="true"><span className="sr-only">Juntando as solicitações de compra…</span>
    <Skeleton className="poc-sk-title" />{[1, 2, 3].map(i => <Skeleton key={i} className="po-sk-row" />)}</section>
}

/** Solicitações de compra do Soul MV lidas das pastas de cotação, com o que as NFs já entregaram de cada item. */
export function Solicitations() {
  const [view, setView] = useState<View>('open')
  const read = useCallback((signal: AbortSignal) => readSolicitations(view === 'all', signal), [view])
  const { data: first, loading, error, retry } = useServiceRead(read)
  const [fresh, setFresh] = useState<{ view: View; data: SolicitationOverview }>()
  const [sweeping, setSweeping] = useState(false)
  const { notify } = useNotifications()
  const data = fresh?.view === view ? fresh.data : first
  async function reload() {
    try { setFresh({ view, data: await readSolicitations(view === 'all') }) }
    catch { retry() }
  }
  async function sweep() {
    setSweeping(true)
    try { notify((await sweepSolicitations()).message); await reload() }
    catch (e) { notify(e instanceof Error ? e.message : 'O Drive não respondeu. Tente de novo em instantes.') }
    finally { setSweeping(false) }
  }
  if (loading && !data) return <Loading />
  if (error || !data) return <section className="poc-block"><p role="alert">Falha ao consultar as solicitações de compra. {error}</p>
    <Button onClick={retry}>Tentar novamente</Button></section>
  const { scan } = data
  return <section className="poc-block" aria-labelledby="sol-title">
    <header className="po-panel-head"><div><h3 id="sol-title">Solicitações de compra em aberto</h3>
      <p className="po-caption">Lidas do relatório do Soul MV que fica na pasta de cada cotação no Drive. Cada NF conferida na criação do cartão abate o que entregou; o que falta aparece aqui até a solicitação fechar.</p>
      <p className="po-caption">{scan.driveReady ? `${scan.scanned} de ${scan.folders} pastas de cotação lidas` + (scan.lastScan ? ` · última leitura ${when(scan.lastScan)}` : '')
        : 'Google Drive desconectado: as pastas não estão sendo lidas. Envie o PDF ou conecte o Drive em Configurações.'}</p></div>
      <div className="sol-actions">
        {data.editable && scan.driveReady && <Button variant="outline" size="sm" disabled={sweeping} onClick={() => void sweep()}>
          <FolderSync />{sweeping ? 'Lendo as pastas…' : 'Ler pastas agora'}</Button>}
        {data.editable && <Upload done={reload} />}
      </div>
    </header>
    <SegmentedChoice legend="Mostrar" hideLegend size="sm" value={view} onChange={setView}
      options={[{ value: 'open', label: 'Em aberto' }, { value: 'all', label: `Todas (${data.total})` }]} />
    {data.solicitations.length === 0
      ? <p className="stk-empty">{data.total === 0 ? 'Nenhuma solicitação guardada ainda. Elas chegam com a leitura das pastas de cotação.'
        : 'Nenhuma solicitação em aberto. Tudo que foi pedido já chegou ou foi encerrado.'}</p>
      : <div className="sol-list">{data.solicitations.map(s => <Card key={s.id} item={s} editable={data.editable} done={reload} />)}</div>}
  </section>
}
