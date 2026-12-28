import { useCallback, useState, type FormEvent } from 'react'
import { FileCheck2, Scale, Tags } from 'lucide-react'
import { Quantity } from '@/components/shared/Quantity'
import { importPosition, readPosition, type PositionOverview, type PositionSummary } from '@/api/positions'
import { Button } from '@/components/ui/button'
import { Dialog, DialogClose, DialogContent, DialogDescription, DialogHeader, DialogTitle, DialogTrigger } from '@/components/ui/dialog'
import { Skeleton } from '@/components/ui/skeleton'
import { useNotifications } from '@/components/layout/Notifications'
import { brl, date, ItemName, Metric, qty, StockName, Table } from '@/features/stock/presentation'
import { useProductScope, useScoped } from '@/lib/useProductScope'
import { useServiceRead } from '@/lib/useServiceRead'
import { brasiliaDay } from './model'

const signed = (n: number) => (n > 0 ? '+' : '') + qty(n)

function ImportPosition({ done }: { done: (summary: PositionSummary) => void }) {
  const [open, setOpen] = useState(false)
  const [file, setFile] = useState<File | null>(null)
  const [day, setDay] = useState(brasiliaDay())
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)
  const { notify } = useNotifications()
  async function submit(event: FormEvent) {
    event.preventDefault()
    if (!file) return
    if (!file.name.toLowerCase().endsWith('.csv') || !file.size || file.size > 10 * 1024 * 1024) { setError('Selecione o R_POS_EST em CSV, com até 10 MiB.'); return }
    setBusy(true)
    setError('')
    try {
      const summary = await importPosition(file, day)
      setOpen(false)
      notify(`Posição de ${date(summary.positionDate)} importada: ${summary.products} produtos em ${summary.stocks.length} estoques.`)
      done(summary)
    } catch (e) { setError(e instanceof Error ? e.message : 'A posição não foi importada. Tente de novo.') }
    finally { setBusy(false) }
  }
  return <Dialog open={open} onOpenChange={next => { if (!busy) { setOpen(next); setError(''); setFile(null) } }}>
    <DialogTrigger asChild><Button>Importar posição</Button></DialogTrigger>
    <DialogContent className="imp-dialog"><DialogHeader><DialogTitle>Posição mensal de estoque</DialogTitle>
      <DialogDescription>Anexe o R_POS_EST em CSV, como sai do Soul MV. O relatório não traz a data: informe o dia em que foi gerado. Uma nova importação do mesmo dia substitui a anterior.</DialogDescription></DialogHeader>
      <form onSubmit={submit}><fieldset disabled={busy} className="pos-form">
        <div className="imp-fields">
          <label>Data da posição<input type="date" required max={brasiliaDay()} value={day} onChange={e => setDay(e.target.value)} /></label>
          <label>Arquivo CSV<input type="file" accept=".csv" required onChange={e => setFile(e.currentTarget.files?.[0] ?? null)} /><small>Até 10 MiB</small></label>
        </div>
        {error && <p role="alert" className="pos-error">{error}</p>}
        <p role="status" className="imp-message">{busy ? 'Conferindo totais e comparando com o espelho do dia…' : ''}</p>
        <div className="imp-footer"><DialogClose asChild><Button type="button" variant="outline">Cancelar</Button></DialogClose>
          <Button type="submit" disabled={!file}>{busy ? 'Importando…' : 'Importar'}</Button></div>
      </fieldset></form>
    </DialogContent></Dialog>
}

function Differences({ summary }: { summary: PositionSummary }) {
  const [limit, setLimit] = useState(25)
  const differences = useScoped(summary.differences)
  if (!summary.mirrorDay) return <p className="stk-empty">Nenhum espelho importado em {date(summary.positionDate)}. Importe o espelho do mesmo dia para conferir a posição.</p>
  if (summary.differences.length === 0) return <p className="stk-empty">A posição confere com o espelho de {date(summary.mirrorDay)} em todos os {summary.compared} produtos e estoques comparados.</p>
  if (differences.length === 0) return <p className="stk-empty">Nenhuma diferença em produtos desse tipo e espécie.</p>
  return <>
    <Table title="Diferenças entre a posição e o espelho" columns={['Produto', 'Estoque', 'Posição', 'Espelho', 'Diferença']}>
      {differences.slice(0, limit).map(d => <tr key={d.code + d.stockCode}>
        <th scope="row"><ItemName name={d.name} code={d.code} /></th>
        <td data-label="Estoque"><StockName code={d.stockCode} name={d.stockName} /></td>
        <td data-label="Posição">{d.position == null ? 'Fora da posição' : <Quantity value={d.position} unit={d.unit} />}</td>
        <td data-label="Espelho">{d.mirror == null ? 'Fora do espelho' : <Quantity value={d.mirror} unit={d.unit} />}</td>
        <td data-label="Diferença">{signed(d.difference)}</td></tr>)}
    </Table>
    {limit < differences.length && <Button variant="outline" className="pos-more" onClick={() => setLimit(limit + 50)}>
      Mostrar mais ({differences.length - limit} restantes)</Button>}
  </>
}

