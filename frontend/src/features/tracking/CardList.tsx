import { useState } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { ChevronRight, Copy, FileSearch, RefreshCw, Settings2 } from 'lucide-react'
import { options as readOptions, pendingLinks, type InvoiceCard, type Options } from '@/api/tracking'
import { SectionPanel } from '@/components/fiora/shared'
import { PageActions } from '@/components/layout/PageActions'
import { PeriodFilter } from '@/components/shared/PeriodFilter'
import { Button } from '@/components/ui/button'
import { useRun } from '@/features/capture/supporting/shared'
import { between, Empty, SearchField, TableFooter, usePaged } from '@/features/home-dashboard/parts'
import { Progress } from '@/features/opme/parts'
import { StockSelect } from '@/features/stock/StockSelect'
import { date, money, plural, stamp } from '@/lib/format'
import { cardStatuses, filterCards, linksText, pendingSigners, pendingText, readCardFilter, writeCardFilter, type CardFilter } from '@/lib/invoiceCards'
import { rangeProblem } from '@/lib/period'
import { useTyped } from '@/lib/useTyped'
import { cardStatus, CardStatusTag, TrackingSkeleton } from './cardParts'
import { Settings } from './Forms'
import { LinksDialog } from './LinksDialog'
import type { PanelState } from './TrackingPage'
import { useVerification } from './useVerification'

const clean: CardFilter = { term: '', signer: '', status: '', from: '', to: '' }

