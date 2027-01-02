import type { CardStatus } from './lib/invoiceCards'
import type { Feature, Session } from './api/client'

export const trackingPath = '/NotasFiscais/Acompanhamento'
export const trackingTitle = 'Acompanhamento de Notas Fiscais'
export const capturePath = '/NotasFiscais/Captura'
export const captureTitle = 'Captura de Notas Fiscais'
export const opmePath = '/NotasFiscais/OPME'
export const opmeTitle = 'Notas Fiscais de OPME'
export const deliveriesPath = '/PedidoCompras/Entregas'
export const deliveriesTitle = 'Acompanhamento de Entregas'
export const stockItemsPath = '/Estoque/Itens'
export const purchasingPath = '/PedidoCompras'
/** Nome da tela de compras para quem só tem as SCs. */
export const solicitationsTitle = 'Solicitações de Compras (SC)'
/** Ficha do produto: fora do menu; abre pelos nomes de produto e pela busca da própria tela. */
export const productPath = '/Estoque/Produto'
export const productTitle = 'Ficha do produto'
export const productHref = (code: string) => productPath + '/' + encodeURIComponent(code)

/** Sobretítulo e descrição do cabeçalho, no tom da referência. Uma linha por tela. */
const stock = 'CONTROLE DE SUPRIMENTOS', purchasing = 'PLANEJAMENTO E ABASTECIMENTO', invoices = 'DOCUMENTOS E RECEBIMENTO'

/** `needs`: basta uma das funcionalidades para a tela aparecer; vazio abre para qualquer usuário. A API confere tudo de novo. */
export const modules = [
  { path: stockItemsPath, name: 'Itens em estoque', needs: ['StockView'], aliases: ['/Replacement/ReplacementGrid'],
    eyebrow: stock, description: 'Disponibilidade, consumo e validade em uma visão organizada.' },
  { path: '/StockAnalysis', name: 'Análise de estoque', needs: ['AnalysisView', 'CriticalityView'], aliases: ['/StockAnalysis/CurvaABC'],
    eyebrow: stock, description: 'O que está acabando, parado ou fora do lugar.' },
  { path: '/DataUpdates', name: 'Atualização de dados', needs: ['ImportsView'], aliases: ['/DateUpdates'],
    eyebrow: stock, description: 'Os relatórios do Soul MV que alimentam o Fiora.' },
  { path: purchasingPath, name: 'Pedidos de compras', needs: ['PurchasingView', 'SolicitationsView'], aliases: [],
    eyebrow: purchasing, description: 'Acompanhe suas necessidades, cotações e pedidos de compra.' },
  { path: deliveriesPath, name: deliveriesTitle, needs: ['SolicitationsView'], aliases: [],
    eyebrow: purchasing, description: 'O que cada fornecedor ainda precisa entregar, item por item.' },
  { path: trackingPath, name: trackingTitle, needs: ['InvoicesView'], aliases: [],
    eyebrow: invoices, description: 'Do recebimento à assinatura. Cada documento em seu lugar.' },
  { path: capturePath, name: captureTitle, needs: ['InvoicesEdit'], aliases: [],
    eyebrow: invoices, description: 'Da nota lida ao cartão no Trello, com os documentos juntos.' },
  { path: opmePath, name: opmeTitle, needs: ['InvoicesEdit'], aliases: [],
    eyebrow: invoices, description: 'Cada procedimento com nota, entrada, saída, checklist e boleto.' },
  { path: '/Reposicao', name: 'Reposição', needs: ['ReplenishmentView', 'CountsView'], aliases: [],
    eyebrow: 'ABASTECIMENTO INTERNO', description: 'Consumo, estoque atual e níveis de abastecimento para decidir o que repor.' },
  { path: '/Configuracoes', name: 'Configurações', needs: [], aliases: ['/User/Settings'],
    eyebrow: 'SEU AMBIENTE', description: 'Produtos, estoques, alertas e conexões do Fiora.' },
] as const satisfies readonly { path: string; name: string; needs: readonly Feature[]; aliases: readonly string[]; eyebrow: string; description: string }[]

/** Endereços antigos de Configurações: cada conexão tinha a própria aba. */
export const connections = ['documents', 'trello', 'drive']

/** Nome do Início no menu, no título da tela e no caminho de navegação. */
export const homeTitle = 'Visão geral'
export const homePage = { path: '/Home', name: 'Início', eyebrow: 'SEU CENTRO DE CONTROLE', description: 'Cada suprimento no lugar certo. Cada decisão com clareza.' } as const

type Access = Pick<Session, 'features'>
export const can = (user: Access | null | undefined, ...features: readonly Feature[]) => !!user && features.some(f => user.features.includes(f))

