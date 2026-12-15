import { useState } from 'react'
import type { Kind, Registration } from '@/api/imports'
import { date, period, Table } from '@/features/stock/presentation'
import { Button } from '@/components/ui/button'
import { Skeleton } from '@/components/ui/skeleton'
import { monthStatus, type Receipt } from './model'

export function ImportSkeleton() {
  return <div className="stk-panel imp-skeleton" role="status"><span className="sr-only">Puxando o histórico das importações…</span>
    <Skeleton className="stk-sk-title" /><div className="stk-sk-table">{[1,2,3].map(n => <div key={n}><Skeleton /><Skeleton /><Skeleton /></div>)}</div></div>
}

export type ImportTarget = { month: string; previousFile?: string; trigger: HTMLButtonElement }

export function History({ kind, records, receipts, today, loading, error, refresh, allowed, onSelect }: {
  kind: Kind; records: Registration[]; receipts: Receipt[]; today: string; loading: boolean; error: string
  refresh: () => void; allowed: boolean; onSelect: (target: ImportTarget) => void
}) {
  const currentYear = Number(today.slice(0, 4))
  const [year, setYear] = useState(currentYear)
  const firstYear = records.reduce((min, row) => Math.min(min, Number(row.month?.slice(0, 4) || min)), currentYear - 1)
  if (kind === 'PDF') {
    const latest = receipts[0]
    return <section className="stk-panel"><div className="stk-panel-title"><h2>Espelhos de estoque</h2>
      {allowed && <Button onClick={e => onSelect({ month: today.slice(0, 7), previousFile: latest?.name, trigger: e.currentTarget })}>
        {latest ? 'Atualizar arquivo' : 'Anexar espelho'}</Button>}</div>
      <p className="stk-caption">Comprovantes desta sessão. Cada exportação atualiza a posição de estoque vigente.</p>
      <Table title="Espelhos de estoque importados" columns={['Arquivo', 'Registrado em', 'Produtos', 'Situação']}>
        {receipts.length === 0 && <tr><td colSpan={4}>Sem novidade: nenhuma importação nesta sessão.</td></tr>}
        {receipts.map((row, i) => <tr key={i}><th scope="row">{row.name}</th><td data-label="Registrado em">{new Date(row.at).toLocaleString('pt-BR')}</td>
          <td data-label="Produtos">{row.items}</td><td data-label="Situação">Importado</td></tr>)}</Table></section>
  }
  if (loading) return <ImportSkeleton />
  const months = Array.from({ length: 12 }, (_, i) => year + '-' + String(12 - i).padStart(2, '0')).filter(value => value <= today.slice(0, 7))
  const kindId = { Consumo: 0, Financeiro: 1, Entradas: 2 }[kind]
  return <section className="stk-panel"><div className="stk-panel-title"><h2>Importações por competência</h2>
    <div className="imp-tools"><label>Ano <select value={year} onChange={e => setYear(Number(e.target.value))}>
      {Array.from({ length: currentYear - firstYear + 1 }, (_, i) => <option key={i}>{currentYear - i}</option>)}</select></label>
      <Button variant="outline" onClick={refresh}>Atualizar histórico</Button></div></div>
    {error ? <p role="alert">{error}</p> : <Table title="Última importação por competência"
      columns={['Competência', 'Situação', 'Arquivo registrado', kind === 'Entradas' ? 'Movimentos' : 'Cobertura até', ...(allowed ? ['Ação'] : [])]}>
      {months.map(month => {
        const matches = records.filter(row => row.kind === kindId && row.month?.startsWith(month))
        const saved = matches.find(row => row.status === 2)
        const status = monthStatus(saved ?? matches[0], month, today)
        const label = period(month + '-01')
        const action = saved ? 'Atualizar arquivo' : 'Anexar arquivo'
        return <tr key={month}><th scope="row">{label}</th>
          <td data-label="Situação"><span className="stk-tag">{status}</span></td>
          <td data-label="Arquivo registrado">{saved?.fileName ?? '—'}{saved?.registeredAt && <small className="stk-code">
            {new Date(saved.registeredAt).toLocaleString('pt-BR')}</small>}</td>
          <td data-label={kind === 'Entradas' ? 'Movimentos' : 'Cobertura até'}>{kind === 'Entradas' ? saved?.entryCount ?? '—' : saved?.through ? date(saved.through) : '—'}</td>
          {allowed && <td data-label="Ação"><Button variant="outline" aria-label={action + ' de ' + label}
            onClick={e => onSelect({ month, previousFile: saved ? saved.fileName || 'Arquivo registrado' : undefined, trigger: e.currentTarget })}>
            {action}</Button></td>}</tr>
      })}</Table>}</section>
}
