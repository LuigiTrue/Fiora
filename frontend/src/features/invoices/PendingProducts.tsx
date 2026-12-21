import { useState } from 'react'
import { Quantity } from '@/components/shared/Quantity'
import { matches } from '@/features/settings/catalog'
import { ProductSearch } from './ProductSearch'
import { Button } from '@/components/ui/button'
import { usePreviewLoading } from '@/lib/usePreviewLoading'
import { ItemName, Table } from '@/features/stock/presentation'
import { InvoiceLoading } from './InvoiceLoading'
import { confirmPosting, useInvoices } from './ledger'

export function PendingProducts({ username }: { username: string }) {
  const [query, setQuery] = useState('')
  const store = useInvoices(username)
  const { loading } = usePreviewLoading()
  const pending = store.book.flatMap(invoice => invoice.lines.filter(line => !line.posted).map(line => ({ invoice, line })))
  const visible = pending.filter(({ line }) => matches(query, line.name, line.code))
  if (loading) return <InvoiceLoading view="pending" />
  return <section className="stk-panel nf-pending">
    <div className="stk-panel-title"><h2>Conferência de lançamentos</h2><span role="status">{visible.length} {visible.length === 1 ? 'pendência' : 'pendências'}</span></div>
    <p className="stk-caption">Confirme cada produto depois de lançá-lo no sistema do hospital.</p>
    <ProductSearch value={query} onChange={setQuery} />
    {visible.length ? <Table title="Produtos não lançados no sistema" columns={['Produto', 'Quantidade', 'Nota / Fornecedor', 'Lançamento']}>
      {visible.map(({ invoice, line }) => <tr key={invoice.id + '/' + line.code}><th scope="row"><ItemName name={line.name} code={line.code} link={false} /></th>
        <td data-label="Quantidade"><Quantity value={line.quantity} unit={line.unit} /></td>
        <td data-label="Nota / Fornecedor">{invoice.number}<small className="stk-code">{invoice.supplier}</small></td>
        <td><Button variant="outline" size="sm" disabled={store.busy} aria-label={'Confirmar lançamento de ' + line.name + ' da nota ' + invoice.number}
          onClick={() => void store.commit(confirmPosting(invoice.id, line.code), 'Lançamento confirmado no hospital.')}>Confirmar lançamento</Button></td>
      </tr>)}</Table> : <p className="stk-empty">{pending.length ? 'Nenhum produto corresponde à pesquisa.' : 'Todos os produtos vinculados estão conferidos.'}</p>}
  </section>
}
