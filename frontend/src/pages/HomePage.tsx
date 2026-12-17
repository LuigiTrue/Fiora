import { Link } from 'react-router-dom'
import { ArrowUpRight, LockKeyhole } from 'lucide-react'
import { useSession } from '@/auth/SessionProvider'
import { moduleIcons } from '@/components/layout/module-icons'
import { HomeDashboard, HomeHeader } from '@/features/home-dashboard/HomeDashboard'
import { modules } from '@/modules'

function Directory({ open }: { open?: boolean }) {
  const { user } = useSession()
  return <details className="fv-directory" open={open || undefined}><summary>Acesso aos módulos</summary><div>
    {modules.filter(m => !m.restricted || user?.canReadModules).map(m => {
      const Icon = moduleIcons[m.path]
      return <Link key={m.path} to={m.path}><Icon aria-hidden="true" />{m.name}<ArrowUpRight aria-hidden="true" /></Link>
    })}</div></details>
}

export function HomePage() {
  const { user } = useSession()
  // Perfil sem leitura dos módulos: a API recusaria o painel. Sem piada aqui: é acesso.
  if (!user?.canReadModules) return <><HomeHeader />
    <div className="hd-page">
      <p className="hd-notice" role="status"><LockKeyhole size={16} aria-hidden="true" />
        <span>Seu perfil ainda não tem acesso aos indicadores de estoque. Peça a liberação à administração do Fiora; os módulos do seu perfil estão abaixo.</span></p>
      <Directory open />
    </div></>
  return <><HomeDashboard /><Directory /></>
}
