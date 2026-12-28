import { useMemo } from 'react'
import type { HomePanel } from '@/api/dashboard'
import { useProductScope } from '@/lib/useProductScope'

/** O painel com as listas de produtos no filtro geral. Indicadores e regras continuam os do hospital inteiro. */
export function useScopedPanel(panel: HomePanel): HomePanel {
  const { active, has } = useProductScope()
  return useMemo(() => {
    if (!active) return panel
    const only = <T extends { code: string }>(rows: T[]) => rows.filter(row => has(row.code))
    const rupture = only(panel.rupture)
    return { ...panel, rupture, critical: only(panel.critical), onDemand: only(panel.onDemand), slow: only(panel.slow), transfers: only(panel.transfers),
      dismissed: panel.dismissed.filter(d => has(d.product.code)),
      ruptureWindows: panel.ruptureWindows.map(w => ({ ...w, products: rupture.filter(r => r.month === w.month).length })) }
  }, [panel, active, has])
}
