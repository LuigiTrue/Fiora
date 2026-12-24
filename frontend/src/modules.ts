import { activeFilters } from './lib/stockFilters'
import type { Pendency } from './lib/trackingFilters'

export const trackingPath = '/NotasFiscais/Acompanhamento'
export const trackingTitle = 'Acompanhamento de Notas Fiscais'
export const capturePath = '/NotasFiscais/Captura'
export const captureTitle = 'Captura de Notas Fiscais'
export const deliveriesPath = '/PedidoCompras/Entregas'
export const deliveriesTitle = 'Acompanhamento de Entregas'
export const stockItemsPath = '/Estoque/Itens'
/** Ficha do produto: fora do menu; abre pelos nomes de produto e pela busca da própria tela. */
export const productPath = '/Estoque/Produto'
export const productTitle = 'Ficha do produto'
export const productHref = (code: string) => productPath + '/' + encodeURIComponent(code)
/** Perfis que gravam (a mesma regra da API, política EditOperations). A Consulta só lê. */
export const canEditOperations = (roles: string[]) => roles.some(role => ['Admin', 'Farmacia', 'Almoxarifado'].includes(role))
export const canCapture = canEditOperations

/** Sobretítulo e descrição do cabeçalho, no tom da referência. Uma linha por tela. */
const stock = 'CONTROLE DE SUPRIMENTOS', purchasing = 'PLANEJAMENTO E ABASTECIMENTO', invoices = 'DOCUMENTOS E RECEBIMENTO'

export const modules = [
  { path: stockItemsPath, name: 'Itens em estoque', restricted: true, aliases: ['/Replacement/ReplacementGrid'],
    eyebrow: stock, description: 'Disponibilidade, consumo e validade em uma visão organizada.' },
  { path: '/StockAnalysis', name: 'Análise de estoque', restricted: true, aliases: ['/StockAnalysis/CurvaABC'],
    eyebrow: stock, description: 'O que está acabando, parado ou fora do lugar.' },
  { path: '/DataUpdates', name: 'Atualização de dados', restricted: true, aliases: ['/DateUpdates'],
    eyebrow: stock, description: 'Os relatórios do Soul MV que alimentam o Fiora.' },
  { path: '/PedidoCompras', name: 'Pedidos de compras', restricted: true, aliases: [],
    eyebrow: purchasing, description: 'Acompanhe suas necessidades, cotações e pedidos de compra.' },
  { path: deliveriesPath, name: deliveriesTitle, restricted: true, aliases: [],
    eyebrow: purchasing, description: 'O que cada fornecedor ainda precisa entregar, item por item.' },
  { path: trackingPath, name: trackingTitle, restricted: true, aliases: [],
    eyebrow: invoices, description: 'Do recebimento à assinatura. Cada documento em seu lugar.' },
  { path: capturePath, name: captureTitle, restricted: true, aliases: [],
    eyebrow: invoices, description: 'Da nota lida ao cartão no Trello, com os documentos juntos.' },
  { path: '/Reposicao', name: 'Reposição', restricted: true, aliases: [],
    eyebrow: 'ABASTECIMENTO INTERNO', description: 'Consumo, estoque atual e níveis de abastecimento para decidir o que repor.' },
  { path: '/Configuracoes', name: 'Configurações', restricted: false, aliases: ['/User/Settings'],
    eyebrow: 'SEU AMBIENTE', description: 'Produtos, estoques, alertas e conexões do Fiora.' },
] as const

export const homePage = { path: '/Home', name: 'Início', eyebrow: 'SEU CENTRO DE CONTROLE', description: 'Cada suprimento no lugar certo. Cada decisão com clareza.' } as const

type Page = { path: string; name: string; eyebrow?: string; description?: string }
export function pageForPath(pathname: string): Page {
  const path = pathname.toLowerCase().replace(/\/+$/, '')
  if (!path || path === '/home') return homePage
  const module = modules.find(m => [m.path, ...m.aliases].some(route => route.toLowerCase() === path))
  if (module) return module
  if (path === productPath.toLowerCase() || path.startsWith(productPath.toLowerCase() + '/')) return { path: productPath, name: productTitle }
  if (path === '/acesso-negado') return { path, name: 'Acesso não autorizado', description: 'Seu perfil não abre este módulo.' }
  if (path === '/login') return { path, name: 'Entrar' }
  if (path === '/sobre') return { path, name: 'Sobre' }
  if (path === '/privacidade') return { path, name: 'Privacidade' }
  return { path, name: 'Página não encontrada' }
}

export const groups = [
  { label: 'Estoque', paths: [stockItemsPath, '/StockAnalysis', '/DataUpdates', productPath] },
  { label: 'Operações', paths: ['/PedidoCompras', deliveriesPath, capturePath, trackingPath, '/Reposicao'] },
]

/** Endereço do pedido de compras aberto, com a aba escolhida. Serve de volta para Configurações. */
export const orderHref = (id: string, tab?: string) => '/PedidoCompras?pedido=' + encodeURIComponent(id) + (tab ? '&aba=' + encodeURIComponent(tab) : '')
/** Acompanhamento de Entregas já filtrado. */
export const deliveriesHref = (filters: { sc?: string; prazo?: string; de?: string; ate?: string } = {}) => {
  const query = new URLSearchParams(filters).toString()
  return deliveriesPath + (query && '?' + query)
}

/** Acompanhamento de NFs já filtrado por uma pendência. */
export const trackingHref = (pendency: Pendency) => trackingPath + '?pendencia=' + pendency

/** Catálogo de Configurações nos produtos da Reposição com tipo a confirmar ou sem tipo. */
export const toClassifyHref = '/Configuracoes?situacao=confirmar&estoque=reposicao'
export const untypedHref = '/Configuracoes?situacao=sem-tipo&estoque=reposicao'

/** Configurações já no produto, com a volta para a tela de origem. */
export const productSettingsHref = (code: string, from: string) => withReturn('/Configuracoes?produto=' + encodeURIComponent(code), from)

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
