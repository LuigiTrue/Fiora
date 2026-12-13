import { Tabs } from 'radix-ui'
import type { Session } from '@/api/client'
import { PageTabList } from '@/components/ui/PageTabList'
import SupplyPanel from './SupplyPanel'
import { StockErrors } from './StockErrors'
import { Loans } from './Loans'
import './operations.css'

const tabs = [
  { id: 'supply', label: 'Reposição' },
  { id: 'errors', label: 'Registro de erros de estoque' },
  { id: 'loans', label: 'Empréstimos Realizados' },
]

export default function OperationsPage({ user }: { user: Session }) {
  return <div className="stk-page op-page">
    <Tabs.Root defaultValue="supply"><PageTabList label="Operacional" tabs={tabs} />
      <Tabs.Content value="supply"><SupplyPanel user={user} /></Tabs.Content>
      <Tabs.Content value="errors"><StockErrors user={user} /></Tabs.Content>
      <Tabs.Content value="loans"><Loans /></Tabs.Content>
    </Tabs.Root></div>
}
