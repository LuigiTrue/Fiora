import { Link } from 'react-router-dom'
import { ArrowUpRight } from 'lucide-react'
import { useSession } from '@/auth/SessionProvider'
import { moduleIcons } from '@/components/layout/module-icons'
import { AccessNotice } from '@/features/access/AccessNotice'
import { HomeDashboard, HomeHeader } from '@/features/home-dashboard/HomeDashboard'
import { can, modulesFor } from '@/modules'

export function HomePage() {
  const { user } = useSession()
  if (can(user, 'OverviewView')) return <HomeDashboard />
  // Sem o painel, a API recusaria os números: ficam os atalhos do que a pessoa abre.
  return <><HomeHeader />
    <div className="hd-page">
      {!user?.features.length ? <AccessNotice title="Seu usuário ainda não tem acesso">
        Nenhum estoque, tipo de produto ou funcionalidade foi liberado para você. Procure quem administra o Fiora.</AccessNotice>
        : <nav className="fv-directory" aria-label="Suas telas"><h2>Suas telas</h2><div>{modulesFor(user).map(m => {
          const Icon = moduleIcons[m.path]
          return <Link key={m.path} to={m.href}><Icon aria-hidden="true" />{m.name}<ArrowUpRight aria-hidden="true" /></Link>
        })}</div></nav>}
    </div></>
}
