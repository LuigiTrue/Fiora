export const trackingPath = '/NotasFiscais/Acompanhamento'
export const trackingTitle = 'Acompanhamento de Notas Fiscais'
export const capturePath = '/NotasFiscais/Captura'
export const captureTitle = 'Captura de Notas Fiscais'
/** Ficha do produto: fora do menu; abre pelos nomes de produto e pela busca da própria tela. */
export const productPath = '/Estoque/Produto'
export const productTitle = 'Ficha do produto'
export const productHref = (code: string) => productPath + '/' + encodeURIComponent(code)
export const canCapture = (roles: string[]) => roles.some(role => ['Admin', 'Farmacia', 'Almoxarifado'].includes(role))

export const modules = [
  { path: '/Estoque/Itens', name: 'Itens em estoque', restricted: true, aliases: ['/Replacement/ReplacementGrid'] },
  { path: '/StockAnalysis', name: 'Análise de estoque', restricted: true, aliases: ['/StockAnalysis/CurvaABC'] },
  { path: '/DataUpdates', name: 'Atualização de dados', restricted: true, aliases: ['/DateUpdates'] },
  { path: '/PedidoCompras', name: 'Pedidos de compras', restricted: true, aliases: [] },
  { path: trackingPath, name: trackingTitle, restricted: true, aliases: [] },
  { path: capturePath, name: captureTitle, restricted: true, aliases: [] },
  { path: '/Operacional', name: 'Operacional', restricted: true, aliases: [] },
  { path: '/Configuracoes', name: 'Configurações', restricted: false, aliases: ['/User/Settings'] },
] as const

export const homePage = { path: '/Home', name: 'Início' } as const

export function pageForPath(pathname: string) {
  const path = pathname.toLowerCase().replace(/\/+$/, '')
  if (!path || path === '/home') return homePage
  const module = modules.find(m => [m.path, ...m.aliases].some(route => route.toLowerCase() === path))
  if (module) return module
  if (path === productPath.toLowerCase() || path.startsWith(productPath.toLowerCase() + '/')) return { path: productPath, name: productTitle }
  if (path === '/acesso-negado') return { path, name: 'Acesso não autorizado' }
  if (path === '/login') return { path, name: 'Entrar' }
  return { path, name: 'Página não encontrada' }
}

export const groups = [
  { label: 'Estoque', paths: ['/Estoque/Itens', '/StockAnalysis', '/DataUpdates', productPath] },
  { label: 'Operações', paths: ['/PedidoCompras', capturePath, trackingPath, '/Operacional'] },
]
