import { useState } from 'react'
import { Tabs } from 'radix-ui'
import type { Session } from '@/api/client'
import { registrations, type Kind } from '@/api/imports'
import { useServiceRead } from '@/lib/useServiceRead'
import { PageTabList } from '@/components/ui/PageTabList'
import { ImportPanel } from './ImportPanel'
import { DataHealthPanel } from './DataHealthPanel'
import { PositionPanel } from './PositionPanel'
import { brasiliaDay, readReceipts, tabs, type Receipt } from './model'
import './imports.css'

const pageTabs = [{ id: 'Situacao', label: 'Situação dos dados' }, ...tabs, { id: 'Posicao', label: 'Posição mensal' }]

export default function DataUpdatesPage({ user, only }: { user: Session; only?: Kind }) {
  // ?aba=Posicao abre direto a posição mensal.
  const [tab, setTab] = useState<string>(() => pageTabs.find(t => t.id === new URLSearchParams(window.location.search).get('aba'))?.id ?? 'Situacao')
  const { data, loading, error, retry } = useServiceRead(registrations, only !== 'PDF')
  const key = 'fiora-vital.stock-imports.v1.' + encodeURIComponent(user.username)
  const [receipts, setReceipts] = useState(() => readReceipts(key))
  const canEdit = user.roles.some(role => ['Admin', 'Farmacia', 'Almoxarifado'].includes(role))
  function recordReceipt(row: Receipt) {
    const next = [row, ...receipts]
    try { sessionStorage.setItem(key, JSON.stringify(next)) } catch { /* Disponível em memória durante a visita. */ }
    setReceipts(next)
  }

  const panel = (id: Kind) => <ImportPanel kind={id} allowed={id === 'PDF' || canEdit} today={brasiliaDay()}
    records={data ?? []} receipts={receipts} loading={loading} historyError={error ?? ''} refresh={retry} onReceipt={recordReceipt} />
  if (only) return <div className="stk-page imp-page">{panel(only)}</div>
  return <div className="stk-page imp-page"><Tabs.Root value={tab} onValueChange={setTab}>
    <PageTabList label="Atualização de dados" tabs={pageTabs} />
    <Tabs.Content value="Situacao" hidden={tab !== 'Situacao'}><DataHealthPanel /></Tabs.Content>
    {tabs.map(({ id }) => <Tabs.Content key={id} value={id} forceMount hidden={tab !== id}>{panel(id)}</Tabs.Content>)}
    <Tabs.Content value="Posicao" hidden={tab !== 'Posicao'}><PositionPanel /></Tabs.Content>
  </Tabs.Root></div>
}
