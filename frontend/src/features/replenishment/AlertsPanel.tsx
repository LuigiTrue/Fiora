import { Fragment, useState, type MouseEvent, type ReactNode } from 'react'
import { Link } from 'react-router-dom'
import { ArrowDownUp, CalendarClock, CalendarX2, ClipboardList, type LucideIcon } from 'lucide-react'
import { siteLabel, type AlertKind, type AlertLot, type ReplenishmentAlert, type ReplenishmentAlerts } from '@/api/replenishmentPlan'
import { StatCard } from '@/components/fiora/shared'
import { SegmentedChoice } from '@/components/shared/SegmentedChoice'
import { Card } from '@/components/ui/card'
import { Skeleton } from '@/components/ui/skeleton'
import { percent, quantity, rate } from '@/lib/format'
import { date, ItemName } from '@/features/stock/presentation'
import { Context, PanelSkeleton, RefreshButton } from './DailyPanel'
import { Note, plural } from './parts'

type Filter = 'all' | '997' | '998' | '1059'
const sites = ['997', '998', '1059'] as const
const shortDay = (iso: string) => `${iso.slice(8, 10)}/${iso.slice(5, 7)}`

type Section = {
  id: string; kinds: AlertKind[]; icon: LucideIcon; card: string; title: string; column: string; critical?: boolean
  eyebrow: (data: ReplenishmentAlerts) => string; about: (data: ReplenishmentAlerts) => string
}

/** Do que afeta o paciente ao cadastro. Cada seção vira um cartão no topo e um bloco com a lista. */
const sections: Section[] = [
  {
    id: 'expired', kinds: ['Expired'], icon: CalendarX2, card: 'Lotes vencidos', title: 'Lotes vencidos com saldo', column: 'Lotes vencidos',
    critical: true, eyebrow: () => 'RETIRAR DO USO',
    about: () => 'Lotes com validade anterior a hoje e saldo no espelho. Retire do estoque de uso e siga o procedimento de vencidos.',
  },
  {
    id: 'fefo', kinds: ['FefoOrder'], icon: ArrowDownUp, card: 'FEFO fora de ordem', title: 'Lotes que saíram fora da ordem FEFO',
    column: 'Saída fora de ordem', eyebrow: d => `SAÍDAS DOS ÚLTIMOS ${d.usageDays} DIAS`,
    about: () => 'Entre dois espelhos seguidos, saiu um lote enquanto outro, que vence antes, continuava no estoque. Aparece a última saída de cada produto enquanto o lote que devia sair tiver saldo.',
  },
  {
    id: 'unused', kinds: ['ExpiresUnused'], icon: CalendarClock, card: 'Vencem antes de acabar', title: 'Lotes que vencem antes de acabar',
    column: 'Sobra no vencimento', eyebrow: d => `PRÓXIMOS ${d.expiryDays} DIAS`,
    about: () => 'Na ordem FEFO e no consumo atual, estes lotes vencem com saldo. No 1059 vale o consumo do 997 e do 998 somados. Avalie remanejar para quem consome.',
  },
  {
    id: 'stock', kinds: ['NegativeBalance', 'LowAccuracy'], icon: ClipboardList, card: 'Saldo, contagem e cadastro',
    title: 'Saldo negativo e contagens com erro', column: 'Situação', eyebrow: () => 'SALDO E CONTAGEM',
    about: d => `Lote com saldo abaixo de zero no espelho e produto com menos de ${d.accuracyTarget}% de contagens certas nos últimos ${d.accuracyDays} dias.`,
  },
  {
    id: 'setup', kinds: ['ControlledInHub', 'DirectInHub', 'UnlinkedBalance', 'UnitMismatch'], icon: ClipboardList, card: '',
    title: 'Saldo fora do lugar e unidade do consumo', column: 'Situação', eyebrow: () => 'CADASTRO',
    about: () => 'Saldo em estoque que não deveria guardar o produto e consumo que veio em outra unidade. Corrija o cadastro ou transfira o saldo.',
  },
]

