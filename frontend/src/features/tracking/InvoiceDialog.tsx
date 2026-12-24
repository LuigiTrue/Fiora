import { syncWithFolder } from '../capture/syncDocuments'
import { useEffect, useState, type FormEvent } from 'react'
import { Tabs } from 'radix-ui'
import { ExternalLink, RefreshCw } from 'lucide-react'
import { detail, review, type Detail } from '@/api/tracking'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { PageTabList } from '@/components/ui/PageTabList'
import { InvoiceProducts } from './InvoiceProducts'
import { PaymentEditor } from './PaymentEditor'
import { date, Loading, Modal, money, problem } from './shared'

const tabs=[{id:'Pendências',label:'O que falta'},{id:'Produtos',label:'Registro de Produtos'},{id:'Dados da nota',label:'Dados do XML'}]

// Só o que veio da nota. IDs internos, etapas e rastros de sincronização ficam fora: não ajudam a corrigir nada.
function Facts({n,payment}:{n:Detail;payment:boolean}) {
  const facts=n.facts
  const fields=[
    ['Número e série',n.number+(n.series?' / '+n.series:'')],['CNPJ',n.cnpj],['Emissão',n.issued && date(n.issued)],['Valor',money(n.total)],
    ['Contrato na nota',n.contract ?? (facts?'Não encontrado':null)],['Cotação',n.quote],['Situação da cotação',n.quoteState],['Pagamento',n.mode],
    ['Banco',facts?.bank],['Agência',facts?.branch],['Conta',facts?.account],['Pix',facts?.pix],
  ].filter(([,value])=>value)
  return <div className="grid gap-4">
    {!facts && <p className="text-muted-foreground">Sem XML por aqui ainda. Importa o arquivo pra conferir contrato e cotação.</p>}
    <dl className="grid gap-3 sm:grid-cols-3">{fields.map(([title,value])=><div key={title}>
      <dt className="text-muted-foreground">{title}</dt><dd className="font-medium wrap-anywhere">{value}</dd></div>)}</dl>
    {n.key && <div><span className="text-muted-foreground">Chave de acesso</span><span className="block font-medium wrap-anywhere">{n.key}</span></div>}
    {n.drive && <div className="grid gap-1">
      <span className="text-muted-foreground">Pasta da cotação {n.drive.quotation} no Google Drive</span>
      <span className="font-medium wrap-anywhere">{n.drive.folderName}</span>
      <span className="text-xs text-muted-foreground wrap-anywhere">{n.drive.folderPath} · vínculo {n.drive.source.toLowerCase()}</span>
      <Button variant="outline" size="sm" className="justify-self-start" asChild>
        <a href={n.drive.folderUrl} target="_blank" rel="noopener noreferrer"><ExternalLink/>Abrir pasta no Drive</a></Button>
    </div>}
    {n.parts.length>0 && <><h3>Parcelas</h3>
      {n.parts.map(p=><div className="flex flex-wrap justify-between gap-2" key={p.id}>
        <span>{date(p.due)} · {p.amount==null?'Valor não informado':money(p.amount)}</span><span>{n.paid?'Baixa presumida':p.paid?'Paga em '+date(p.paid):'Em aberto'}</span>
      </div>)}</>}
    {facts?.text && <><h3>Informações complementares</h3><span className="whitespace-pre-wrap wrap-anywhere">{facts.text}</span></>}
    {(facts?.bank || facts?.pix) && <p className="text-muted-foreground">Dado bancário lido do XML é pista, não ordem de pagamento. Confere com fonte autorizada.</p>}
    {payment && <PaymentEditor id={n.id}/>}
    {n.documentUrl && <Button variant="outline" asChild><a href={n.documentUrl} target="_blank" rel="noopener noreferrer"><ExternalLink/>Ver documento no Autentique</a></Button>}
  </div>
}

