import { Link, useNavigate, useSearchParams } from 'react-router-dom'
import { ChevronRight, FolderSearch, Plus } from 'lucide-react'
import { SectionPanel } from '@/components/fiora/shared'
import { PageActions } from '@/components/layout/PageActions'
import { Button } from '@/components/ui/button'
import { Empty } from '@/features/home-dashboard/parts'
import { StockSelect } from '@/features/stock/StockSelect'
import { count, plural } from '@/lib/format'
import { RowsSkeleton } from './OpmeSkeleton'
import { monthKey, months } from './names'
import { FolderNotice, Progress, StatusTag, statusOrder } from './parts'
import { rowsOf } from './rows'
import type { FolderState } from './useFolder'
import type { YearState } from './useYear'

export function MonthsView({ state, data, year, today }: { state: FolderState; data: YearState; year: number; today: string }) {
  const [, setParams] = useSearchParams()
  const navigate = useNavigate()
  const current = { year: Number(today.slice(0, 4)), month: Number(today.slice(5, 7)) }
  const years = [...new Set([current.year + 1, ...Array.from({ length: 5 }, (_, i) => current.year - i), year])].sort((a, b) => b - a)
  // O mês de hoje aparece mesmo vazio: é nele que o próximo processo costuma entrar.
  const rows = months.map((name, i) => {
    const month = i + 1
    const dir = data.months?.find(m => m.month === month)
    return { month, name, dir, rows: rowsOf(dir, data.records.filter(p => p.month === month)) }
  }).filter(m => m.dir || m.rows.length || (year === current.year && m.month === current.month)).reverse()

  return <div className="hd-page">
    <PageActions><Button asChild><Link to="?novo=1"><Plus aria-hidden="true" />Novo processo</Link></Button></PageActions>
    <FolderNotice state={state} purpose="É a pasta que guarda ano, mês e paciente. O Fiora lê os documentos dela e grava os novos no mesmo lugar." />
    <SectionPanel className="hd-block" title={'Meses de ' + year} action={<div className="opme-selects">
      <StockSelect label="Ano" value={String(year)} options={years.map(y => ({ value: String(y), label: String(y) }))}
        onChange={value => setParams(Number(value) === current.year ? {} : { ano: value }, { replace: true })} />
      <StockSelect label="Ir para o mês" value="" options={[{ value: '', label: 'Todos os meses' }, ...months.map((name, i) => ({ value: String(i + 1), label: name }))]}
        onChange={value => { if (value) navigate('?mes=' + monthKey(year, Number(value))) }} />
    </div>}>
      {data.problem && <div className="opme-body"><Progress problem={data.problem} />
        <div><Button variant="outline" size="sm" onClick={data.reload}>Tentar de novo</Button></div></div>}
      {data.loading ? <><span className="sr-only" role="status">Contando as pastas de cada mês…</span><RowsSkeleton /></> : rows.length ? <ul className="opme-list" aria-label={'Meses de ' + year}>
        {rows.map(({ month, name, dir, rows: folders }) => <li key={month}>
          <Link className="opme-row" to={'?mes=' + monthKey(year, month)}>
            <span className="opme-name"><strong>{name}</strong>{dir && <small>{dir.name}</small>}</span>
            <span className="opme-count">{folders.length ? plural(folders.length, 'pasta') : 'Nenhuma pasta'}</span>
            <span className="opme-tags">{statusOrder.map(status => {
              const total = folders.filter(r => r.status === status).length
              return total > 0 && <StatusTag key={status} status={status} count={count(total)} />
            })}</span>
            <ChevronRight size={18} aria-hidden="true" />
          </Link></li>)}
      </ul> : <Empty icon={FolderSearch} title={'Nenhum mês em ' + year}>Escolha outro ano ou comece um novo processo.</Empty>}
    </SectionPanel>
  </div>
}
