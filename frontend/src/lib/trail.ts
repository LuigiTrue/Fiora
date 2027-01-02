import { homePage, homeTitle, isKnownPage, opmePath, pageForPath, productPath, productTitle, purchasingPath, returnTarget, stockItemsPath, trackingPath } from '@/modules'
import { monthKey, monthLabel, monthParam } from '@/features/opme/names'

/**
 * Caminho de navegação: as telas por onde a pessoa passou até a atual, cada uma com o endereço completo (aba e filtros). Fica só
 * no navegador, em sessionStorage: cada aba do navegador tem o próprio caminho, que sobrevive ao recarregar e some ao fechar.
 */
export type Stop = {
  href: string
  /** Nome que a própria tela deu: produto, pedido ou número da NF. Nunca o nome de um paciente. */
  name?: string
}

/** Início mais cinco telas: cabe na memória de quem usa e no menu “…”. As mais antigas saem. */
export const maxStops = 6

type Screen = {
  /** Identifica a tela. Aba e filtro mudam o endereço, não a tela; outro produto ou outro pedido é outra tela. */
  key: string
  /** Telas do mesmo tipo (dois produtos, dois pedidos) têm o mesmo `kind`. */
  kind: string
  name: string
  /** Tela de cima, para quem chega direto por um link. */
  parent?: string
}

const parse = (href: string) => new URL(href, 'http://fiora')
const decoded = (text: string) => { try { return decodeURIComponent(text) } catch { return text } }

/** A tela de um endereço. Toda tela aberta dentro de outra (um pedido, um cartão, um mês) precisa de uma linha aqui. */
export function screenFor(href: string): Screen {
  const { pathname, searchParams: query, search } = parse(href)
  const page = pageForPath(pathname)
  const inner = (kind: string, id: string, name: string, parent: string = page.path): Screen => ({ key: page.path + '#' + kind + id, kind: page.path + '#' + kind, name, parent })
  if (page.path === homePage.path) return { key: page.path, kind: page.path, name: homeTitle }
  if (page.path === productPath) {
    const code = decoded(pathname.slice(productPath.length + 1).replace(/\/+$/, ''))
    const parent = returnTarget(search)?.to ?? stockItemsPath
    return code ? inner('produto:', code, 'Produto ' + code, parent) : { key: page.path, kind: page.path, name: productTitle, parent }
  }
  if (page.path === purchasingPath) {
    const order = query.get('pedido')
    if (order) return inner('pedido:', order, 'Pedido de compras')
    if (query.has('novo')) return inner('novo', '', 'Novo pedido')
  }
  const card = page.path === trackingPath && query.get('cartao')
  if (card) return inner('cartao:', card, 'Nota fiscal')
  if (page.path === opmePath) {
    const month = monthParam(query.get('mes')), folder = query.get('pasta')
    const key = month && monthKey(month.year, month.month)
    const list = key ? opmePath + '?mes=' + key : opmePath
    if (query.has('novo')) return inner('novo', '', 'Novo processo', list)
    if (key && folder) return inner('processo:', key + '/' + folder, 'Processo do paciente', list)
    if (key) return inner('mes:', key, monthLabel(month.year, month.month), opmePath + '?ano=' + month.year)
  }
  return { key: page.path, kind: page.path, name: page.name, parent: returnTarget(search)?.to }
}

const keyOf = (stop: Stop) => screenFor(stop.href).key
/** Tela que existe no Fiora. Endereço errado e aviso de acesso aparecem no caminho, mas não ficam nele. */
const lasts = (href: string) => isKnownPage(pageForPath(parse(href).pathname))

/** Sem caminho guardado (link colado, aba nova): as telas de cima, para a pessoa ter por onde subir. */
function ancestors(href: string): Stop[] {
  const stops: Stop[] = []
  for (let parent = screenFor(href).parent; parent && stops.length < maxStops; parent = screenFor(parent).parent)
    if (!stops.some(s => keyOf(s) === screenFor(parent!).key)) stops.unshift({ href: parent })
  return [{ href: homePage.path }, ...stops.filter(s => keyOf(s) !== homePage.path)]
}

function limit(trail: Stop[]): Stop[] {
  if (trail.length <= maxStops) return trail
  // De produto em produto, sai o mais antigo deles: a lista de onde a pessoa partiu continua no caminho.
  const repeated = trail.findIndex((stop, i) => i > 0 && i < trail.length - 2 && screenFor(stop.href).kind === screenFor(trail[i + 1].href).kind)
  const out = repeated > 0 ? repeated : 1
  return limit(trail.filter((_, i) => i !== out))
}

/**
 * Caminho depois de abrir `href`. Tela nova entra no fim; tela que já está no caminho volta a ser a última, sem dar voltas, com a
 * aba e os filtros de agora. `replaced` é o redirecionamento: a tela nova ocupa o lugar da anterior.
 */
export function visit(trail: Stop[], href: string, replaced = false): Stop[] {
  const path = trail.length ? trail : ancestors(href)
  const { key } = screenFor(href)
  const at = path.findIndex(stop => keyOf(stop) === key)
  if (at >= 0) return at === path.length - 1 && path === trail && path[at].href === href ? trail : [...path.slice(0, at), { ...path[at], href }]
  const last = path.length - 1
  const kept = last > 0 && ((replaced && path === trail) || !lasts(path[last].href)) ? path.slice(0, last) : path
  return limit([...kept, { href }])
}

/** Nome dado pela tela aberta em `href`, se ela estiver no caminho. */
export function rename(trail: Stop[], href: string, name: string): Stop[] {
  const { key } = screenFor(href)
  const at = trail.findIndex(stop => keyOf(stop) === key)
  return at < 0 || trail[at].name === name ? trail : trail.map((stop, i) => i === at ? { ...stop, name } : stop)
}

const storage = 'fiora:caminho'
const valid = (stop: unknown): stop is Stop => {
  const { href, name } = (stop ?? {}) as Partial<Stop>
  return typeof href === 'string' && /^\/(?![/\\])/.test(href) && lasts(href) && (name === undefined || typeof name === 'string')
}

/** Caminho guardado nesta aba. O de outra pessoa que usou o mesmo computador não aparece. */
export function readTrail(username: string): Stop[] {
  try {
    const { user, stops } = JSON.parse(sessionStorage.getItem(storage) ?? 'null') ?? {}
    if (user !== username || !Array.isArray(stops)) return []
    const trail = stops.filter(valid).slice(0, maxStops)
    return trail.length && keyOf(trail[0]) === homePage.path ? trail : []
  } catch { return [] }
}

export function writeTrail(username: string, stops: Stop[]) {
  try { sessionStorage.setItem(storage, JSON.stringify({ user: username, stops })) }
  catch { /* Sem espaço ou armazenamento bloqueado: o caminho segue em memória até recarregar. */ }
}

export function clearTrail() {
  try { sessionStorage.removeItem(storage) } catch { /* Nada guardado. */ }
}
