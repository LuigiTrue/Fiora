import { useCallback, useEffect, useState } from 'react'
import { canChoose, chooseDirectory, destination, permitted, type Destination, type FolderKind } from '@/features/capture/destination'

export type Access = 'verificando' | 'indisponivel' | 'sem-pasta' | 'bloqueada' | 'pronta'

/** Pasta guardada neste navegador para a conta. O navegador pede autorização de novo a cada sessão. */
export function useFolder(username: string, kind: FolderKind) {
  const [folder, setFolder] = useState<Destination>()
  const [access, setAccess] = useState<Access>(canChoose ? 'verificando' : 'indisponivel')
  const [problem, setProblem] = useState('')
  useEffect(() => {
    if (!canChoose) return
    let active = true
    destination(username, undefined, kind).then(async found => {
      const state = found && await found.queryPermission({ mode: 'readwrite' })
      if (!active) return
      setFolder(found)
      setAccess(!found ? 'sem-pasta' : state === 'granted' ? 'pronta' : 'bloqueada')
    }).catch(() => { if (active) setAccess('sem-pasta') })
    return () => { active = false }
  }, [username, kind])

  const authorize = useCallback(async () => {
    if (!folder) return
    setProblem('')
    try {
      if (await permitted(folder)) return setAccess('pronta')
    } catch { /* o aviso abaixo vale para os dois casos */ }
    setProblem('O navegador não liberou a pasta. Autorize a leitura e a gravação para continuar.')
  }, [folder])

  const choose = useCallback(async () => {
    setProblem('')
    try {
      const chosen = await chooseDirectory()
      if (!await permitted(chosen)) return setProblem('Autorize leitura e gravação para usar a pasta.')
      await destination(username, chosen, kind).catch(() => setProblem('Pasta disponível só nesta sessão: o navegador não memorizou a escolha.'))
      setFolder(chosen)
      setAccess('pronta')
    } catch (e) {
      if (!(e instanceof DOMException && e.name === 'AbortError')) setProblem('Não foi possível usar essa pasta. Verifique as permissões.')
    }
  }, [username, kind])

  return { folder, access, problem, authorize, choose }
}
export type FolderState = ReturnType<typeof useFolder>
