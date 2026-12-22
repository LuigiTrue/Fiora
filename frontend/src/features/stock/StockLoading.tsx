import { Skeleton } from '@/components/ui/skeleton'
import './stock.css'

export type StockSection = 'criticos' | 'atencao' | 'abc' | 'xyz' | 'validade' | 'carrinhos' | 'acuracia' | 'transferencias'

const columns: Record<StockSection, number> = { criticos: 7, atencao: 6, abc: 7, xyz: 4, validade: 6, carrinhos: 6, acuracia: 6, transferencias: 5 }

export function StockLoading({ section }: { section: StockSection }) {
  const metrics = ['abc', 'validade', 'carrinhos', 'acuracia'].includes(section)
  const filter = ['criticos', 'atencao', 'xyz', 'validade', 'carrinhos'].includes(section)
  return <div className="stk-loading" role="status"><span className="sr-only">Carregando dados de estoque…</span>
    <div aria-hidden="true">
      {metrics && <div className="stk-metrics">{[0, 1, 2].map(i => <div className="stk-metric" key={i}><Skeleton /><Skeleton className="stk-sk-value" /></div>)}</div>}
      <div className="stk-panel">
        <div className="stk-panel-title"><Skeleton className="stk-sk-title" />{filter && <Skeleton className="stk-sk-filter" />}</div>
        {section === 'abc' && <Skeleton className="stk-sk-segments" />}
        <div className="stk-sk-table">{Array.from({ length: section === 'transferencias' ? 2 : 5 }, (_, i) => <div key={i}>
          {Array.from({ length: columns[section] }, (_, j) => <Skeleton key={j} />)}</div>)}</div>
      </div>
    </div></div>
}
