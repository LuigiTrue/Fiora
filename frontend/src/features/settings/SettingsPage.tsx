import { lazy, Suspense } from 'react'
import { Tabs } from 'radix-ui'
import { Link, useSearchParams } from 'react-router-dom'
import { ArrowLeft } from 'lucide-react'
import type { Session } from '@/api/client'
import { PageTabList } from '@/components/ui/PageTabList'
import { Button } from '@/components/ui/button'
import { canCapture, returnTarget } from '@/modules'
import { AccountSettings } from './AccountSettings'
import { ProductCatalog } from './ProductCatalog'
import { SettingsLoading } from './SettingsLoading'
import { StockSettings } from './StockSettings'
import './settings.css'

const TrelloSettings = lazy(() => import('./TrelloSettings'))
const FolderSettings = lazy(() => import('./FolderSettings'))
const DocumentSettings = lazy(() => import('./DocumentSettings'))
const DriveSettings = lazy(() => import('./DriveSettings'))
const ProductTypes = lazy(() => import('./ProductTypes'))
const AlertSettings = lazy(() => import('./AlertSettings'))

export default function SettingsPage({ user }: { user: Session }) {
  const admin = user.roles.includes('Admin')
  const [params, setParams] = useSearchParams()
  const back = returnTarget(params.toString())
  const sections = [
    ...(user.canReadModules ? [
      { id: 'products', label: 'Produtos', content: <ProductCatalog /> },
      { id: 'stores', label: 'Estoques', content: <StockSettings /> },
      { id: 'types', label: 'Tipos de produto', content: <ProductTypes username={user.username} /> },
      { id: 'alerts', label: 'Alertas', content: <AlertSettings /> },
    ] : []),
    ...(canCapture(user.roles) ? [{ id: 'documents', label: 'Integrações documentais', content:
      <div className="grid gap-5"><FolderSettings username={user.username} />{admin && <DocumentSettings />}</div> }] : []),
    ...(admin ? [{ id: 'trello', label: 'Trello', content: <TrelloSettings /> },
      { id: 'drive', label: 'Google Drive', content: <DriveSettings /> }] : []),
    { id: 'account', label: 'Conta', content: <AccountSettings user={user} /> },
  ]
  // A aba fica em ?aba=, e a primeira sai sem parâmetro. Trocar de aba mantém só a volta para a tela de origem.
  const tab = sections.find(s => s.id === params.get('aba'))?.id ?? sections[0].id
  function choose(next: string) {
    const kept = params.get('voltar')
    setParams({ ...(next !== sections[0].id && { aba: next }), ...(kept && { voltar: kept }) }, { replace: true })
  }
  return <div className="cfg-page">
    {back && <p className="cfg-return" role="note"><span>{back.label === 'Voltar ao pedido'
      ? 'Terminou? Volte ao pedido e aplique as mudanças dos estoques.'
      : 'Terminou por aqui? Volte para onde estava.'}</span>
      <Button asChild variant="outline" size="sm"><Link to={back.to}><ArrowLeft size={16} aria-hidden="true" />{back.label}</Link></Button></p>}
    <Tabs.Root value={tab} onValueChange={choose}>
      <PageTabList label="Configurações" tabs={sections} />
      {sections.map(({ id, content }) => <Tabs.Content key={id} value={id}>
        <Suspense fallback={<SettingsLoading kind={id === 'account' ? 'account' : 'catalog'} />}>{content}</Suspense>
      </Tabs.Content>)}
    </Tabs.Root></div>
}
