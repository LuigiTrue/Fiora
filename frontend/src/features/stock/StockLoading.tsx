import { Skeleton } from '@/components/ui/skeleton'
import './stock.css'

export type StockSection = 'items' | 'consumo' | 'abc' | 'xyz' | 'validade' | 'carrinhos' | 'acuracia' | 'transferencias' | 'sheet'

function Metrics({ count = 3 }: { count?: number }) {
  return <div className="stk-metrics">{Array.from({ length: count }, (_, i) =>
    <div className="stk-metric" key={i}><Skeleton /><Skeleton className="stk-sk-value" /></div>)}</div>
}

function Rows({ count = 5, columns = 4 }: { count?: number; columns?: number }) {
  return <div className="stk-sk-table">{Array.from({ length: count }, (_, i) => <div key={i}>
    {Array.from({ length: columns }, (_, j) => <Skeleton key={j} />)}
  </div>)}</div>
}

function Panel({ section, history = false }: { section: StockSection; history?: boolean }) {
  const filter = ['consumo', 'xyz', 'validade', 'carrinhos'].includes(section)
  return <div className="stk-panel">
    <div className="stk-panel-title"><Skeleton className="stk-sk-title" />{filter && <Skeleton className="stk-sk-filter" />}</div>
    {section === 'items' && <div className="stk-tools"><Skeleton className="stk-search stk-sk-filter" /><Skeleton className="stk-sk-filter" />{import.meta.env.DEV && <Skeleton className="stk-sk-filter" />}</div>}
    {section === 'abc' && <Skeleton className="stk-sk-segments" />}
    <Rows count={history ? 3 : section === 'transferencias' ? 2 : 5} columns={{ items: 5, abc: 7, xyz: 4, validade: 6, carrinhos: 6, acuracia: 6, transferencias: 5, sheet: 2, consumo: history ? 4 : 6 }[section]} />
  </div>
}

export function StockLoading({ section, showTabs = false }: { section: StockSection; showTabs?: boolean }) {
  return <div className="stk-loading" role="status"><span className="sr-only">Carregando {section === 'sheet' ? 'detalhes do produto' : 'dados de estoque'}…</span>
    <div aria-hidden="true">
      {showTabs && <div className="stk-sk-tabs">{Array.from({ length: section === 'items' ? 2 : 5 }, (_, i) => <Skeleton key={i} />)}</div>}
      {section === 'sheet' && <div className="stk-sk-sheet-title"><Skeleton className="stk-sk-title" /><Skeleton /></div>}
      {!['xyz','transferencias'].includes(section) && <Metrics count={section === 'sheet' ? 2 : 3} />}
      {section === 'consumo' && <div className="stk-panel"><Skeleton className="stk-sk-title" /><div className="stk-sk-chart">{[1,2,3,4].map(i => <div key={i}><Skeleton /><Skeleton /></div>)}</div></div>}
      {section === 'sheet' ? <><h3><Skeleton /></h3><Rows columns={2} /><h3><Skeleton /></h3><div className="stk-lot"><Rows count={2} columns={2} /></div></> : <Panel section={section} />}
      {section === 'consumo' && <Panel section={section} history />}
    </div></div>
}
