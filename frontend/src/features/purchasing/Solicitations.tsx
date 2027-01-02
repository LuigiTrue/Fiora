import { useCallback, useEffect, useState, type FormEvent } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { CalendarRange, ExternalLink, FileUp, FolderSync, Truck } from 'lucide-react'
import { closeSolicitation, quotationsLabel, solicitationStatus, readSolicitations, searchSolicitations, sweepPeriod, sweepSolicitations, uploadSolicitation, type MissingSolicitation, type Solicitation,
  type SolicitationOverview, type SolicitationProductSearch } from '@/api/solicitations'
import { Button } from '@/components/ui/button'
import { Dialog, DialogClose, DialogContent, DialogDescription, DialogTitle, DialogTrigger } from '@/components/ui/dialog'
import { Input } from '@/components/ui/input'
import { Skeleton } from '@/components/ui/skeleton'
import { PeriodFilter } from '@/components/shared/PeriodFilter'
import { SegmentedChoice } from '@/components/shared/SegmentedChoice'
import { useNotifications } from '@/components/layout/Notifications'
import { SearchField } from '@/features/home-dashboard/parts'
import { brasiliaDay } from '@/features/imports/model'
import { date, Table } from '@/features/stock/presentation'
import { useProductScope, useScoped } from '@/lib/useProductScope'
import { useServiceRead } from '@/lib/useServiceRead'
import { useLatest } from '@/lib/useLatest'
import { lastMonths, periodOf, writePeriod, type Period } from '@/lib/period'
import { deliveriesHref } from '@/modules'
import { money, unitPrice, plural, stamp } from '@/lib/format'
import { Quantity } from '@/components/shared/Quantity'
import { MatchTable } from './SolicitationParts'
import { SolicitationUpload } from './SolicitationUpload'
import '@/features/home-dashboard/home.css'

type View = 'open' | 'all'
const statusNames = solicitationStatus

function Upload({ done }: { done: () => Promise<void> }) {
  const { notify } = useNotifications()
  return <SolicitationUpload trigger={<Button variant="outline" size="sm"><FileUp />Enviar PDF</Button>} title="Enviar PDF da SC ou da cotação"
    description="Use quando o arquivo não estiver na pasta da cotação no Drive. O relatório da cotação traz o prazo de entrega."
    send={async (file, quotation) => { notify((await uploadSolicitation(file, quotation)).message); await done() }} />
}

const missingShown = 10
const notesShown = 3

/** SCs citadas nos comprovantes de entrada da Captura que o Fiora ainda não tem: sem elas, a entrega fica sem acompanhamento. */
function Missing({ items, editable, done }: { items: MissingSolicitation[]; editable: boolean; done: () => Promise<void> }) {
  const [all, setAll] = useState(false)
  const { notify } = useNotifications()
  if (items.length === 0) return null
  const send = (expected: string) => async (file: File, quotation: string) => {
    const result = await uploadSolicitation(file, quotation)
    notify(result.numbers.includes(expected) ? result.message : `${result.message} A SC ${expected} continua fora: o PDF era de outra.`)
    await done()
  }
  return <section className="sol-missing" aria-labelledby="sol-missing">
    <header className="po-panel-head"><div><h3 id="sol-missing">SCs não importadas</h3>
      <p className="po-caption">Citadas em entradas de NF e ainda fora do Fiora. Gere o PDF no Soul MV pelo código e importe aqui.</p></div>
      <strong>{plural(items.length, 'SC', 'SCs')}</strong></header>
    <Table title="SCs não importadas" columns={['Código da SC', 'Entradas que citam a SC', <span className="sr-only">Importar</span>]}>
      {(all ? items : items.slice(0, missingShown)).map(s => <tr key={s.number}>
        <th scope="row" className="font-mono">{s.number}</th>
        <td data-label="Entradas que citam a SC">{s.invoices.slice(0, notesShown).map(n => <span key={n.number + n.entryCode} className="sol-missing-note">NF {n.number}{n.supplier && ' · ' + n.supplier}
          {(n.entryCode || n.registeredBy) && <small className="stk-code">{[n.entryCode && 'Entrada ' + n.entryCode, n.registeredBy].filter(Boolean).join(' · ')}</small>}</span>)}
          {s.invoices.length > notesShown && <small className="stk-code">e mais {plural(s.invoices.length - notesShown, 'nota', 'notas')}</small>}</td>
        <td className="sol-missing-go">{editable && <SolicitationUpload trigger={<Button variant="outline" size="sm" aria-label={'Importar PDF da SC ' + s.number}><FileUp />Importar PDF</Button>}
          title={'Importar a SC ' + s.number} description={`Gere o relatório da SC ${s.number} no Soul MV e envie o PDF.`} send={send(s.number)} />}</td>
      </tr>)}
    </Table>
    {!all && items.length > missingShown && <Button variant="outline" size="sm" onClick={() => setAll(true)}>Mostrar mais {items.length - missingShown}</Button>}
  </section>
}

