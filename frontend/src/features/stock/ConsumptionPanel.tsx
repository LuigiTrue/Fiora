import { useCallback, useState } from 'react'
import { HistoryPlot } from '@/features/inventory-dashboard/HistoryPlot'
import { Banknote, CircleGauge, PackageCheck, Search } from 'lucide-react'
import { getConsumption, type ConsumptionFilter, type ConsumptionRow } from '@/api/consumption'
import { Button } from '@/components/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogTitle, DialogTrigger } from '@/components/ui/dialog'
import { Input } from '@/components/ui/input'
import { useServiceRead } from '@/lib/useServiceRead'
import { brl, ItemName, Metric, period, qty, Table } from './presentation'
import { priceOrigin } from './priceSource'
import { StockLoading } from './StockLoading'
import { StockSelect } from './StockSelect'

type Overview = Awaited<ReturnType<typeof getConsumption>>
const filters = ['Todos os produtos', 'Com sinal de atenção', 'Sem preço', 'Competência parcial', 'Aumento de consumo', 'Redução de consumo']
const percent = (n?: number | null) => n == null ? 'Indisponível' : qty(n) + '%'

function Summary({ data }: { data: Overview }) {
  const month = data.history.find(entry => entry.month === data.month)
  const end = new Date(data.month + 'T00:00:00Z')
  const shortMonth = new Intl.DateTimeFormat('pt-BR', { month: 'short', timeZone: 'UTC' })
  const points = Array.from({ length: 12 }, (_, i) => {
    const day = new Date(Date.UTC(end.getUTCFullYear(), end.getUTCMonth() - 11 + i, 1))
    const entry = data.history.find(record => record.month === day.toISOString().slice(0, 10))
    return { label: shortMonth.format(day), description: period(day.toISOString()), value: entry?.knownValue ?? null }
  })
  return <><div className="stk-metrics">
    <Metric icon={Banknote} label="Consumo valorizado" value={month ? brl(month.knownValue) : 'Sem registro'} detail={period(data.month)} />
    <Metric icon={PackageCheck} label="Produtos com preço" value={month ? qty(month.pricedItems) + ' de ' + qty(month.itemCount) : 'Sem registro'} />
    <Metric icon={CircleGauge} label="Produtos com cobertura parcial" value={qty(month?.partialItems)} />
  </div><section className="stk-panel"><h2>Histórico de consumo valorizado</h2>
    <p className="stk-caption">Valores conhecidos nas competências registradas nos últimos 12 meses.</p>
    {data.history.length ? <HistoryPlot label="Consumo valorizado mensal" points={points} /> : <p>Nenhuma competência registrada neste período.</p>}
  </section></>
}

function ItemDetails({ item, month }: { item: ConsumptionRow; month: string }) {
  return <Dialog><DialogTrigger asChild><Button size="sm" variant="outline" aria-label={'Detalhes de ' + item.name}>Detalhes</Button></DialogTrigger>
    <DialogContent><DialogTitle>{item.name}</DialogTitle><DialogDescription>{item.code} · {period(month)}</DialogDescription>
      <dl className="stk-facts">{[
        ['Quantidade consumida', qty(item.quantity, item.unit)], ['Média diária', qty(item.average, item.unit)],
        ['Dias registrados', qty(item.days)], ['Cobertura', item.complete ? 'Completa' : 'Parcial'],
        ['Preço unitário', brl(item.price)], ['Fonte do preço', priceOrigin(item.priceSource, item.priceMonth, month)], ['Valor consumido', brl(item.value)],
        ['Quantidade do mês anterior', qty(item.previousQuantity, item.unit)], ['Variação mensal', percent(item.variation)],
      ].map(([label, value]) => <div key={label}><dt>{label}</dt><dd>{value}</dd></div>)}</dl>
    </DialogContent></Dialog>
}

export function ConsumptionPanel({ view }: { view: 'dashboard' | 'analysis' | 'products' }) {
  const [input, setInput] = useState('')
  const [query, setQuery] = useState({ search: '', filter: 0 as ConsumptionFilter, page: 1 })
  const read = useCallback((signal: AbortSignal) => getConsumption(query.search, query.filter, query.page, signal), [query])
  const { data, loading, error, retry } = useServiceRead(read)
  const table = view !== 'dashboard'
  return <div className="stk-page">
    {table && <form className="stk-tools" onSubmit={event => { event.preventDefault(); setQuery({ ...query, search: input.trim(), page: 1 }) }}>
      <label className="stk-search"><Search size={16} aria-hidden="true" /><Input type="search" maxLength={255} value={input}
        aria-label="Nome ou código do produto" placeholder="Nome ou código do produto" onChange={e => setInput(e.target.value)} /></label>
      <Button type="submit" variant="outline">Buscar</Button>
      <StockSelect label="Filtrar consumo" value={String(query.filter)} onChange={v => setQuery({ ...query, filter: Number(v) as ConsumptionFilter, page: 1 })}
        options={filters.map((label, i) => ({ value: String(i), label }))} />
    </form>}
    {loading && <StockLoading section="consumo" />}
    {error && <section className="stk-panel"><p role="alert">Falha ao consultar o consumo. {error}</p><Button onClick={retry}>Tentar novamente</Button></section>}
    {data && <>{view !== 'products' && <Summary data={data} />}
      {table && <section className="stk-panel"><div className="stk-panel-title"><h2>Produtos com consumo</h2><span>{period(data.month)}</span></div>
        <Table title="Produtos com consumo registrado" columns={['Produto', 'Quantidade', 'Média diária', 'Valor consumido', 'Variação', 'Ficha']}>
          {data.items.map(item => <tr key={item.itemId}><th scope="row"><ItemName name={item.name ?? 'Sem descrição'} code={item.code ?? ''} /></th>
            <td data-label="Quantidade">{qty(item.quantity, item.unit)}</td><td data-label="Média diária">{qty(item.average, item.unit)}</td>
            <td data-label="Valor consumido">{brl(item.value)}</td><td data-label="Variação">{percent(item.variation)}</td>
            <td data-label="Ficha"><ItemDetails item={item} month={data.month} /></td></tr>)}
        </Table>
        {data.count === 0 && <p role="status">Nenhum consumo nessa consulta. Ou ninguém usou, ou dispensaram sem prescrição e sem lançar. Tenta outro período ou tira algum filtro.</p>}
        {data.count > 0 && <div className="stk-tools"><span>{qty(data.count)} {data.count === 1 ? 'produto' : 'produtos'} · Página {data.page} de {data.pages}</span>
          <Button variant="outline" disabled={data.page <= 1} onClick={() => setQuery({ ...query, page: data.page - 1 })}>Anterior</Button>
          <Button variant="outline" disabled={data.page >= data.pages} onClick={() => setQuery({ ...query, page: data.page + 1 })}>Próxima</Button>
        </div>}
      </section>}</>}
  </div>
}
