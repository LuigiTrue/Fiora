import { lazy, Suspense } from 'react'
import { Tabs } from 'radix-ui'
import { Link, Navigate, useSearchParams } from 'react-router-dom'
import { ArrowLeft } from 'lucide-react'
import type { Session } from '@/api/client'
import { PageTabList } from '@/components/ui/PageTabList'
import { Button } from '@/components/ui/button'
import { can, connections, returnTarget, toClassifyHref, withReturn } from '@/modules'
import { AccountSettings } from './AccountSettings'
import CatalogTab from './CatalogTab'
import { SettingsLoading } from './SettingsLoading'
import { StockSettings } from './StockSettings'
import './settings.css'
import './catalog.css'

const TermsTab = lazy(() => import('./TermsTab'))
const AlertSettings = lazy(() => import('./AlertSettings'))
const IntegrationSettings = lazy(() => import('./IntegrationSettings'))
const UsersTab = lazy(() => import('@/features/access/UsersTab'))

export default function SettingsPage({ user }: { user: Session }) {
  const [params, setParams] = useSearchParams()
  const back = returnTarget(params.toString())
  const asked = params.get('aba') ?? ''
  // A aba Tipos de produto virou um filtro do catálogo.
  if (asked === 'types') return <Navigate replace to={back ? withReturn(toClassifyHref, back.to) : toClassifyHref} />
  const connection = connections.includes(asked) ? asked : undefined
  const sections = [
    ...(can(user, 'CatalogView') ? [
      { id: 'products', label: 'Produtos', content: <CatalogTab /> },
      { id: 'terms', label: 'Classificação', content: <TermsTab admin={user.admin} /> },
      { id: 'stores', label: 'Estoques', content: <StockSettings /> },
      { id: 'alerts', label: 'Alertas', content: <AlertSettings /> },
    ] : []),
    ...(user.admin ? [{ id: 'users', label: 'Usuários', content: <UsersTab me={user.username} /> }] : []),
    ...(user.admin || can(user, 'InvoicesEdit') ? [{ id: 'integrations', label: 'Integrações', content: <IntegrationSettings user={user} focus={connection} /> }] : []),
    { id: 'account', label: 'Conta', content: <AccountSettings user={user} /> },
  ]
  // A aba fica em ?aba=, e a primeira sai sem parâmetro. Trocar de aba mantém só a volta para a tela de origem.
  const tab = sections.find(s => s.id === (connection ? 'integrations' : asked))?.id ?? sections[0].id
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
