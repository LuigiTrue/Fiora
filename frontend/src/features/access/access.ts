import type { AccessFeature, UserDirectory, UserRow } from '@/api/users'

export type FeatureCode = AccessFeature['feature']
export type Grants = Pick<UserRow, 'features' | 'stocks' | 'types'>

/** Marcar uma funcionalidade traz as que ela exige; desmarcar leva junto as que dependem dela. */
export function toggleFeature(all: AccessFeature[], marked: FeatureCode[], code: FeatureCode, on: boolean): FeatureCode[] {
  const next = new Set(marked)
  if (on) for (let f = all.find(x => x.feature === code); f; f = all.find(x => x.feature === f!.requires)) next.add(f.feature)
  else {
    const drop = [code]
    for (let one = drop.pop(); one; one = drop.pop()) {
      next.delete(one)
      drop.push(...all.filter(x => x.requires === one && next.has(x.feature)).map(x => x.feature))
    }
  }
  return all.map(f => f.feature).filter(f => next.has(f))
}

/** O que falta para o acesso completo, que Pedidos de compras exige: todos os estoques e todos os tipos, inclusive os desativados. */
export const missing = (directory: Pick<UserDirectory, 'stocks' | 'types'>, grants: Pick<Grants, 'stocks' | 'types'>) =>
  ({ stocks: directory.stocks.filter(s => !grants.stocks.includes(s.id)).length, types: directory.types.filter(t => !grants.types.includes(t.id)).length })

/** Funcionalidades marcadas que ainda não valem por falta do acesso completo. */
export function waiting(directory: Pick<UserDirectory, 'features' | 'stocks' | 'types'>, grants: Grants) {
  const { stocks, types } = missing(directory, grants)
  return stocks + types === 0 ? [] : directory.features.filter(f => f.needsComplete && grants.features.includes(f.feature))
}

/** Diferença entre duas listas do histórico. */
export const changes = (before: string[] | null | undefined, after: string[] | null | undefined) =>
  ({ added: (after ?? []).filter(x => !before?.includes(x)), removed: (before ?? []).filter(x => !after?.includes(x)) })