/** Leva ao bloco da seção e põe o foco no título, como os atalhos do Início. */
function jump(event: MouseEvent<HTMLAnchorElement>) {
  const target = document.getElementById(event.currentTarget.hash.slice(1))
  if (!target) return
  event.preventDefault()
  const calm = window.matchMedia('(prefers-reduced-motion: reduce)').matches
  target.scrollIntoView({ behavior: calm ? 'auto' : 'smooth', block: 'start' })
  document.getElementById(target.id + '-title')?.focus({ preventScroll: true })
}

/** Produto sem controle de lote fica no lote SEM LOTE do espelho. */
const batchLabel = (batch: string) => batch === 'SEM LOTE' ? 'Sem lote' : `Lote ${batch}`

/** O lote não quebra no hífen ("L-A01"): desce inteiro para a linha seguinte. */
const Batch = ({ name }: { name: string }) => <span className="rp-batch">{name}</span>

/** "3 AMP do lote D2 (vence 01/06/2027) e 2 AMP do lote D3 (vence 01/07/2027)" */
function listed(lots: AlertLot[], unit: string) {
  return lots.map((l, i) => <Fragment key={l.batch}>
    {i === 0 ? '' : i === lots.length - 1 ? ' e ' : ', '}{quantity(l.quantity, unit)} do lote <Batch name={l.batch} />
    {l.expiry ? ` (vence ${date(l.expiry)})` : ''}
  </Fragment>)
}

function LotRows({ lots, children }: { lots: AlertLot[]; children: (lot: AlertLot) => [ReactNode, ReactNode, ReactNode] }) {
  return <ul className="rp-lots rp-lots-compact">{lots.map(lot => {
    const [batch, amount, note] = children(lot)
    return <li key={lot.batch}><span className="rp-lot-batch">{batch}</span><span className="rp-lot-qty">{amount}</span><small>{note}</small></li>
  })}</ul>
}

function Settings({ tab, children }: { tab: 'products' | 'stores' | 'types'; children: string }) {
  return <Link className="rp-text-button rp-alert-link" to={`/Configuracoes?aba=${tab}`}>{children}</Link>
}

/** O que aconteceu, com lote, quantidade e data, e o que fazer: avisos de lote afetam o paciente e ficam sem rodeio. */
function Detail({ alert: a, data }: { alert: ReplenishmentAlert; data: ReplenishmentAlerts }) {
  const amount = quantity(a.amount, a.unit)
  switch (a.kind) {
    case 'Expired':
      return <LotRows lots={a.lots}>{l => [batchLabel(l.batch), quantity(l.quantity, a.unit), l.expiry ? `Venceu em ${date(l.expiry)}` : 'Vencido']}</LotRows>
    case 'FefoOrder':
      return <>
        <p>Saída de {listed(a.lots, a.unit)}{a.day ? ` no espelho de ${shortDay(a.day)}` : ''}
          {a.first && <>, com o lote <Batch name={a.first.batch} /> ainda no estoque</>}.</p>
        {a.first && <p className="rp-alert-do"><strong>Use o lote <Batch name={a.first.batch} /> primeiro</strong>: vence {a.first.expiry ? `em ${date(a.first.expiry)}` : 'antes'} e ainda
          tem {quantity(a.first.quantity, a.unit)}.</p>}
      </>
    case 'ExpiresUnused':
      return <>
        <p>{a.rate ? `No consumo de ${rate(a.rate, a.unit)} por dia${a.site === '1059' ? ' (997 e 998 juntos)' : ''}` : 'Sem consumo atribuído, o saldo vence parado'}.</p>
        <LotRows lots={a.lots}>{l => [batchLabel(l.batch), `${l.left === 1 ? 'sobra' : 'sobram'} ${quantity(l.left, a.unit)}`,
          `de ${quantity(l.quantity, a.unit)} · vence em ${l.expiry ? date(l.expiry) : '—'}`]}</LotRows>
      </>
    case 'NegativeBalance':
      return <>
        <p>O espelho mostrou saldo abaixo de zero. Confira a movimentação do lote no Soul MV.</p>
        <LotRows lots={a.lots}>{l => [batchLabel(l.batch), quantity(l.quantity, a.unit), l.expiry ? `Vence em ${date(l.expiry)}` : 'Sem validade']}</LotRows>
      </>
    case 'LowAccuracy': {
      const checks = a.checks ?? 0
      return <p>{plural(a.matches ?? 0, 'contagem certa', 'contagens certas')} de {checks} ({percent(checks ? 100 * (a.matches ?? 0) / checks : null)}).
        Meta: {data.accuracyTarget}%. <Link className="rp-text-button rp-alert-link" to={`/Operacional?estoque=${a.site}`}>Ver em Registro de erros de estoque</Link></p>
    }
    case 'ControlledInHub':
      return <p>Controlado com {amount} no 1059. O Fracionamento não guarda controlados: confira o tipo ou transfira o saldo.{' '}
        <Settings tab="types">Conferir em Tipos de produto</Settings></p>
    case 'DirectInHub':
      return <p>Abastecimento direto no 997 com {amount} no 1059. Confira a regra do produto ou transfira o saldo.{' '}
        <Settings tab="products">Conferir em Produtos</Settings></p>
    case 'UnlinkedBalance':
      return <p>{amount} no {a.site}, que não está vinculado ao produto{a.site === '1059' ? ' (nem o 997 ou o 998)' : ''}. Vincule ou transfira o saldo.{' '}
        <Settings tab="stores">Vincular em Estoques</Settings></p>
    case 'UnitMismatch':
      return <p>Algum mês de consumo veio em outra unidade e ficou fora da média do {a.site}.{' '}
        <Settings tab="products">Conferir a unidade em Produtos</Settings></p>
  }
}