/** Lê do Drive as solicitações salvas num período: para buscar as antigas ou repor o que a varredura ainda não alcançou. */
function DrivePeriod({ done }: { done: () => Promise<void> }) {
  const today = brasiliaDay()
  const [open, setOpen] = useState(false)
  const [range, setRange] = useState({ from: today.slice(0, 8) + '01', to: today })
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)
  const { notify } = useNotifications()
  async function submit(event: FormEvent) {
    event.preventDefault()
    setBusy(true)
    setError('')
    try {
      const result = await sweepPeriod(range.from, range.to)
      setOpen(false)
      notify(result.message)
      await done()
    } catch (e) { setError(e instanceof Error ? e.message : 'O Drive não respondeu. Tente de novo em instantes.') }
    finally { setBusy(false) }
  }
  return <Dialog open={open} onOpenChange={next => { if (!busy) { setOpen(next); setError('') } }}>
    <DialogTrigger asChild><Button variant="outline" size="sm"><CalendarRange />Atualizar por período</Button></DialogTrigger>
    <DialogContent className="kit-dialog"><DialogTitle>Atualizar por período</DialogTitle>
      <DialogDescription>Lê os PDFs salvos nas pastas de cotação no período. Até 93 dias por vez.</DialogDescription>
      <form className="kit-form" onSubmit={submit}><fieldset disabled={busy} className="poc-form">
        <div className="poc-pair">
          <label className="kit-field">De<Input required type="date" max={range.to} value={range.from} onChange={e => setRange({ ...range, from: e.target.value })} /></label>
          <label className="kit-field">Até<Input required type="date" min={range.from} max={today} value={range.to} onChange={e => setRange({ ...range, to: e.target.value })} /></label>
        </div>
        <small className="po-caption">Vale o dia em que o PDF foi salvo no Drive. Com muitas pastas, repita até tudo ser lido.</small>
        {error && <p role="alert" className="kit-error">{error}</p>}
        <footer className="kit-actions"><DialogClose asChild><Button type="button" variant="outline">Cancelar</Button></DialogClose>
          <Button type="submit">{busy ? 'Lendo o Drive…' : 'Ler o período'}</Button></footer>
        {busy && <p role="status" className="po-caption">Procurando os arquivos do período. Pode levar alguns minutos.</p>}
      </fieldset></form>
    </DialogContent></Dialog>
}

/** Busca de produto nas solicitações guardadas, por código (com ou sem zeros à esquerda) ou descrição. */
function useProductSearch(text: string) {
  const [state, setState] = useState<{ term: string; result?: SolicitationProductSearch; error?: string }>({ term: '' })
  const term = text.trim()
  useEffect(() => {
    if (term.length < 2) return
    const controller = new AbortController()
    const timer = setTimeout(() => {
      searchSolicitations({ text: term }, controller.signal)
        .then(result => setState({ term, result }))
        .catch(e => { if (!controller.signal.aborted) setState({ term, error: e instanceof Error ? e.message : 'A busca falhou.' }) })
    }, 300)
    return () => { clearTimeout(timer); controller.abort() }
  }, [term])
  return term.length < 2 ? null : state.term === term ? state : { term, loading: true as const }
}

