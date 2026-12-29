import { useCallback, useEffect, useState } from 'react'
import { processes } from '@/api/opme'
import type { Destination } from '@/features/capture/destination'
import { useLatest } from '@/lib/useLatest'
import { useServiceRead } from '@/lib/useServiceRead'
import { monthsOf, type MonthDir } from './folders'

/** Pastas do ano no computador e registros do Fiora. `view` muda a cada tela, para a lista voltar atualizada. */
export function useYear(root: Destination | undefined, year: number, view: string) {
  const [revision, setRevision] = useState(0)
  // A leitura se repete a cada troca de tela, mesmo com o ano igual.
  const read = useCallback((signal: AbortSignal) => processes(year, signal), [year, view, revision])
  const service = useServiceRead(read)
  const all = useLatest(service.data)
  const [disk, setDisk] = useState<{ root: Destination; year: number; months?: MonthDir[]; problem?: string }>()
  useEffect(() => {
    if (!root) return
    const controller = new AbortController()
    monthsOf(root, year, controller.signal).then(months => { if (!controller.signal.aborted) setDisk({ root, year, months }) })
      .catch(() => { if (!controller.signal.aborted) setDisk(old => ({ root, year, months: old?.root === root && old.year === year ? old.months : undefined,
        problem: 'A pasta do OPME não abriu. Confira se ela ainda existe e se o navegador tem permissão.' })) })
    return () => controller.abort()
  }, [root, year, view, revision])
  const current = disk && disk.root === root && disk.year === year ? disk : undefined
  return {
    months: current?.months,
    records: all?.filter(p => p.year === year) ?? [],
    /** Primeira leitura: nada a mostrar ainda. */
    loading: (!all && !service.error) || (!!root && !current),
    problem: service.error ? 'Os registros do OPME não carregaram. ' + service.error : current?.problem,
    reload: () => setRevision(n => n + 1),
  }
}
export type YearState = ReturnType<typeof useYear>
