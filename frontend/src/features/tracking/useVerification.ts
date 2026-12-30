import { useState } from 'react'
import { ApiError } from '@/api/client'
import { sync, verifyCards } from '@/api/tracking'
import { useRun } from '@/features/capture/supporting/shared'
import { verifyAll, type CheckReport } from '@/lib/invoiceCards'

const pause = (seconds: number, signal: AbortSignal) => new Promise<void>((resolve, reject) => {
  const timer = setTimeout(resolve, seconds * 1000)
  signal.addEventListener('abort', () => { clearTimeout(timer); reject(signal.reason) }, { once: true })
})

/** Verifica um cartão, ou a lista inteira, e conta o andamento por `tell`. O limite de consultas do Trello só pausa a verificação. */
export const verifyWith = (cardId: string | undefined, tell: (text: string) => void, signal: AbortSignal) => verifyAll(run => verifyCards({ cardId, run }, signal),
  (checked, total) => { if (total > 1) tell(`Verificando ${checked} de ${total}…`) },
  seconds => { tell('Limite de consultas atingido. A verificação continua em alguns segundos…'); return pause(seconds, signal) })

/**
 * Verificação de assinaturas, só quando alguém pede. Primeiro atualiza as fichas pela lista (cartão novo ganha a dele) e depois
 * confere a NF anexada em cada cartão. Uma falha na primeira parte vira aviso e não impede a segunda.
 */
export function useVerification() {
  const runner = useRun()
  const [report, setReport] = useState<CheckReport>()
  /** `extra` roda depois da verificação de um cartão, com o mesmo cancelamento, e devolve um aviso para o resumo. */
  async function verify(target?: { cardId: string; invoiceId?: number | null }, extra?: (signal: AbortSignal) => Promise<string | undefined>) {
    setReport(undefined)
    let note: string | undefined
    const done = await runner.run('Lendo os cartões do Trello…', async signal => {
      const notes: string[] = []
      try {
        const read = await sync(target?.invoiceId ?? undefined, signal)
        if (read.message) notes.push(read.message)
      } catch (error) {
        signal.throwIfAborted()
        notes.push(error instanceof ApiError ? error.message : 'As fichas das notas não foram atualizadas. Verifique de novo em alguns minutos.')
      }
      runner.setBusy('Verificando as assinaturas…')
      const result = await verifyWith(target?.cardId, runner.setBusy, signal)
      if (extra) note = await extra(signal)
      setReport({ ...result, problems: [...new Set([...notes, ...result.problems])] })
    }, 1800, 'A verificação parou. Confira a conexão e tente de novo.')
    return { done, note }
  }
  return { ...runner, report, verify }
}