function Summary({ summary }: { summary: PositionSummary }) {
  const { active } = useProductScope()
  const references = useScoped(summary.references)
  return <>
    <div className="stk-metrics">
      <Metric icon={FileCheck2} label="Produtos na posição" value={qty(summary.products)}
        detail={summary.unknown ? `${summary.unknown} fora do cadastro do Fiora` : 'Todos no cadastro'} />
      <Metric icon={Scale} label="Diferenças com o espelho" value={summary.mirrorDay ? qty(summary.differences.length) : 'Sem espelho'}
        detail={summary.mirrorDay ? `${qty(summary.compared)} comparações em ${date(summary.mirrorDay)}` : 'Nenhum espelho do mesmo dia'} />
      <Metric icon={Tags} label="Com tipo pela espécie" value={qty(summary.withType)} detail="Sugestão usada enquanto o tipo não é gravado" />
    </div>
    <section className="stk-panel">
      <div className="stk-panel-title"><div><h2>Conferência com o espelho</h2>
        <p className="stk-caption">Posição contra o espelho do mesmo dia. Diferenças maiores primeiro.</p></div></div>
      <Differences summary={summary} />
    </section>
    <section className="stk-panel">
      <div className="stk-panel-title"><div><h2>Estoques da posição</h2>
        <p className="stk-caption">Total de {brl(summary.total)}.</p></div></div>
      <Table title="Estoques da posição" columns={['Estoque', 'Produtos', 'Valor', 'Diferenças']}>
        {summary.stocks.map(s => <tr key={s.code}><th scope="row"><StockName code={s.code} name={s.name} /></th><td data-label="Produtos">{s.products}</td>
          <td data-label="Valor">{brl(s.value)}</td><td data-label="Diferenças">{summary.mirrorDay ? s.differences : '—'}</td></tr>)}
      </Table>
    </section>
    <section className="stk-panel">
      <div className="stk-panel-title"><div><h2>Mínimos e máximos do CAF</h2>
        <p className="stk-caption">Só referência: o pedido do Fiora não usa esses valores.</p></div></div>
      {references.length === 0 ? <p className="stk-empty">Nenhum produto {active ? 'desse tipo e espécie' : 'do CAF'} tem mínimo, máximo ou ponto de pedido nesta posição.</p> :
        <Table title="Mínimos e máximos do CAF" columns={['Produto', 'Mínimo', 'Ponto de pedido', 'Máximo', 'Saldo na posição']}>
          {references.map(r => <tr key={r.code}><th scope="row"><ItemName name={r.name} code={r.code} /></th>
            <td data-label="Mínimo"><Quantity value={r.minimum} unit={r.unit} /></td><td data-label="Ponto de pedido"><Quantity value={r.reorderPoint} unit={r.unit} /></td>
            <td data-label="Máximo"><Quantity value={r.maximum} unit={r.unit} /></td><td data-label="Saldo na posição"><Quantity value={r.quantity} unit={r.unit} /></td></tr>)}
        </Table>}
    </section>
  </>
}

function Loading() {
  return <div role="status" aria-busy="true"><span className="sr-only">Abrindo a posição do mês…</span>
    <Skeleton className="pos-sk-head" />
    <div className="stk-metrics">{[1, 2, 3].map(i => <Skeleton key={i} className="pos-sk-metric" />)}</div>
    <div className="stk-panel">{[1, 2, 3, 4].map(i => <Skeleton key={i} className="pos-sk-row" />)}</div>
  </div>
}

export function PositionPanel() {
  const read = useCallback((signal: AbortSignal) => readPosition(signal), [])
  const { data: first, loading, error, retry } = useServiceRead(read)
  const [fresh, setFresh] = useState<PositionOverview>()
  const data = fresh ?? first
  if (loading && !fresh) return <Loading />
  if (error || !data) return <section className="stk-panel"><p role="alert">Falha ao consultar a posição mensal. {error}</p><Button onClick={retry}>Tentar novamente</Button></section>
  const latest = data.latest
  return <>
    <section className="stk-panel pos-head">
      <div><h2>Posição mensal (R_POS_EST)</h2>
        <p className="stk-caption">{latest ? `Posição de ${date(latest.positionDate)} · ${latest.fileName} · importada por ${latest.importedBy || 'usuário'} em ${date(latest.importedAt)}.`
          : 'Nenhuma posição importada. Importe a posição que a gestora gera no início do mês para conferir o espelho e sugerir o tipo dos produtos.'}</p></div>
      {data.editable && <ImportPosition done={summary => setFresh({ ...data, latest: summary, dates: [...new Set([summary.positionDate, ...data.dates])].sort().reverse() })} />}
    </section>
    {latest && <Summary summary={latest} />}
  </>
}