/** `edit`: pode alterar notas. Sem isso a ficha só consulta. */
export function InvoiceDialog({id,edit,refresh,close,username}:{id:number;edit:boolean;username:string;refresh:()=>void;close:()=>void}) {
  const [n,setNote]=useState<Detail>()
  const [error,setError]=useState('')
  const [message,setMessage]=useState('')
  const [tab,setTab]=useState('Pendências')
  const [action,setAction]=useState('')
  const [value,setValue]=useState('')
  const [busy,setBusy]=useState(false)
  useEffect(()=>{
    const controller=new AbortController()
    detail(id,controller.signal).then(setNote).catch(e=>{if(!controller.signal.aborted)setError(problem(e))})
    return ()=>controller.abort()
  },[id])
  const issues=n?.issues.filter(i=>i.state!=='Resolvida') ?? []
  const outside=n?.operation==='Movido para análise' || n?.operation==='Pago por inferência do Trello'
  function choose(name:string,kind='') {
    setAction(name)
    setValue(kind)
    setMessage('')
  }
  async function apply(e?:FormEvent<HTMLFormElement>) {
    e?.preventDefault()
    if (!n || busy) return
    setError('')
    setMessage('')
    setBusy(true)
    try {
      if (e) {
        const form=new FormData(e.currentTarget)
        await review(id,{revision:n.revision, action, value, note:String(form.get('note')),
          date:String(form.get('date') || '') || null, amount:form.get('amount')?Number(form.get('amount')):null,
          partId:form.get('part')?Number(form.get('part')):null})
        setMessage('Anotado. Uma a menos.')
        setTab('Pendências')
        setAction('')
        setValue('')
      } else {
        setMessage(await syncWithFolder(username,id))
      }
      setNote(await detail(id))
      refresh()
    } catch(e){setError(problem(e))} finally{setBusy(false)}
  }
  const due=n?.parts.find(p=>!p.paid)?.due
  return <Modal title={n?'NF '+n.number+' · '+n.supplier:'Ficha da nota'}
    description={n?money(n.total)+(due?' · vence '+date(due):''):'Buscando a nota…'} close={close} busy={busy}>
    {error && <span role="alert">{error}</span>}
    {message && <span role="status">{message}</span>}
    {!n && !error && <Loading/>}
    {n && <Tabs.Root value={tab} onValueChange={t=>{if(!busy){setTab(t);setMessage('');setAction('')}}} className="grid min-w-0 gap-4">
      <PageTabList tabs={tabs} label="Ficha da nota fiscal"/>
      <Tabs.Content value="Pendências" className="grid gap-3">
        <div className="flex flex-wrap items-center justify-between gap-2">
          <strong>{outside?(n.paid?'Baixa presumida pelo Trello':'Saiu da lista · no financeiro')
            :issues.length===0?'Nada faltando. Pode seguir.':issues.length===1?'1 coisa pra corrigir no Trello':issues.length+' coisas pra corrigir no Trello'}</strong>
          <div className="flex flex-wrap gap-2">
            {edit && <Button variant="outline" size="sm" disabled={busy} onClick={()=>void apply()}><RefreshCw className={busy?'motion-safe:animate-spin':''}/>Ler de novo</Button>}
            {n.cardUrl && <Button size="sm" asChild><a href={n.cardUrl} target="_blank" rel="noopener noreferrer"><ExternalLink/>Abrir no Trello</a></Button>}
          </div>
        </div>
        {outside && <p className="text-muted-foreground">{n.paid?'O cartão saiu da lista de origem, então a nota saiu do painel como paga. A data é de quando o Fiora notou, não do banco. Se o cartão voltar, a nota reabre.':'O cartão saiu da lista. Se voltar, o Fiora confere tudo de novo.'}</p>}
        {n.error && <span role="alert">O Trello não respondeu na última leitura: {n.error}</span>}
        {!outside && issues.length>0 && <ul className="track-issues">{issues.map(i=><li key={i.kind}>
          <div className="flex flex-wrap items-start justify-between gap-2">
            <div className="grid gap-0.5"><strong>{i.label}</strong>
              <span className="text-xs text-muted-foreground wrap-anywhere">{i.evidence} · desde {date(i.identified)}</span>
              {i.notes && <span className="wrap-anywhere">{i.notes}</span>}</div>
            {edit && !(action && value===i.kind) && <div className="flex flex-wrap gap-1">
              {['Contrato','Número da cotação','Carta de correção'].includes(i.kind) && <Button size="sm" variant="ghost" disabled={busy} onClick={()=>choose('Carta de correção',i.kind)}>Carta de correção</Button>}
              <Button variant="ghost" size="sm" disabled={busy} onClick={()=>choose('Resolver',i.kind)}>Já resolvido</Button>
            </div>}
          </div>
          {action && value===i.kind && <form className="grid gap-3" key={action} onSubmit={e=>void apply(e)}>
            {action==='Carta de correção' && <label>Data da carta<Input name="date" type="date" required/></label>}
            <label>{action==='Carta de correção'?'Número ou referência da carta':'Como foi resolvido'}
              <textarea autoFocus name="note" rows={2} required maxLength={600}/>
            </label>
            <div className="flex flex-wrap justify-end gap-2">
              <Button type="button" variant="outline" disabled={busy} onClick={()=>choose('')}>Cancelar</Button>
              <Button disabled={busy}>Registrar</Button>
            </div>
          </form>}
        </li>)}</ul>}
      </Tabs.Content>
      <Tabs.Content value="Produtos"><InvoiceProducts id={n.id} edit={edit}/></Tabs.Content>
      <Tabs.Content value="Dados da nota"><Facts n={n} payment={edit && !!n.cardId && !outside && !n.paid}/></Tabs.Content>
    </Tabs.Root>}
  </Modal>
}
