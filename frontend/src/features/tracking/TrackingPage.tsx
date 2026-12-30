import { useCallback, useEffect, useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import { ApiError } from '@/api/client'
import { cards as readCards, type CardPanel } from '@/api/tracking'
import { CardList } from './CardList'
import { CardView } from './CardView'
import '@/features/home-dashboard/home.css'
import '@/features/stock/stock.css'
import '@/features/opme/opme.css'
import './tracking.css'

export type PanelState = { data?: CardPanel; loading: boolean; problem: string; reload: () => Promise<void> }

/**
 * Acompanhamento de Notas Fiscais: o grid mostra os cartões da lista do Trello, e `?cartao=` abre a página de um deles, com os
 * filtros guardados no endereço para a volta. Abrir a tela só lê a lista: a verificação de assinaturas depende do botão.
 */
export default function TrackingPage({ admin, edit, username }: { admin: boolean; edit: boolean; username: string }) {
  const [params] = useSearchParams()
  const chosen = params.get('cartao')
  const [data, setData] = useState<CardPanel>()
  const [loading, setLoading] = useState(true)
  const [problem, setProblem] = useState('')
  const load = useCallback(async (signal?: AbortSignal) => {
    setLoading(true)
    try { const next = await readCards(signal); setData(next); setProblem('') }
    // A última lista continua na tela quando a leitura falha.
    catch (error) { if (!signal?.aborted) setProblem(error instanceof ApiError ? error.message : 'Os cartões não carregaram. Confira a conexão e tente de novo.') }
    finally { if (!signal?.aborted) setLoading(false) }
  }, [])
  // Ao voltar da página de um cartão, a lista é lida de novo: o checklist ou as assinaturas podem ter mudado.
  useEffect(() => {
    if (chosen) return
    const controller = new AbortController()
    void load(controller.signal)
    return () => controller.abort()
  }, [load, chosen])
  if (chosen) return <CardView key={chosen} id={chosen} edit={edit} username={username} />
  return <CardList state={{ data, loading, problem, reload: () => load() }} edit={edit} admin={admin} />
}
