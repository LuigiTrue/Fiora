import { useLocation } from 'react-router-dom'
import { pageForPath, productHref, productPath, returnTarget, stockItemsPath, withReturn } from '@/modules'
import { readFilters } from './stockFilters'

/**
 * Lista de Itens em estoque de onde o usuário está ou veio, com os filtros. Nula fora dela.
 * A Ficha guarda essa volta no `?voltar=`, inclusive ao pular de um produto para outro.
 */
export function useStockItemsReturn() {
  const { pathname, search } = useLocation()
  const page = pageForPath(pathname)
  if (page.path === stockItemsPath) {
    const filters = readFilters(search).toString()
    return stockItemsPath + (filters && '?' + filters)
  }
  const back = page.path === productPath ? returnTarget(search)?.to : null
  return back && pageForPath(back.split(/[?#]/)[0]).path === stockItemsPath ? back : null
}

/** Endereço da Ficha. Aberta a partir de Itens em estoque, ela volta para a lista com os mesmos filtros. */
export function useProductHref() {
  const from = useStockItemsReturn()
  return (code: string) => from ? withReturn(productHref(code), from) : productHref(code)
}