type Match = SolicitationProductSearch['lines'][number]
const noMatch: Match[] = []
const matchCode = (row: Match) => row.line.code

function SearchResults({ search }: { search: NonNullable<ReturnType<typeof useProductSearch>> }) {
  const { active } = useProductScope()
  const lines = useScoped('result' in search && search.result ? search.result.lines : noMatch, matchCode)
  if ('loading' in search) return <div className="sol-results" role="status" aria-busy="true"><span className="sr-only">Procurando o produto…</span>
    {[1, 2, 3].map(i => <Skeleton key={i} className="po-sk-row" />)}</div>
  if (search.error || !search.result) return <p role="alert" className="sol-results">Falha na busca. {search.error}</p>
  const { total, lines: found } = search.result
  if (found.length && !lines.length) return <p className="stk-empty sol-results" role="status">Nenhum {found.length < total ? `dos ${found.length} primeiros itens` : 'item'} com “{search.term}” tem esse tipo e espécie.</p>
  if (!lines.length) return <p className="stk-empty sol-results" role="status">Nenhuma SC guardada com “{search.term}”. Confira o código, com ou sem os zeros à esquerda, ou parte da descrição.</p>
  return <div className="sol-results">
    <p className="po-caption" role="status">{active ? `${plural(lines.length, 'item', 'itens')} desse tipo e espécie, ${found.length < total ? `entre os ${found.length} primeiros de ${total} encontrados` : `de ${total} ${total === 1 ? 'encontrado' : 'encontrados'}`}`
      : <>{total === 1 ? '1 item encontrado' : `${total} itens encontrados`}{total > lines.length && `, mostrando os ${lines.length} primeiros`}</>}. Abertas primeiro, da emissão mais recente para a mais antiga.</p>
    <MatchTable title={`SCs com ${search.term}`} rows={lines} />
  </div>
}

function Close({ item, done }: { item: Solicitation; done: () => Promise<void> }) {
  const { notify } = useNotifications()
  async function toggle() {
    try {
      await closeSolicitation(item.id, !item.closed)
      notify(item.closed ? `SC ${item.number} reaberta.` : `SC ${item.number} encerrada. O saldo dela sai do que está a caminho.`)
      await done()
    } catch (e) { notify(e instanceof Error ? e.message : 'Não deu certo. Tente de novo.') }
  }
  if (item.closed) return <Button variant="ghost" size="sm" onClick={() => void toggle()}>Reabrir</Button>
  return <Dialog><DialogTrigger asChild><Button variant="ghost" size="sm">Encerrar</Button></DialogTrigger>
    <DialogContent><DialogTitle>Encerrar a SC {item.number}?</DialogTitle>
      <DialogDescription>Use quando nada mais dela vier. Para um item só, marque Cancelado em Acompanhamento de Entregas. As NFs já conferidas continuam registradas.</DialogDescription>
      <footer className="kit-actions"><DialogClose asChild><Button variant="outline">Manter aberta</Button></DialogClose>
        <DialogClose asChild><Button onClick={() => void toggle()}>Encerrar</Button></DialogClose></footer>
    </DialogContent></Dialog>
}