/** Aba (ou parâmetro) que pede outra funcionalidade dentro da mesma tela. */
function needsOf(href: string): readonly Feature[] {
  const [path, search = ''] = href.split('#')[0].split('?')
  const page = pageForPath(path), query = new URLSearchParams(search), tab = query.get('aba')
  if (page.path === productPath) return ['StockView']
  if (page.path === purchasingPath && query.has('novo')) return ['PurchasingEdit']
  const { needs = [] } = modules.find(m => m.path === page.path) ?? {}
  if (page.path === '/StockAnalysis' && tab) return [tab === 'xyz' ? 'CriticalityView' : 'AnalysisView']
  if (page.path === '/Reposicao' && tab) return [tab === 'contagens' ? 'CountsView' : 'ReplenishmentView']
  if (page.path === purchasingPath && (tab || query.has('pedido'))) return [tab === 'sc' || tab === 'ocs' ? 'SolicitationsView' : 'PurchasingView']
  if (page.path === '/Configuracoes' && search && !['account', 'integrations', 'users', ...connections].includes(tab ?? '')) return ['CatalogView']
  return needs
}

/** O usuário abre este endereço interno? Âncora na própria tela e endereço externo sempre abrem. */
export function opens(user: Access | null | undefined, href: string) {
  if (!href.startsWith('/')) return true
  const needs = needsOf(href)
  return needs.length === 0 || can(user, ...needs)
}

/** Telas do menu para este usuário. Quem só tem as SCs entra em compras direto nelas. */
export const modulesFor = (user: Access | null | undefined) => modules.filter(m => opens(user, m.path)).map(m => {
  const only = m.path === purchasingPath && !can(user, 'PurchasingView')
  return { path: m.path, href: only ? m.path + '?aba=sc' : m.path, name: only ? solicitationsTitle : m.name }
})

type Page = { path: string; name: string; eyebrow?: string; description?: string }
export function pageForPath(pathname: string): Page {
  const path = pathname.toLowerCase().replace(/\/+$/, '')
  if (!path || path === '/home') return homePage
  const module = modules.find(m => [m.path, ...m.aliases].some(route => route.toLowerCase() === path))
  if (module) return module
  if (path === productPath.toLowerCase() || path.startsWith(productPath.toLowerCase() + '/')) return { path: productPath, name: productTitle }
  if (path === '/acesso-negado') return { path, name: 'Acesso não autorizado', description: 'Seu usuário não abre esta tela.' }
  if (path === '/login') return { path, name: 'Entrar' }
  if (path === '/sobre') return { path, name: 'Sobre' }
  if (path === '/privacidade') return { path, name: 'Privacidade' }
  return { path, name: 'Página não encontrada', description: 'O endereço pode ter mudado.' }
}
/** Início, telas do menu e Ficha: o que dá para abrir de novo. Página não encontrada e aviso de acesso ficam de fora. */
export const isKnownPage = ({ path }: Page) => path === homePage.path || path === productPath || modules.some(m => m.path === path)

/** Criação de um pedido de compras, dentro da tela de compras. */
export const newOrder = { novo: '1' }
/** Endereço do pedido de compras aberto, com a aba escolhida. Serve de volta para Configurações. */
export const orderHref = (id: string, tab?: string) => '/PedidoCompras?pedido=' + encodeURIComponent(id) + (tab ? '&aba=' + encodeURIComponent(tab) : '')
/** Acompanhamento de Entregas já filtrado. */
export const deliveriesHref = (filters: { sc?: string; prazo?: string; de?: string; ate?: string } = {}) => {
  const query = new URLSearchParams(filters).toString()
  return deliveriesPath + (query && '?' + query)
}

/** Acompanhamento de NFs já filtrado por uma situação dos cartões. */
export const trackingHref = (status: CardStatus) => trackingPath + '?situacao=' + status

/** Catálogo de Configurações nos produtos da Reposição com tipo a confirmar ou sem tipo. */
export const toClassifyHref = '/Configuracoes?situacao=confirmar&estoque=reposicao'
export const untypedHref = '/Configuracoes?situacao=sem-tipo&estoque=reposicao'

/** Configurações já no produto, com a volta para a tela de origem. */
export const productSettingsHref = (code: string, from: string) => withReturn('/Configuracoes?produto=' + encodeURIComponent(code), from)

/**
 * Lê o `?voltar=` de uma tela aberta a partir de outra (a Ficha aberta de Itens em estoque, o atalho para Configurações).
 * Só aceita caminhos internos conhecidos, para o link não levar para fora do Fiora.
 */
export function returnTarget(search: string) {
  const to = new URLSearchParams(search).get('voltar')
  if (!to || !to.startsWith('/') || to.startsWith('//') || to.includes('\\')) return null
  const page = pageForPath(to.split(/[?#]/)[0])
  if (!isKnownPage(page)) return null
  const order = page.path === '/PedidoCompras' && new URLSearchParams(to.split('?')[1] ?? '').has('pedido')
  return { to, label: order ? 'Voltar ao pedido' : 'Voltar para ' + page.name }
}

/** Acrescenta a volta a um link interno: o destino mostra o botão de voltar, e o link aberto em outra aba sabe de onde saiu. */
export const withReturn = (href: string, from: string) => href + (href.includes('?') ? '&' : '?') + 'voltar=' + encodeURIComponent(from)