export function CardList({ state, edit, admin }: { state: PanelState; edit: boolean; admin: boolean }) {
  const { data, loading, problem, reload } = state
  const [params, setParams] = useSearchParams()
  const { busy, problem: failure, report, verify } = useVerification()
  const copying = useRun()
  const [copied, setCopied] = useState('')
  const [text, setText] = useState('')
  const [settings, setSettings] = useState<Options>()
  // A lista acompanha a digitação na hora; o endereço, quando ela para.
  const [term, setTerm] = useTyped(params.get('busca') ?? '', value => change({ term: value }))
  const filter = { ...readCardFilter(params), term }
  const cards = data?.cards ?? []
  const signers = pendingSigners(cards)
  const person = signers.find(s => s.id === filter.signer)
  const shown = filterCards(cards, filter)
  const paged = usePaged(shown)
  const filtered = Object.values(filter).some(Boolean)
  const working = !!busy || !!copying.busy

  function change(patch: Partial<CardFilter>) {
    paged.reset()
    setCopied('')
    // Parte do endereço atual, e não do último desenho da tela: duas mudanças seguidas não se desfazem.
    setParams(writeCardFilter(new URLSearchParams(window.location.search), patch), { replace: true })
  }

  async function check() {
    setCopied('')
    await verify()
    await reload()
  }

  async function copyLinks() {
    setCopied('')
    await copying.run('Juntando os links pendentes…', async signal => {
      const links = await pendingLinks(shown.map(c => c.id), filter.signer, signal)
      const count = links.signers.reduce((n, s) => n + s.documents.length, 0)
      const rest = [links.waiting && plural(links.waiting, 'documento ainda espera uma assinatura anterior', 'documentos ainda esperam uma assinatura anterior') + '.',
        links.missing && plural(links.missing, 'documento está sem link no Autentique', 'documentos estão sem link no Autentique') + '.'].filter(Boolean).join(' ')
      if (!count) return setCopied(['Nenhum link pendente nos cartões mostrados.', rest].filter(Boolean).join(' '))
      const content = linksText(links, !filter.signer)
      try { await navigator.clipboard.writeText(content) }
      catch { return setText(content) }
      setCopied([plural(count, 'link copiado', 'links copiados') + (filter.signer ? ' de ' + links.signers[0].name : ', de ' + plural(links.signers.length, 'signatário')) + '.', rest].filter(Boolean).join(' '))
    }, 60, 'Os links não foram copiados. Tente de novo.')
  }

  async function configure() {
    await copying.run('Abrindo a configuração…', async signal => setSettings(await readOptions(signal)), 30, 'A configuração não abriu. Tente de novo.')
  }

  const summary = report && [plural(report.total, 'cartão verificado', 'cartões verificados'), report.attached ? plural(report.attached, 'documento assinado anexado', 'documentos assinados anexados') + ' no Trello' : 'nenhum anexo novo no Trello'].join(' · ') + '.'
  const left = data && [data.opme && plural(data.opme, 'cartão do OPME', 'cartões do OPME'), data.others && plural(data.others, 'cartão sem nota fiscal', 'cartões sem nota fiscal')].filter(Boolean).join(' e ')
  const notice = busy || copying.busy, trouble = failure || copying.problem || problem || data?.failure || ''

  return <div className="hd-page">
    <PageActions>
      {edit && <div className="card-check">
        <Button disabled={working || !data} onClick={() => void check()}><RefreshCw aria-hidden="true" />{busy ? 'Verificando…' : 'Verificar assinaturas'}</Button>
        <small>{data?.verifiedAt ? 'Última verificação: ' + stamp(data.verifiedAt) : data ? 'Nenhuma verificação feita' : ' '}</small>
      </div>}
      {edit && <Button variant="outline" disabled={working || !shown.length} onClick={() => void copyLinks()}
        title="Copia os links dos cartões mostrados, em todas as páginas"><Copy aria-hidden="true" />Copiar links pendentes</Button>}
      {admin && <Button variant="outline" disabled={working} onClick={() => void configure()}><Settings2 aria-hidden="true" />Configurar lista</Button>}
    </PageActions>
    {!data && loading ? <TrackingSkeleton /> : <SectionPanel className="hd-block" title="Cartões de nota fiscal"
      description={data ? 'Lista do Trello lida em ' + stamp(data.readAt) + '.' + (left ? ' Fora do grid: ' + left + '.' : '') : undefined}>
      <div className="hd-tools">
        <SearchField label="Buscar NF, fornecedor ou cotação" value={term} onChange={value => { paged.reset(); setCopied(''); setTerm(value) }} />
        <StockSelect label="Assinatura pendente" value={filter.signer} onChange={signer => change({ signer })} options={[{ value: '', label: 'Todos os signatários' },
          ...signers.map(s => ({ value: s.id, label: `Pendente: ${s.name} (${s.cards})` })),
          // O endereço pode trazer alguém que já assinou tudo: o filtro continua dizendo que está ligado.
          ...(filter.signer && !person ? [{ value: filter.signer, label: 'Signatário sem pendência' }] : [])]} />
        <StockSelect label="Situação" value={filter.status} onChange={status => change({ status: status as CardFilter['status'] })} options={[{ value: '', label: 'Todas as situações' },
          ...cardStatuses.map(value => ({ value, label: cardStatus[value].label }))]} />
        <PeriodFilter legend="Vencimento" value={{ from: filter.from, to: filter.to }} check={rangeProblem} onChange={change} />
        {filtered && <Button variant="outline" size="sm" onClick={() => { setTerm(''); change(clean) }}>Limpar filtros</Button>}
      </div>
      {(notice || trouble || copied || summary) && <div className="opme-body" data-tight>
        <Progress busy={notice} problem={trouble} note={copied || summary} />
        {!notice && (problem || data?.failure) && <div><Button variant="outline" size="sm" onClick={() => void reload()}>Tentar de novo</Button></div>}
        {!notice && report && report.problems.length > 0 && <ul className="opme-problems" aria-label="Avisos da verificação">{report.problems.map(p => <li key={p}>{p}</li>)}</ul>}
      </div>}
      {data && (shown.length ? <>
        <div className="opme-head" aria-hidden="true"><span>Nota fiscal</span><span>Vencimento</span><span>Assinaturas</span></div>
        <ul className="opme-list" aria-label="Cartões de nota fiscal" aria-busy={loading}>
          {paged.rows.map(card => <li key={card.id}><CardRow card={card} today={data.today} signer={filter.signer} to={'?' + withCard(writeCardFilter(params, { term }), card.id)} /></li>)}
        </ul>
        <TableFooter total={shown.length} noun={['cartão', 'cartões']} paged={paged} />
      </> : <Empty icon={FileSearch} title={cards.length ? 'Nenhum cartão com esses filtros' : 'Nenhum cartão de nota fiscal na lista'}>
        {cards.length ? 'Tire um dos filtros ou limpe todos.' : 'Os cartões aparecem aqui assim que entram na lista do Trello.'}</Empty>)}
      {!data && <Empty icon={FileSearch} title="Sem cartões para mostrar">Tente de novo em alguns segundos.</Empty>}
    </SectionPanel>}
    {settings && <Settings options={settings} close={() => setSettings(undefined)} refresh={() => void reload()} />}
    {text && <LinksDialog text={text} close={() => setText('')} />}
  </div>
}

function withCard(params: URLSearchParams, id: string) {
  const next = new URLSearchParams(params)
  next.set('cartao', id)
  return next
}

const when = (days: number) => days === 0 ? 'Vence hoje' : days < 0 ? 'Venceu há ' + plural(-days, 'dia') : 'Em ' + plural(days, 'dia')

function CardRow({ card, today, signer, to }: { card: InvoiceCard; today: string; signer: string; to: string }) {
  const detail = pendingText(card, signer)
  return <Link className="opme-row" to={to}>
    <span className="opme-name"><strong>{card.supplier ?? card.title}</strong><small>{[card.number ? 'NF ' + card.number : 'NF não identificada', card.quote && 'Cotação ' + card.quote, card.total != null && money(card.total)].filter(Boolean).join(' · ')}</small></span>
    <span className="opme-day card-due">{card.due ? <>{date(card.due)}<small data-late={(card.due < today && card.status !== 'assinado') || undefined}>{when(between(today, card.due))}</small></> : 'Sem vencimento'}</span>
    <span className="opme-state"><CardStatusTag status={card.status} />{detail && <small>{detail}</small>}</span>
    <ChevronRight size={18} aria-hidden="true" />
  </Link>
}