function Card({ item, editable, period, done }: { item: Solicitation; editable: boolean; period: Period | null; done: () => Promise<void> }) {
  const pending = item.lines.filter(l => l.pending).length
  const lines = useScoped(item.lines)
  const title = `SC ${item.number}`
  return <article className="sol-card" aria-labelledby={`sol-${item.id}`}>
    <header className="sol-head">
      <div>
        <h4 id={`sol-${item.id}`}>{title}{item.quotations.length > 0 && <span className="sol-quote"> · {quotationsLabel(item.quotations)}</span>}</h4>
        <p className="stk-code">{[item.issuedOn && 'Emitida em ' + date(item.issuedOn), item.deadline && 'entrega até ' + date(item.deadline),
          item.destination, item.reason, plural(item.lines.length, 'item', 'itens') + (pending && pending < item.lines.length ? `, ${pending} com saldo` : ''),
          item.total != null && money(item.total)].filter(Boolean).join(' · ')}</p>
        {item.mvStatus && <p className="stk-code">No Soul MV, ao imprimir: {item.mvStatus.toLowerCase()}</p>}
      </div>
      <span className="poc-status" data-status={item.status}>{statusNames[item.status] ?? item.status}</span>
    </header>
    {lines.length < item.lines.length && <p className="po-caption">Mostrando {lines.length} de {plural(item.lines.length, 'item', 'itens')}, pelo tipo e espécie.</p>}
    <Table title={'Itens da ' + title} columns={['Produto', 'Solicitado', 'Recebido', 'Falta', 'Entrega prevista']} numeric={[1, 2, 3]}>
      {lines.map(l => <tr key={l.id} data-pending={l.pending || undefined}>
        <th scope="row"><strong>{l.description}</strong><small className="stk-code">{[l.code, l.abc && 'classe ' + l.abc].filter(Boolean).join(' · ')}</small>
          {l.lastSupplier && <small className="stk-code">Última compra: {l.lastSupplier}{l.lastPrice != null && ', ' + unitPrice(l.lastPrice) + ' cada'}
            {l.lastPurchaseOn && ' em ' + date(l.lastPurchaseOn)}</small>}</th>
        <td data-label="Solicitado" className="numeric"><Quantity value={l.quantity} unit={l.unit} /></td>
        <td data-label="Recebido" className="numeric"><Quantity value={l.delivered} unit={l.unit} /></td>
        <td data-label="Falta" className="numeric">{l.missing > 0 ? <Quantity value={l.missing} unit={l.unit} /> : '—'}</td>
        <td data-label="Entrega prevista">{l.missing > 0 ? l.expected ? date(l.expected) : <span className="hd-muted">Sem prazo</span> : l.state === 'AConfirmar' ? 'A confirmar' : '—'}</td>
      </tr>)}
    </Table>
    <footer className="sol-foot">
      <p className="stk-code">{item.invoices.length === 0 ? 'Nenhuma NF conferida ainda.'
        : 'NFs conferidas: ' + item.invoices.map(i => `${i.number} (${i.supplier}${i.outside ? `, ${plural(i.outside, 'item', 'itens')} fora da SC` : ''})`).join('; ')}
        {item.warning && <><br />{item.warning}</>}
        {editable && item.restricted && <><br />Esta SC tem itens fora do seu acesso. Só quem vê todos pode encerrar ou reabrir.</>}</p>
      <div className="sol-actions">
        <Button asChild variant="ghost" size="sm"><Link to={deliveriesHref({ sc: item.number, ...(period && { de: period.from, ate: period.to }) })}><Truck />Ver entregas</Link></Button>
        {item.fileUrl ? <Button asChild variant="ghost" size="sm"><a href={item.fileUrl} target="_blank" rel="noopener noreferrer"><ExternalLink />Abrir no Drive</a></Button>
          : <span className="stk-code">{item.source} · {item.fileName}</span>}
        {editable && !item.restricted && <Close item={item} done={done} />}
      </div>
    </footer>
  </article>
}

function Loading() {
  return <section className="poc-block" aria-busy="true"><span className="sr-only">Juntando as SCs…</span>
    <Skeleton className="poc-sk-title" />{[1, 2, 3].map(i => <Skeleton key={i} className="po-sk-row" />)}</section>
}

