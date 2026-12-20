import { Tabs } from 'radix-ui'
import type { Session } from '@/api/client'
import { PageTabList } from '@/components/ui/PageTabList'
import { StockErrors } from './StockErrors'
import { Loans } from './Loans'
import './operations.css'

// A reposição do 997, do 998 e do 1059 tem tela própria (/Reposicao); aqui ficam as contagens e os empréstimos.
const tabs = [
  { id: 'errors', label: 'Registro de erros de estoque' },
  { id: 'loans', label: 'Empréstimos Realizados' },
]

export default function OperationsPage({ user }: { user: Session }) {
  return <div className="stk-page op-page">
    <Tabs.Root defaultValue="errors"><PageTabList label="Operacional" tabs={tabs} />
      <Tabs.Content value="errors"><StockErrors user={user} /></Tabs.Content>
      <Tabs.Content value="loans"><Loans /></Tabs.Content>
    </Tabs.Root></div>
}
