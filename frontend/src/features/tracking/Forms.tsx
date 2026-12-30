import { useEffect, useState, type FormEvent } from 'react'
import { configure, lists, type List, type Options } from '@/api/tracking'
import { Button } from '@/components/ui/button'
import { Modal, problem } from './shared'

/** Lista do Trello acompanhada. Os prazos de vencimento gravados no servidor seguem como estão. */
export function Settings({options,close,refresh}:{options:Options; close:()=>void; refresh:()=>void}) {
  const [board,setBoard]=useState<List[]>([])
  const [origin,setOrigin]=useState(Object.entries(options.lists ?? {}).find(([,stage])=>stage==='Origem')?.[0] ?? '')
  const [error,setError]=useState('')
  const [notice,setNotice]=useState('Lendo as listas do quadro…')
  const [busy,setBusy]=useState(false)
  useEffect(()=>{
    const controller=new AbortController()
    lists(controller.signal).then(data=>{setBoard(data);setNotice('')}).catch(e=>{if (!controller.signal.aborted) setNotice(problem(e))})
    return ()=>controller.abort()
  },[])
  async function save(e:FormEvent<HTMLFormElement>){
    e.preventDefault()
    setBusy(true)
    try {
      await configure({...options,lists:{[origin]:'Origem'}})
      refresh()
      close()
    } catch(e){setError(problem(e))}finally{setBusy(false)}
  }
  return <Modal title="Configurar acompanhamento" description="A lista do Trello que o Fiora acompanha." close={close} busy={busy}>
    <form className="grid gap-4" onSubmit={save}>
      <label>Lista de origem no Trello
        <select required value={origin} onChange={e=>setOrigin(e.target.value)}>
          <option value="">Selecione a lista acompanhada</option>
          {board.filter(l=>!l.closed).map(l=><option key={l.id} value={l.id}>{l.name}</option>)}
        </select>
      </label>
      {notice && <span role="status">{notice}</span>}
      <p className="text-muted-foreground">A tela mostra só os cartões de nota fiscal dessa lista. O cartão que sai dela, movido, arquivado ou excluído, sai também da tela.</p>
      {error && <span role="alert">{error}</span>}
      <Button className="justify-self-end" disabled={busy || !origin || !board.some(l=>l.id===origin && !l.closed)}>Salvar lista</Button>
    </form>
  </Modal>
}