/** SCs do Soul MV lidas das pastas de cotação, emitidas no período, com o que já chegou de cada item. */
export function Solicitations() {
  const [view, setView] = useState<View>('open')
  const [params, setParams] = useSearchParams()
  const today = brasiliaDay()
  const { from, to } = periodOf(params, today)
  const read = useCallback((signal: AbortSignal) => readSolicitations({ from, to }, view === 'all', signal), [from, to, view])
  const { data: first, loading, error, retry } = useServiceRead(read)
  // Resultado relido depois de uma ação nesta tela; vale enquanto o período e a escolha forem os mesmos.
  const [fresh, setFresh] = useState<{ read: typeof read; data: SolicitationOverview }>()
  const [sweeping, setSweeping] = useState(false)
  const { notify } = useNotifications()
  const data = useLatest(fresh?.read === read ? fresh.data : first)
  const [text, setText] = useState('')
  const search = useProductSearch(text)
  const { active, has } = useProductScope()
  async function reload() {
    try { setFresh({ read, data: await readSolicitations({ from, to }, view === 'all') }) }
    catch { retry() }
  }
  async function sweep() {
    setSweeping(true)
    try { notify((await sweepSolicitations()).message); await reload() }
    catch (e) { notify(e instanceof Error ? e.message : 'O Drive não respondeu. Tente de novo em instantes.') }
    finally { setSweeping(false) }
  }
  if (!data) return error ? <section className="poc-block"><p role="alert">As SCs não carregaram. {error}</p>
    <Button variant="outline" onClick={retry}>Tentar de novo</Button></section> : <Loading />
  const { scan } = data
  // A SC aparece quando algum item atende ao filtro geral; o cartão mostra só esses itens.
  const shown = active ? data.solicitations.filter(s => s.lines.some(l => has(l.code))) : data.solicitations
  const standard = lastMonths(today)
  const period = from === standard.from && to === standard.to ? null : { from, to }
  return <section className="poc-block" aria-label="Solicitações de Compras" aria-busy={loading || undefined}>
    <header className="po-panel-head"><div>
      <p className="po-caption">{scan.driveReady ? `${scan.scanned} de ${scan.folders} pastas de cotação lidas` + (scan.lastScan ? ` · última leitura ${stamp(scan.lastScan)}` : '')
        : 'Google Drive desconectado. Envie o PDF ou conecte o Drive em Configurações.'}</p></div>
      <div className="sol-actions">
        {data.editable && scan.driveReady && <Button variant="outline" size="sm" disabled={sweeping} onClick={() => void sweep()}>
          <FolderSync />{sweeping ? 'Lendo as pastas…' : 'Ler pastas agora'}</Button>}
        {data.editable && scan.driveReady && <DrivePeriod done={reload} />}
        {data.editable && <Upload done={reload} />}
      </div>
    </header>
    <div className="sol-tools">
      <SearchField label="Buscar produto nas SCs" value={text} onChange={setText} />
      {!search && <PeriodFilter legend="Emissão" value={{ from, to }} max={today} onChange={next => setParams(previous => {
        const query = new URLSearchParams(previous)
        writePeriod(query, next, today)
        return query
      }, { replace: true })} />}
      {!search && <SegmentedChoice legend="Mostrar" hideLegend size="sm" value={view} onChange={setView}
        options={[{ value: 'open', label: 'Em aberto' }, { value: 'all', label: active ? 'Todas' : `Todas (${data.total})` }]} />}
    </div>
    {!search && <Missing items={data.missing} editable={data.editable} done={reload} />}
    {error && <p role="alert" className="po-notice">O período não carregou. {error} As SCs abaixo são da última leitura. <Button variant="outline" size="sm" onClick={retry}>Tentar de novo</Button></p>}
    {search ? <SearchResults search={search} /> : data.solicitations.length > 0 && shown.length === 0 ? <p className="stk-empty">Nenhuma SC {view === 'open' && 'em aberto '}com esse tipo e espécie neste período.</p>
      : data.solicitations.length === 0
      ? <p className="stk-empty">{data.total === 0 ? 'Nenhuma SC emitida neste período. Mude as datas ou leia as pastas de cotação.'
        : 'Nenhuma SC em aberto neste período. Tudo que foi pedido já chegou ou foi encerrado.'}</p>
      : <div className="sol-list">{shown.map(s => <Card key={s.id} item={s} editable={data.editable} period={period} done={reload} />)}</div>}
  </section>
}
