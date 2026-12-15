import { useEffect, useState, type FormEvent } from 'react'
import { configure, lists, register, type List, type Panel } from '@/api/tracking'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { Modal, problem } from './shared'

type Props = {close:()=>void; refresh:()=>void}

export function Settings({options,close,refresh}:Props & {options:Panel['options']}) {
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
    const f=new FormData(e.currentTarget)
    setBusy(true)
    try {
      await configure({...options,critical:Number(f.get('critical')),high:Number(f.get('high')),moderate:Number(f.get('moderate')),
        lists:{[origin]:'Origem'}})
      refresh()
      close()
    } catch(e){setError(problem(e))}finally{setBusy(false)}
  }
  return <Modal title="Configurar acompanhamento" description="Quando o vencimento começa a apertar e qual lista do Trello o Fiora vigia." close={close} busy={busy}>
    <form className="grid gap-4" onSubmit={save}>
      <h3>Limites em dias corridos</h3>
      <div className="grid gap-3 sm:grid-cols-3">
        {(['critical','high','moderate'] as const).map((k,i)=><label key={k}>{['Crítica','Alta','Moderada'][i]} até
          <Input type="number" min={0} max={365} name={k} required defaultValue={options[k]}/></label>)}
      </div>
      <label>Lista de origem no Trello
        <select required value={origin} onChange={e=>setOrigin(e.target.value)}>
          <option value="">Selecione a lista acompanhada</option>
          {board.filter(l=>!l.closed).map(l=><option key={l.id} value={l.id}>{l.name}</option>)}
        </select>
      </label>
      {notice && <span role="status">{notice}</span>}
      <p className="text-muted-foreground">Somente cartões dessa lista entram na fila. Ao sair, passam para análise.
        Se o cartão em análise ficar inacessível, o Fiora presume o pagamento. O retorno à lista reabre a nota.</p>
      {error && <span role="alert">{error}</span>}
      <Button className="justify-self-end" disabled={busy || !origin || !board.some(l=>l.id===origin && !l.closed)}>Salvar configurações</Button>
    </form>
  </Modal>
}

export function ImportForm({close,refresh,open}:Props & {open:(id:number)=>void}) {
  const [manual,setManual]=useState(false)
  const [error,setError]=useState('')
  const [busy,setBusy]=useState(false)
  async function save(e:FormEvent<HTMLFormElement>){
    e.preventDefault()
    const f=new FormData(e.currentTarget)
    setBusy(true)
    try {
      const result=await register(manual ? {number:String(f.get('number')),series:String(f.get('series')),
        issued:String(f.get('issued')),total:Number(f.get('total')),supplier:String(f.get('supplier')),cnpj:String(f.get('cnpj'))} : f)
      refresh()
      open(result.id)
    } catch(e){setError(problem(e))}finally{setBusy(false)}
  }
  return <Modal title="Registrar nota" description="Se a nota já existe, o Fiora abre a ficha dela. Ela só entra na fila quando o cartão aparecer na lista do Trello." close={close} busy={busy}>
    <form className="grid gap-4" onSubmit={save}>
      {manual ? <div className="grid gap-3 sm:grid-cols-2">
        <label>Número<Input required name="number" pattern="[0-9]{1,9}"/></label>
        <label>Série<Input required name="series" pattern="[0-9]{1,3}"/></label>
        <label>Fornecedor<Input required name="supplier" maxLength={255}/></label>
        <label>CNPJ sem pontuação<Input required name="cnpj" pattern="[0-9]{14}"/></label>
        <label>Emissão<Input type="date" required name="issued"/></label>
        <label>Valor total (R$)<Input type="number" step=".01" min={0} required name="total"/></label>
      </div> : <>
        <label>XML da NF-e<Input type="file" name="xml" accept=".xml" required/></label>
        <p className="text-muted-foreground">O Fiora lê o XML e o arquivo fica no seu computador. A assinatura fiscal não é validada aqui.</p>
      </>}
      {error && <span role="alert">{error}</span>}
      <div className="flex flex-wrap justify-end gap-2">
        <Button disabled={busy} type="button" variant="outline" onClick={()=>{setManual(!manual);setError('')}}>{manual?'Usar XML':'Cadastrar sem chave'}</Button>
        <Button disabled={busy}>{manual?'Registrar nota':'Importar XML'}</Button>
      </div>
    </form>
  </Modal>
}
