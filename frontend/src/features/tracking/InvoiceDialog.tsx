import { syncWithFolder } from '../capture/syncDocuments'
import { useEffect, useState, type FormEvent } from 'react'
import { Tabs } from 'radix-ui'
import { ExternalLink, RefreshCw } from 'lucide-react'
import { detail, review, type Detail } from '@/api/tracking'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { PageTabList } from '@/components/ui/PageTabList'
import { date, Loading, Modal, money, problem, stamp } from './shared'

const tabs=['Pendências','Dados da nota'].map(id=>({id,label:id}))
function Facts({n}:{n:Detail}) {
  const facts=n.facts
  const fields=[
    ['Número e série',n.number+' / '+(n.series ?? '—')],['CNPJ',n.cnpj],['Emissão',date(n.issued)],['Entrada',date(n.entry)],
    ['Valor',money(n.total)],['Baixa inferida pelo Trello',date(n.paid)],['Contrato identificado',n.contract],['Cotação',n.quote],
    ['Documento da cotação',n.quoteState ?? 'Não verificada'],['Situação fiscal',n.situation],['Origem',n.origin],['PDF local',n.pdf],
    ['Modalidade',n.mode],['Cobrança',facts?.billing],['Meios no XML',facts?.paymentCodes.join(', ')],['Banco',facts?.bank],
    ['Agência',facts?.branch],['Conta',facts?.account],['Pix',facts?.pix],['Lista do Trello',n.list],['Etapa mapeada',n.stage],
    ['Última sincronização',stamp(n.synced)],['ID do cartão',n.cardId],['ID do Autentique',n.signingId && n.signingId+(n.sandbox?' (Sandbox)':'')],
  ]
  return <div className="grid gap-4">
    <span className="wrap-anywhere">Chave da NF-e · {n.key ?? 'A conferir'}</span>
    <dl className="grid gap-3 sm:grid-cols-3">{fields.map(([title,value])=><div key={title}>
      <dt className="text-muted-foreground">{title}</dt><dd className="font-medium wrap-anywhere">{value || '—'}</dd></div>)}</dl>
    <h3>Parcelas</h3>
    {n.parts.length ? n.parts.map(p=><div className="flex flex-wrap justify-between gap-2" key={p.id}>
      <span>{date(p.due)} · {p.amount==null?'Valor não informado':money(p.amount)}</span><span>{p.source} · {n.paid?'Baixa presumida':p.paid?'Paga em '+date(p.paid):'Em aberto'}</span>
    </div>):'Sem parcelas cadastradas.'}
    <h3>Informações complementares originais</h3>
    <span className="whitespace-pre-wrap wrap-anywhere">{facts?.text || 'Não informadas'}</span>
    <p className="text-muted-foreground">Confira os dados bancários com uma fonte autorizada. A identificação de dados não autoriza pagamento.</p>
    <h3>Anexos do cartão</h3>
    <span className="wrap-anywhere">{n.attachments.join(' · ') || (n.cardId && n.synced?'Nenhum anexo registrado':'Não verificados')}</span>
    {n.error && <span role="alert">{n.error}</span>}
    {n.documentUrl && <Button variant="outline" asChild><a href={n.documentUrl} target="_blank" rel="noopener noreferrer"><ExternalLink/>Ver documento enviado ao Autentique</a></Button>}
    {n.cardUrl && <Button variant="outline" asChild><a href={n.cardUrl} target="_blank" rel="noopener noreferrer"><ExternalLink/>Abrir no Trello</a></Button>}
  </div>
}

export function InvoiceDialog({id,refresh,close,username}:{id:number;username:string;refresh:()=>void;close:()=>void}) {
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
        setMessage('Registro salvo.')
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
  return <Modal title={n?'NF '+n.number+' · '+n.supplier:'Ficha da nota'} description={n?money(n.total)+' · '+(n.operation ?? 'Conferir'):'Consultando a central'} close={close} busy={busy}>
    {error && <span role="alert">{error}</span>}
    {message && <span role="status">{message}</span>}
    {!n && !error && <Loading/>}
    {n && <Tabs.Root value={tab} onValueChange={t=>{if(!busy){setTab(t);setMessage('');setAction('')}}} className="grid min-w-0 gap-4">
      <PageTabList tabs={tabs} label="Ficha da nota fiscal"/>
      <Tabs.Content value="Pendências" className="grid gap-3">
        <div className="flex flex-wrap items-center justify-between gap-2"><strong>{outside?n.operation:n.issues.filter(i=>i.state!=='Resolvida').length+' em aberto'}</strong>
          <Button variant="outline" disabled={busy} onClick={()=>void apply()}><RefreshCw className={busy?'motion-safe:animate-spin':''}/>Sincronizar nota</Button></div>
        {outside && <p>{n.paid?'O cartão ficou inacessível após a análise. A data indica quando o Fiora detectou a ausência. Não há confirmação bancária.':'O cartão saiu da lista de origem. A conferência das pendências será retomada se ele voltar.'}</p>}
        {!outside && issues.map(i=><section key={i.kind} className="grid gap-2 border-t border-border pt-3">
          <div className="flex flex-wrap items-center justify-between gap-2"><h3>{i.description}</h3><strong>{i.state}</strong></div>
          <span className="wrap-anywhere">{i.evidence}</span>
          <span className="text-xs text-muted-foreground">{i.source} · {stamp(i.identified)}</span>
          {i.notes && <span className="wrap-anywhere">{i.notes}</span>}
          <div className="flex flex-wrap gap-2">
            <Button variant="outline" size="sm" disabled={busy} onClick={()=>choose('Resolver',i.kind)}>Resolver</Button>
              {['Contrato','Número da cotação'].includes(i.kind) && <Button size="sm" variant="outline" disabled={busy} onClick={()=>choose('Carta de correção',i.kind)}>Registrar carta de correção</Button>}
          </div>
          {action && value===i.kind && <form className="grid gap-3" key={action} onSubmit={e=>void apply(e)}>
            <strong>{action} · {i.kind}</strong>
            {action==='Carta de correção' && <label>Data do registro<Input name="date" type="date" required/></label>}
            <label>Justificativa ou referência do comprovante
              <textarea autoFocus name="note" rows={3} required maxLength={600}/>
            </label>
            <div className="flex flex-wrap justify-end gap-2">
              <Button type="button" variant="outline" disabled={busy} onClick={()=>choose('')}>Cancelar</Button>
              <Button disabled={busy}>Confirmar registro</Button>
            </div>
          </form>}
        </section>)}
      </Tabs.Content>
      <Tabs.Content value="Dados da nota"><Facts n={n}/></Tabs.Content>
    </Tabs.Root>}
  </Modal>
}
