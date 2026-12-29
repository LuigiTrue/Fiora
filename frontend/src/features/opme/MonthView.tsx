import { useState } from 'react'
import { Link, useNavigate, useSearchParams } from 'react-router-dom'
import { ChevronRight, FolderSearch, Plus, RefreshCw } from 'lucide-react'
import { SectionPanel } from '@/components/fiora/shared'
import { PageActions } from '@/components/layout/PageActions'
import { Button } from '@/components/ui/button'
import { useRun } from '@/features/capture/supporting/shared'
import { Empty, SearchField, TableFooter, usePaged } from '@/features/home-dashboard/parts'
import { StockSelect } from '@/features/stock/StockSelect'
import { date, plural } from '@/lib/format'
import { RowsSkeleton } from './OpmeSkeleton'
import { patientDirectory } from './folders'
import { monthKey, monthLabel, months, plain } from './names'
import { BackLink, FolderNotice, Progress, StatusTag, statusOrder, statuses } from './parts'
import { pending, rowsOf, type Row, type Status } from './rows'
import { syncFolder } from './sync'
import type { FolderState } from './useFolder'
import type { YearState } from './useYear'

type Report = { month: string; summary: string; problems: { patient: string; text: string }[] }

export function MonthView({ state, data, year, month }: { state: FolderState; data: YearState; year: number; month: number }) {
  const [params, setParams] = useSearchParams()
  const navigate = useNavigate()
  const key = monthKey(year, month)
  const { busy, setBusy, problem, run } = useRun()
  const [report, setReport] = useState<Report>()
  // A busca traz nome de paciente: fica só na tela, fora do endereço.
  const [term, setTerm] = useState('')
  const status = statusOrder.find(s => s === params.get('situacao')) ?? ''
  const dir = data.months?.find(m => m.month === month)
  const rows = rowsOf(dir, data.records.filter(p => p.month === month))
  const wanted = plain(term)
  const shown = rows.filter(r => (!status || r.status === status) &&
    (!wanted || plain(r.folder).includes(wanted) || (r.process && (r.process.number.includes(wanted) || plain(r.process.supplier).includes(wanted)))))
  const paged = usePaged(shown)
  const filtered = !!status || !!term.trim()
  const waiting = rows.filter(r => r.process && r.status !== 'finalizado' && (r.process.card || r.process.documents.some(d => d.sent)))

  function filter(value: string) {
    paged.reset()
    setParams(old => { const next = new URLSearchParams(old); if (value) next.set('situacao', value); else next.delete('situacao'); return next }, { replace: true })
  }

  async function syncAll() {
    setReport(undefined)
    await run('Conferindo as assinaturas…', async signal => {
      let attached = 0, saved = 0, finished = 0
      const problems: Report['problems'] = []
      for (const [i, row] of waiting.entries()) {
        setBusy(`Conferindo ${i + 1} de ${waiting.length}…`)
        const process = row.process!
        try {
          const found = state.folder && state.access === 'pronta' ? await patientDirectory(state.folder, year, month, row.folder) : undefined
          const result = await syncFolder(process, found?.dir, signal)
          attached += result.attached
          saved += result.saved
          if (result.process.status === 'finalizado') finished++
          problems.push(...result.problems.map(text => ({ patient: row.patient, text })))
        } catch (error) {
          signal.throwIfAborted()
          problems.push({ patient: row.patient, text: error instanceof Error && error.message ? error.message : 'A sincronização desta pasta não terminou.' })
        }
      }
      setReport({ month: key, problems, summary: [plural(waiting.length, 'pasta conferida', 'pastas conferidas'),
        attached ? plural(attached, 'anexo atualizado', 'anexos atualizados') : 'nenhuma assinatura nova', saved && plural(saved, 'cópia assinada guardada', 'cópias assinadas guardadas'),
        finished && plural(finished, 'processo finalizado', 'processos finalizados')].filter(Boolean).join(' · ') + '.' })
      data.reload()
    }, 1800, 'A sincronização parou. Confira a conexão e tente de novo.')
  }

  return <div className="hd-page">
    <PageActions>
      <Button asChild><Link to={'?mes=' + key + '&novo=1'}><Plus aria-hidden="true" />Novo processo</Link></Button>
      <Button variant="outline" disabled={!!busy || data.loading || !waiting.length} onClick={() => void syncAll()}
        title={waiting.length ? undefined : 'Nenhuma pasta deste mês espera assinatura'}><RefreshCw aria-hidden="true" />{busy ? 'Sincronizando…' : 'Sincronizar tudo'}</Button>
    </PageActions>
    <BackLink to={'?ano=' + year}>Todos os meses</BackLink>
    <FolderNotice state={state} purpose="É a pasta que guarda ano, mês e paciente. O Fiora lê os documentos dela e grava os novos no mesmo lugar." />
    <SectionPanel className="hd-block" title={monthLabel(year, month)} action={<StockSelect label="Mês" value={String(month)}
      options={months.map((name, i) => ({ value: String(i + 1), label: name }))} onChange={value => navigate('?mes=' + monthKey(year, Number(value)))} />}>
      <div className="hd-tools">
        <SearchField label="Buscar paciente, NF ou fornecedor" value={term} onChange={value => { paged.reset(); setTerm(value) }} />
        <StockSelect label="Situação" value={status} onChange={filter} options={[{ value: '', label: 'Todas as situações' },
          ...statusOrder.map(value => ({ value, label: statuses[value as Status].label }))]} />
        {filtered && <Button variant="outline" size="sm" onClick={() => { setTerm(''); filter('') }}>Limpar filtros</Button>}
      </div>
      {(busy || problem || data.problem || report?.month === key) && <div className="opme-body" data-tight>
        <Progress busy={busy} problem={problem || data.problem} note={report?.month === key && report.summary} />
        {data.problem && !busy && <div><Button variant="outline" size="sm" onClick={data.reload}>Tentar de novo</Button></div>}
        {!busy && report?.month === key && report.problems.length > 0 && <ul className="opme-problems" aria-label="Pastas com pendência na sincronização">
          {report.problems.map((p, i) => <li key={i}><strong>{p.patient}</strong> · {p.text}</li>)}</ul>}
      </div>}
      {data.loading ? <><span className="sr-only" role="status">Abrindo as pastas do mês…</span><RowsSkeleton /></> : shown.length ? <>
        <div className="opme-head" aria-hidden="true"><span>Paciente</span><span>Procedimento</span><span>Situação</span></div>
        <ul className="opme-list" aria-label={'Pastas de ' + monthLabel(year, month)}>
          {paged.rows.map(row => <li key={row.folder}><FolderRow row={row} to={'?mes=' + key + '&pasta=' + row.id} missing={!!data.months && !row.found} /></li>)}
        </ul>
        <TableFooter total={shown.length} noun={['pasta', 'pastas']} paged={paged} />
      </> : <Empty icon={FolderSearch} title={rows.length ? 'Nenhuma pasta com esses filtros' : 'Nenhuma pasta em ' + monthLabel(year, month).toLowerCase()}>
        {rows.length ? 'Tire um dos filtros ou limpe todos.' : 'Comece um novo processo com as notas e os boletos recebidos por e-mail.'}</Empty>}
    </SectionPanel>
  </div>
}

function FolderRow({ row, to, missing }: { row: Row; to: string; missing: boolean }) {
  const { process } = row
  const detail = missing ? 'Pasta não localizada no computador' : pending(row)
  return <Link className="opme-row" to={to}>
    <span className="opme-name"><strong>{row.patient}</strong><small>{process ? 'NF ' + process.number + ' · ' + process.supplier : 'Nota ainda não lida'}</small></span>
    <span className="opme-day">{process?.surgery ? date(process.surgery) : row.day ? 'Dia ' + row.day : 'Sem o dia'}</span>
    <span className="opme-state"><StatusTag status={row.status} />{detail && <small>{detail}</small>}</span>
    <ChevronRight size={18} aria-hidden="true" />
  </Link>
}
