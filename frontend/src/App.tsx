import { useEffect } from 'react'
import { identity } from '@/brand/appearance'
import { HomePage } from './pages/HomePage'
import { useLocation, BrowserRouter, Link, Navigate, Route, Routes } from 'react-router-dom'
import { SessionProvider } from './auth/SessionProvider'
import { Shell } from './components/layout/Shell'
import { LoginPage } from './pages/LoginPage'
import { ModulePage } from './pages/ModulePage'
import { ProductPage } from './pages/ProductPage'
import { AboutPage, PrivacyPage } from './pages/PublicPages'
import { modules, pageForPath, productPath } from './modules'


function PageTitle() {
  const { pathname } = useLocation()
  useEffect(() => {
    document.title = pageForPath(pathname).name + ' · ' + identity.name
  }, [pathname])
  return null
}

export default function App() {
  return <BrowserRouter><PageTitle /><SessionProvider><Routes>
    <Route path="/" element={<Navigate replace to="/Home" />} />
    <Route path="/Login" element={<LoginPage />} />
    <Route path="/sobre" element={<AboutPage />} />
    <Route path="/privacidade" element={<PrivacyPage />} />
    <Route element={<Shell />}>
      <Route path="/Home" element={<HomePage />} />
      {modules.flatMap(m => [m.path, ...m.aliases].map(path =>
        <Route key={path} path={path} element={<ModulePage name={m.name} restricted={m.restricted} />} />))}
      <Route path={productPath + '/:codigo?'} element={<ProductPage />} />
      <Route path="/acesso-negado" element={<><p>Seu perfil não tem acesso a este módulo. Fala com quem administra o Fiora.</p><Link to="/Home">Voltar ao início</Link></>} />
    </Route>
    <Route path="*" element={<main><h1>Essa página sumiu igual caneta do almoxarifado.</h1><p>O endereço pode ter mudado. Volta pro início e segue pelo menu.</p><Link to="/Home">Voltar pro início</Link></main>} />
  </Routes></SessionProvider></BrowserRouter>
}
