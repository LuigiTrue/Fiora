import { activeFilters } from './lib/stockFilters'

export const trackingPath = '/NotasFiscais/Acompanhamento'
export const trackingTitle = 'Acompanhamento de Notas Fiscais'
export const capturePath = '/NotasFiscais/Captura'
export const captureTitle = 'Captura de Notas Fiscais'
export const stockItemsPath = '/Estoque/Itens'
/** Ficha do produto: fora do menu; abre pelos nomes de produto e pela busca da própria tela. */
export const productPath = '/Estoque/Produto'
export const productTitle = 'Ficha do produto'
export const productHref = (code: string) => productPath + '/' + encodeURIComponent(code)
/** Perfis que gravam (a mesma regra da API, política EditOperations). A Consulta só lê. */
export const canEditOperations = (roles: string[]) => roles.some(role => ['Admin', 'Farmacia', 'Almoxarifado'].includes(role))
export const canCapture = canEditOperations

export const modules = [
  { path: stockItemsPath, name: 'Itens em estoque', restricted: true, aliases: ['/Replacement/ReplacementGrid'] },
  { path: '/StockAnalysis', name: 'Análise de estoque', restricted: true, aliases: ['/StockAnalysis/CurvaABC'] },
  { path: '/DataUpdates', name: 'Atualização de dados', restricted: true, aliases: ['/DateUpdates'] },
  { path: '/PedidoCompras', name: 'Pedidos de compras', restricted: true, aliases: [] },
  { path: trackingPath, name: trackingTitle, restricted: true, aliases: [] },
  { path: capturePath, name: captureTitle, restricted: true, aliases: [] },
  { path: '/Reposicao', name: 'Reposição', restricted: true, aliases: [] },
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
  if (path === '/sobre') return { path, name: 'Sobre' }
  if (path === '/privacidade') return { path, name: 'Privacidade' }
  return { path, name: 'Página não encontrada' }
}

export const groups = [
  { label: 'Estoque', paths: [stockItemsPath, '/StockAnalysis', '/DataUpdates', productPath] },
  { label: 'Operações', paths: ['/PedidoCompras', capturePath, trackingPath, '/Reposicao'] },
]

/** Endereço do pedido de compras aberto, com a aba escolhida. Serve de volta para Configurações. */
export const orderHref = (id: string, tab?: string) => '/PedidoCompras?pedido=' + encodeURIComponent(id) + (tab ? '&aba=' + encodeURIComponent(tab) : '')
/** Aba Acompanhamento da lista de pedidos, aberta no pedido aprovado. */
export const arrivalsHref = (id: string) => '/PedidoCompras?aba=acompanhamento&acompanhar=' + encodeURIComponent(id)

/**
 * Lê o `?voltar=` de uma tela aberta a partir de outra (a Ficha aberta de Itens em estoque, o atalho para Configurações).
 * Só aceita caminhos internos conhecidos, para o link não levar para fora do Fiora. `trail` são os filtros da lista de origem.
 */
export function returnTarget(search: string) {
  const to = new URLSearchParams(search).get('voltar')
  if (!to || !to.startsWith('/') || to.startsWith('//') || to.includes('\\')) return null
  const page = pageForPath(to.split(/[?#]/)[0])
  if (page.path !== homePage.path && !modules.some(m => m.path === page.path) && page.path !== productPath) return null
  const order = page.path === '/PedidoCompras' && new URLSearchParams(to.split('?')[1] ?? '').has('pedido')
  const trail = page.path === stockItemsPath ? activeFilters(to.split('?')[1] ?? '').map(f => f.label) : []
  return { to, name: order ? 'Pedido de compras' : page.name, label: order ? 'Voltar ao pedido' : 'Voltar para ' + page.name, trail }
}

/** Acrescenta a volta a um link interno: o destino mostra no caminho de navegação de onde o usuário veio. */
export const withReturn = (href: string, from: string) => href + (href.includes('?') ? '&' : '?') + 'voltar=' + encodeURIComponent(from)
