import { useCallback, useEffect, useRef, useState } from 'react'
import type { Receipt } from '@/api/autentique'
import { supportingRegistered, type SupportingKind } from '@/api/supporting'
import { rememberFolder } from './resume'
import { useDefaults } from './signing/People'
import { resolveFolder } from './supporting/files'
import type { SectionState } from './supporting/QuotationSection'
import { useCard } from './useCard'
import type { Result } from './workflow'

const idle: SectionState = { saved: false, sent: false, busy: false }

/** O que as quatro etapas compartilham da nota aberta. Fica acima das abas: trocar de etapa não perde nem interrompe nada. */
export function useNote(result: Result, patch: (change: Partial<Result>) => void, username: string) {
  const settings = useDefaults()
  const [registered, setRegistered] = useState<Partial<Record<SupportingKind, Receipt>>>()
  const [sections, setSections] = useState<Record<SupportingKind, SectionState>>({ cotacao: idle, entrada: idle })
  const report = useCallback((kind: SupportingKind, state: SectionState) => setSections(old => ({ ...old, [kind]: state })), [])
  const current = useRef(result)
  useEffect(() => { current.current = result })

  useEffect(() => {
    const controller = new AbortController()
    // Sem HTTPS ou sem registro, a consulta falha e a etapa segue sem recibos anteriores.
    Promise.all((['cotacao', 'entrada'] as const).map(kind => supportingRegistered(kind, result.key, controller.signal).catch(() => undefined)))
      .then(([cotacao, entrada]) => { if (!controller.signal.aborted) setRegistered({ cotacao, entrada }) })
    return () => controller.abort()
  }, [result.key])

  /** Pasta da nota, criada na primeira gravação. Sem pasta padrão, devolve vazio e os arquivos são baixados. */
  const folder = useCallback(async () => {
    const item = current.current
    const directory = await resolveFolder(item)
    if (directory && !item.destination) {
      patch({ destination: directory })
      if (item.root) await rememberFolder(username, item.key, directory.name).catch(() => undefined)
    }
    return directory
  }, [patch, username])

  // O envio já feito diz em que ambiente a nota está; antes dele, vale o do servidor.
  const sandbox = result.receipt?.sandbox ?? settings.data?.sandbox
  const card = useCard(result, patch, sandbox, folder)
  return { result, patch, username, settings, registered, sections, report, folder, card }
}
export type NoteState = ReturnType<typeof useNote>
export type StepProps = { note: NoteState; next?: () => void }
