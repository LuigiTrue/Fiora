import { lazy, Suspense } from 'react'
import { Tabs } from 'radix-ui'
import { useLocation } from 'react-router-dom'
import type { Session } from '@/api/client'
import { PageTabList } from '@/components/ui/PageTabList'
import { canCapture } from '@/modules'
import { AccountSettings } from './AccountSettings'
import { CatalogSettings } from './CatalogSettings'
import { SettingsLoading } from './SettingsLoading'
import './settings.css'

const TrelloSettings = lazy(() => import('./TrelloSettings'))
const FolderSettings = lazy(() => import('./FolderSettings'))
const DocumentSettings = lazy(() => import('./DocumentSettings'))

export default function SettingsPage({ user }: { user: Session }) {
  const admin = user.roles.includes('Admin')
  // ?aba=stores abre direto a aba pedida, como no aviso de estoques pendentes do pedido de compras.
  const asked = new URLSearchParams(useLocation().search).get('aba')
  const sections = [
    ...(user.canReadModules ? [
      { id: 'products', label: 'Produtos', content: <CatalogSettings kind="products" /> },
      { id: 'stores', label: 'Estoques', content: <CatalogSettings kind="stores" /> },
    ] : []),
    ...(canCapture(user.roles) ? [{ id: 'documents', label: 'Integrações documentais', content:
      <div className="grid gap-5"><FolderSettings username={user.username} />{admin && <DocumentSettings />}</div> }] : []),
    ...(admin ? [{ id: 'trello', label: 'Trello', content: <TrelloSettings /> }] : []),
    { id: 'account', label: 'Conta', content: <AccountSettings user={user} /> },
  ]
  return <div className="cfg-page">
    <Tabs.Root key={String(user.canReadModules)} defaultValue={sections.find(s => s.id === asked)?.id ?? sections[0].id}>
      <PageTabList label="Configurações" tabs={sections} />
      {sections.map(({ id, content }) => <Tabs.Content key={id} value={id}>
        <Suspense fallback={<SettingsLoading kind={id === 'account' ? 'account' : 'catalog'} />}>{content}</Suspense>
      </Tabs.Content>)}
    </Tabs.Root></div>
}
