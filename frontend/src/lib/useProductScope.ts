import { createContext, useContext, useMemo } from 'react'

export type ProductScopeState = {
  /** O filtro está ligado e a lista já sai filtrada. */
  active: boolean
  /** Muda com o filtro; vazio sem filtro. */
  key: string
  /** "Tipo e espécie: Medicamento, Antibiótico", para exportação e impressão. Vazio sem filtro. */
  label: string
  has: (code: string) => boolean
}

export const ProductScopeContext = createContext<ProductScopeState>({ active: false, key: '', label: '', has: () => true })

/** Filtro geral por tipo e espécie da tela. Fora de um `ProductScope`, não filtra nada. */
export const useProductScope = () => useContext(ProductScopeContext)

const ownCode = (row: { code: string }) => row.code

/** As linhas que atendem ao filtro geral. Sem filtro, devolve a mesma lista. `code` precisa ser estável. */
export function useScoped<T extends { code: string }>(rows: T[]): T[]
export function useScoped<T>(rows: T[], code: (row: T) => string): T[]
export function useScoped<T>(rows: T[], code: (row: T) => string = ownCode as unknown as (row: T) => string) {
  const { active, has } = useProductScope()
  return useMemo(() => active ? rows.filter(row => has(code(row))) : rows, [rows, active, has, code])
}
