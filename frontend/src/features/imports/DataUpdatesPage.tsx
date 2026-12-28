import { useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import { Tabs } from 'radix-ui'
import type { Session } from '@/api/client'
import { registrations, type Kind } from '@/api/imports'
import { keepScope } from '@/lib/productScope'
import { useServiceRead } from '@/lib/useServiceRead'
import { ProductScope } from '@/components/shared/ProductScope'
import { PageTabList } from '@/components/ui/PageTabList'
import { ImportPanel } from './ImportPanel'
import { DataHealthPanel } from './DataHealthPanel'
import { PositionPanel } from './PositionPanel'
import { brasiliaDay, readReceipts, tabs, type Receipt } from './model'
import { can } from '@/modules'
import './imports.css'

const pageTabs = [{ id: 'Situacao', label: 'Situação dos dados' }, ...tabs, { id: 'Posicao', label: 'Posição mensal' }]

export default function DataUpdatesPage({ user }: { user: Session }) {
  // ?aba=Posicao abre direto a posição mensal.
  const [tab, setTab] = useState<string>(() => pageTabs.find(t => t.id === new URLSearchParams(window.location.search).get('aba'))?.id ?? 'Situacao')
  const [params, setParams] = useSearchParams()
  // A aba vai para o endereço: recarregar com o filtro ligado volta para a posição mensal.
  const choose = (next: string) => { setTab(next); setParams(keepScope(params, next === 'Situacao' ? {} : { aba: next }), { replace: true }) }
  const { data, loading, error, retry } = useServiceRead(registrations)
  const key = 'fiora-vital.stock-imports.v1.' + encodeURIComponent(user.username)
  const [receipts, setReceipts] = useState(() => readReceipts(key))
  const canEdit = can(user, 'ImportsEdit')
  function recordReceipt(row: Receipt) {
    const next = [row, ...receipts]
    try { sessionStorage.setItem(key, JSON.stringify(next)) } catch { /* Disponível em memória durante a visita. */ }
    setReceipts(next)
  }

  const panel = (id: Kind) => <ImportPanel kind={id} allowed={canEdit} today={brasiliaDay()}
    records={data ?? []} receipts={receipts} loading={loading} historyError={error ?? ''} refresh={retry} onReceipt={recordReceipt} />
  return <div className="stk-page imp-page"><Tabs.Root value={tab} onValueChange={choose}>
    <PageTabList label="Atualização de dados" tabs={pageTabs} />
    <Tabs.Content value="Situacao" hidden={tab !== 'Situacao'}><DataHealthPanel /></Tabs.Content>
    {tabs.map(({ id }) => <Tabs.Content key={id} value={id} forceMount hidden={tab !== id}>{panel(id)}</Tabs.Content>)}
    <Tabs.Content value="Posicao" hidden={tab !== 'Posicao'}><ProductScope note="Vale para as diferenças e para os mínimos e máximos. Os totais continuam com todos os produtos."><PositionPanel /></ProductScope></Tabs.Content>
  </Tabs.Root></div>
}