function SectionCard({ section, index, alerts, data }: { section: Section; index: number; alerts: ReplenishmentAlert[]; data: ReplenishmentAlerts }) {
  const id = `rp-alerts-${section.id}`
  return <Card id={id} className="rp-group rp-alerts-group" data-tone={section.critical ? 'critical' : undefined} role="region" aria-labelledby={`${id}-title`}>
    <header className="rp-group-head">
      <span className="rp-group-index" aria-hidden="true">{section.critical ? '!' : String(index + 1).padStart(2, '0')}</span>
      <div className="min-w-0"><p className="eyebrow">{section.eyebrow(data)}</p><h3 id={`${id}-title`} tabIndex={-1}>{section.title}</h3></div>
      <p className="rp-group-meta"><strong>{alerts.length}</strong> {alerts.length === 1 ? 'aviso' : 'avisos'}</p>
      <p className="rp-alerts-about">{section.about(data)}</p>
    </header>
    <table className="stk-table data-table rp-table rp-alerts-table">
      <caption className="sr-only">{section.title}</caption>
      <thead><tr><th scope="col">Produto</th><th scope="col" className="rp-col-site">Estoque</th><th scope="col" className="rp-col-detail">{section.column}</th></tr></thead>
      <tbody>{alerts.map(a => <tr key={`${a.kind}-${a.site}-${a.itemId}`}>
        <th scope="row"><ItemName name={a.name} code={a.code} detail={a.unit} /></th>
        <td data-label="Estoque">{siteLabel(a.site)}</td>
        <td data-label={section.column} className="rp-cell-note rp-alert-detail"><Detail alert={a} data={data} /></td>
      </tr>)}</tbody>
    </table>
  </Card>
}

/**
 * Avisos do 997, do 998 e do 1059 numa lista só: lotes vencidos, saídas fora de FEFO, lotes que vencem parados, saldo
 * negativo, contagens com erro e cadastro. O farmacêutico vê tudo sem abrir produto por produto.
 */
export function AlertsPanel({ data, refreshing, refresh }: { data: ReplenishmentAlerts; refreshing: boolean; refresh: () => void }) {
  const [filter, setFilter] = useState<Filter>('all')
  const count = (site: string) => data.alerts.filter(a => a.site === site).length
  const shown = filter === 'all' ? data.alerts : data.alerts.filter(a => a.site === filter)
  const of = (kinds: AlertKind[]) => shown.filter(a => kinds.includes(a.kind))
  const blocks = sections.map(section => ({ section, alerts: of(section.kinds) })).filter(b => b.alerts.length > 0)
  const fefoReady = data.mirrorDays >= 2
  const cards = [
    { ...sections[0], alerts: of(sections[0].kinds), tone: 'critical' as const, description: 'Retire do uso hoje' },
    { ...sections[1], alerts: of(sections[1].kinds), tone: 'warning' as const,
      description: fefoReady ? `Saídas dos últimos ${data.usageDays} dias` : `Precisa de 2 espelhos em ${data.usageDays} dias (há ${data.mirrorDays})` },
    { ...sections[2], alerts: of(sections[2].kinds), tone: 'warning' as const, description: `Em ${data.expiryDays} dias, no consumo atual` },
    { ...sections[3], alerts: of([...sections[3].kinds, ...sections[4].kinds]), tone: 'warning' as const,
      description: 'Saldo negativo, contagem, vínculo ou unidade' },
  ]
  const where = filter === 'all' ? 'no 997, no 998 nem no 1059' : `no ${filter}`
  return <div className="rp-tab" aria-busy={refreshing}>
    <div className="rp-header">
      <SegmentedChoice legend="Estoque" hideLegend size="sm" value={filter} onChange={setFilter}
        options={[{ value: 'all', label: `Todos (${data.alerts.length})` }, ...sites.map(site => ({ value: site, label: `${site} (${count(site)})` }))]} />
      <RefreshButton refreshing={refreshing} onClick={refresh} />
    </div>
    <Context mirrorAt={data.mirrorAt} extra={`Saídas: últimos ${data.usageDays} dias · Vencimentos: próximos ${data.expiryDays} dias · Contagens: ${data.accuracyDays} dias, meta de ${data.accuracyTarget}%`} />
    {!data.mirrorAt && <Note tone="warning">Sem espelho de estoque importado, não há lote nem saldo para conferir.{' '}
      <Link to="/DataUpdates">Importe o espelho em Atualização de dados</Link>.</Note>}
    {data.mirrorAt && !fefoReady && <Note>A ordem FEFO compara espelhos seguidos e há {plural(data.mirrorDays, 'espelho', 'espelhos')} nos
      últimos {data.usageDays} dias. Com o espelho importado todo dia, a conferência começa no dia seguinte.</Note>}
    {data.review > 0 && <Note>{plural(data.review, 'produto da reposição está', 'produtos da reposição estão')} com o tipo sugerido pelo nome.{' '}
      <Link to="/Configuracoes?aba=types">Confirme em Tipos de produto</Link>.</Note>}
    <div className="stats-grid rp-stats">{cards.map(card => {
      const n = card.alerts.length
      const waiting = card.id === 'fefo' && !fefoReady
      return <StatCard key={card.id} title={card.card} icon={card.icon} description={card.description}
        value={waiting ? '—' : n.toLocaleString('pt-BR')} unit={waiting ? undefined : n === 1 ? 'aviso' : 'avisos'}
        tone={waiting ? undefined : n ? (card.id === 'stock' && card.alerts.every(a => a.level === 'Info') ? undefined : card.tone) : 'regular'}
        href={n ? `#rp-alerts-${blocks.find(b => b.section.kinds.includes(card.alerts[0].kind))?.section.id}` : undefined} onNavigate={jump} />
    })}</div>
    {blocks.length === 0
      ? <p className="rp-empty">Sem novidade: nenhum aviso {where}.</p>
      : <div className="rp-alerts">{blocks.map(b => <SectionCard key={b.section.id} section={b.section} alerts={b.alerts} data={data}
          index={blocks.filter(o => !o.section.critical).indexOf(b)} />)}</div>}
  </div>
}

export function AlertsSkeleton() {
  return <PanelSkeleton label="Conferindo a validade lote por lote…" controls="rp-sk-sites">
    <div className="rp-alerts">{[0, 1].map(i => <div className="rp-sk-card" key={i}><Skeleton /><Skeleton className="rp-sk-line" />
      {[0, 1, 2].map(j => <div className="rp-sk-row" key={j}><Skeleton /><Skeleton /><Skeleton /></div>)}</div>)}</div>
  </PanelSkeleton>
}
