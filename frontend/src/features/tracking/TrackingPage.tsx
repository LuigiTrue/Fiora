import { afterBatch, syncWithFolder } from '../capture/syncDocuments'
import { useEffect, useMemo, useRef, useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import { Tabs } from 'radix-ui'
import { ArrowDown, ArrowUp, CalendarClock, ChevronLeft, ChevronRight, CircleAlert, Copy, ExternalLink, FileText, ListFilter, Plus, RefreshCw, Settings2, Timer } from 'lucide-react'
import { panel, type Filter, type Panel } from '@/api/tracking'
import { Button } from '@/components/ui/button'
import { Card } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import { PageTabList } from '@/components/ui/PageTabList'
import { Analysis } from './Analysis'
import { ImportForm, Settings } from './Forms'
import { InvoiceDialog } from './InvoiceDialog'
import { date, kinds, Loading, money, priorities, problem, Select, Share, stamp } from './shared'
import { count } from '@/lib/format'
import { readPendency, withPendency } from '@/lib/trackingFilters'
import './tracking.css'

const tabs=[{id:'queue',label:'Notas fiscais'},{id:'analysis',label:'Análises'}]
const icons:Record<string,typeof FileText>={all:FileText,open:CircleAlert,late:Timer,urgent:CalendarClock}
const main=['all','open','late','urgent']
const gaps=['correction','signed','slip','quote','number','contract','divergent','payment','checklist']
const columns=[['number','Nota'],['due','Vencimento'],['total','Valor'],['issues','O que falta'],['','Trello']]
const initial:Filter={page:1,dateField:'Emissão',sort:'due',period:'Dia'}
type Row=Panel['rows'][number]

const when=(days?:number|null)=>days==null?'':days===0?'hoje':days<0?'há '+(-days)+' d':'em '+days+' d'

// Um olhar basta: o que falta vira etiqueta; sem nada faltando, a linha diz isso e some do caminho.
function Missing({n}:{n:Row}) {
  if (n.operation==='Movido para análise') return <span className="text-muted-foreground">Saiu da lista · no financeiro</span>
  if (n.operation==='Pago por inferência do Trello') return <span className="text-muted-foreground">Saiu da lista · baixa presumida</span>
  return <div className="track-gaps">
    {n.operation==='Devolvida' && <span className="track-gap" data-tone="back">Devolvida</span>}
    {n.problems.map(p=><span key={p.label} className="track-gap" data-tone={p.unverified?'check':undefined}>{p.label}</span>)}
    {!n.problems.length && n.operation!=='Devolvida' && <span className="track-ok">Nada faltando</span>}
    {n.error && <small className="w-full">O Trello não respondeu na última leitura</small>}
  </div>
}

function Queue({data,filter,change,open,clear}:{data:Panel;filter:Filter;change:(f:Filter)=>void;open:(id:number)=>void;clear?:()=>void}) {
  return <Card className="gap-0 py-0">
    <div className="flex items-center gap-2 border-b border-border bg-muted px-4 py-2 md:hidden">
      <span className="text-xs">Ordenar</span>
      <select aria-label="Ordenar notas por" value={filter.sort ?? 'due'} onChange={e=>change({sort:e.target.value,descending:false})}>
        {columns.filter(([key])=>key).map(([key,label])=><option key={key} value={key}>{label}</option>)}
      </select>
      <Button size="icon" variant="outline" aria-label="Inverter ordem" onClick={()=>change({descending:!filter.descending})}>
        {filter.descending?<ArrowDown/>:<ArrowUp/>}
      </Button>
    </div>
    {data.count>0 && <div className="overflow-auto">
      <table className="track-table data-table">
        <thead><tr>{columns.map(([key,label])=><th key={label} aria-sort={key===filter.sort?(filter.descending?'descending':'ascending'):undefined}>
          {key?<button type="button" onClick={()=>change({sort:key,descending:filter.sort===key && !filter.descending})}>
            {label}{filter.sort===key && (filter.descending?<ArrowDown size={14}/>:<ArrowUp size={14}/>)}</button>:<span className="sr-only">{label}</span>}
        </th>)}</tr></thead>
        <tbody>{data.rows.map(n=><tr key={n.id} onClick={()=>open(n.id)}>
          <td><button className="font-semibold text-(--action-ink)" onClick={e=>{e.stopPropagation();open(n.id)}}>NF {n.number}</button>
            <span className="track-supplier">{n.supplier}</span></td>
          <td className="whitespace-nowrap">{date(n.due)}<small data-level={n.priority}>{when(n.days)}</small></td>
          <td className="whitespace-nowrap">{money(n.total)}</td>
          <td><Missing n={n}/></td>
          <td>{n.cardUrl && <Button variant="ghost" size="sm" asChild><a href={n.cardUrl} target="_blank" rel="noopener noreferrer"
            onClick={e=>e.stopPropagation()} aria-label={'Abrir cartão da NF '+n.number+' no Trello'}><ExternalLink/>Cartão</a></Button>}</td>
        </tr>)}</tbody>
      </table>
    </div>}
    {!data.count && <div className="grid justify-items-center gap-3 p-8 text-center text-muted-foreground">
      {clear ? <>Nada com esse filtro. Ou tá tudo em ordem, ou alguém contou errado de novo.
        <Button variant="outline" onClick={clear}>Limpar filtros</Button></>
        : 'Sem novidade: nenhum cartão na lista do Trello. Sincroniza pra ver se chegou nota nova.'}
    </div>}
    {data.pages>1 && <div className="flex flex-wrap items-center justify-between gap-2 border-t border-border px-4 py-2">
      <span>{data.count} notas</span>
      <div className="flex items-center gap-2">
        <Button variant="outline" size="icon" aria-label="Página anterior" disabled={data.page<=1} onClick={()=>change({page:data.page-1})}><ChevronLeft/></Button>
        {data.page} de {data.pages}
        <Button variant="outline" size="icon" aria-label="Próxima página" disabled={data.page>=data.pages} onClick={()=>change({page:data.page+1})}><ChevronRight/></Button>
      </div>
    </div>}
  </Card>
}

export default function TrackingPage({admin,edit,username}:{admin:boolean;edit:boolean;username:string}) {
  const [data,setData]=useState<Panel>()
  const [fields,setFields]=useState(initial)
  // A pendência escolhida fica no endereço: o cartão da Visão geral abre a lista já filtrada, e recarregar não perde o filtro.
  const [params,setParams]=useSearchParams()
  const metric=readPendency(params)
  const filter=useMemo<Filter>(()=>({...fields,metric}),[fields,metric])
  const [tab,setTab]=useState('queue')
  const [expanded,setExpanded]=useState(false)
  const [loading,setLoading]=useState(true)
  const [busy,setBusy]=useState('')
  const [error,setError]=useState('')
  const [message,setMessage]=useState('')
  const [version,setVersion]=useState(0)
  const [modal,setModal]=useState<number|'register'|'options'|'share'>()
  const [text,setText]=useState('')
  const opened=useRef(false)
  const batch=useRef<string|null|undefined>(undefined)
  const manual=useRef(false)
  const automatic=useRef<AbortController | null>(null)
  useEffect(()=>()=>automatic.current?.abort(),[])
  useEffect(()=>{
    if(!data || busy || modal || document.hidden || data.failure) return
    const previous=batch.current
    batch.current=data.success ?? null
    if(manual.current){ manual.current=false; return }
    // Só quem altera notas manda anexos da pasta para o cartão.
    if(!edit || previous===undefined || !data.success || previous===data.success || automatic.current) return
    const controller=new AbortController()
    automatic.current=controller
    afterBatch(username,controller.signal).then(message=>{
      if(!controller.signal.aborted && message) setMessage(message)
    }).catch(()=>{if(!controller.signal.aborted) setMessage('Confira a pasta e sincronize os anexos novamente.')})
      .finally(()=>{automatic.current=null})
  },[data,edit,username])
  const refresh=()=>setVersion(v=>v+1)
  const close=()=>setModal(undefined)
  const change=({metric:next,...patch}:Filter)=>{
    setFields(f=>({...f,page:1,...patch}))
    if(next!==undefined) setParams(withPendency(params,next),{replace:true})
  }
  const clear=()=>{setFields(initial);setParams(withPendency(params),{replace:true})}
  const drill=(patch:Filter)=>{change(patch);setTab('queue')}
  useEffect(()=>{
    const controller=new AbortController()
    setLoading(true)
    setError('')
    const timeout=setTimeout(()=>{
      opened.current=true
      panel(filter,controller.signal).then(result=>{if(!controller.signal.aborted)setData(result)})
        .catch(e=>{if(!controller.signal.aborted)setError(problem(e))})
        .finally(()=>{if(!controller.signal.aborted)setLoading(false)})
    },opened.current?220:0)
    return ()=>{controller.abort();clearTimeout(timeout)}
  },[filter,version])

  async function run(action:'sync'|'share'){
    if (busy) return
    setBusy(action)
    setMessage('')
    setError('')
    try {
      if(action==='share'){
        setText((await panel({...filter,text:true})).text ?? '')
        setModal('share')
      }else{
        automatic.current?.abort()
        setMessage(await syncWithFolder(username))
        manual.current=true
        refresh()
      }
    } catch(e){setError(problem(e))}finally{setBusy('')}
  }
  useEffect(()=>{
    const update=()=>{if(!document.hidden && !modal && !busy) setVersion(v=>v+1)}
    const timer=window.setInterval(update,60000)
    document.addEventListener('visibilitychange',update)
    return ()=>{window.clearInterval(timer);document.removeEventListener('visibilitychange',update)}
  },[modal,busy])
  const metrics=data?.metrics ?? []
  const pick=(ids:string[])=>ids.flatMap(id=>metrics.filter(m=>m.id===id))
  const chosen=[filter.kind,filter.supplier,filter.priority,filter.operation,filter.from,filter.until].filter(Boolean)
  const filtered=chosen.length>0 || !!filter.search || !!metric
  const pressed=(id:string)=>id===(metric??'all')
  const toggle=(id:string)=>drill({metric:id===metric?'all':id})
  const missing=pick(gaps).filter(m=>m.value>0 || pressed(m.id))
  return <Tabs.Root value={tab} onValueChange={setTab} className="track grid min-w-0 gap-4">
    <div className="flex flex-wrap items-center justify-between gap-3">
      <PageTabList label="Acompanhamento de notas" tabs={tabs}/>
      <div className="flex flex-wrap gap-2">
        {admin && <Button variant="outline" size="icon" aria-label="Configurar acompanhamento" disabled={!data} onClick={()=>setModal('options')}><Settings2/></Button>}
        {edit && <><Button variant="outline" disabled={!!busy} onClick={()=>void run('sync')}><RefreshCw className={busy==='sync'?'motion-safe:animate-spin':''}/>{busy==='sync'?'Lendo o Trello…':'Sincronizar'}</Button>
        <Button onClick={()=>setModal('register')}><Plus/>Registrar nota</Button></>}
      </div>
    </div>
    {error && <div role="alert">{error} <Button variant="outline" onClick={refresh}>Tentar de novo</Button></div>}
    {message && <span role="status">{message}</span>}
    {!data && loading && <Loading/>}
    {data && <>
      <div className="track-metrics">{pick(main).map(m=>{
        const Icon=icons[m.id]
        return <button key={m.id} type="button" aria-pressed={pressed(m.id)} className="track-metric" onClick={()=>toggle(m.id)}>
          <span>{m.label}</span><strong>{count(m.value)}</strong>
          {Icon && <span className="track-icon"><Icon size={19}/></span>}
        </button>})}</div>
      {missing.length>0 && <div className="track-missing" role="group" aria-label="Filtrar pelo que falta">
        <span>O que mais falta</span>
        {missing.map(m=><button key={m.id} type="button" aria-pressed={pressed(m.id)} onClick={()=>toggle(m.id)}>
          {m.label}<strong>{count(m.value)}</strong></button>)}
      </div>}
      <div className="flex flex-wrap items-center justify-between gap-2 text-xs text-muted-foreground">
        <span>Trello lido em {stamp(data.success)}{data.stale>0 && ' · '+data.stale+(data.stale===1?' cartão desatualizado':' cartões desatualizados')}</span>
        {loading && <span role="status">Atualizando…</span>}
        {data.failure && <span role="alert">{data.failure}</span>}
      </div>
    </>}
    <div className="grid gap-3">
      <div className="flex flex-wrap items-center gap-2">
        <Input className="track-search min-w-48 flex-1 bg-card" type="search" aria-label="Pesquisar nota" placeholder="Número, fornecedor ou cotação" value={filter.search ?? ''} onChange={e=>change({search:e.target.value})}/>
        <Button variant="outline" aria-expanded={expanded} onClick={()=>setExpanded(!expanded)}><ListFilter/>Filtros{chosen.length?' ('+chosen.length+')':''}</Button>
        {filtered && <Button variant="ghost" onClick={clear}>Limpar filtros</Button>}
        <Button variant="outline" disabled={!!busy || !data || loading} onClick={()=>void run('share')}><Copy/>Lista do que falta</Button>
      </div>
      {chosen.length>0 && !expanded && <span className="text-xs text-muted-foreground">
        {filter.from || filter.until ? filter.dateField+' · ' : ''}{chosen.join(' · ')}</span>}
      {expanded && <Card className="track-filters grid grid-cols-1 gap-3 p-6 sm:grid-cols-2 lg:grid-cols-4">
        <Select label="Período por" options={['Emissão','Entrada','Vencimento','Encaminhamento']} value={filter.dateField} onChange={dateField=>change({dateField})}/>
        <label>De<Input type="date" value={filter.from ?? ''} onChange={e=>change({from:e.target.value||null})}/></label>
        <label>Até<Input type="date" value={filter.until ?? ''} onChange={e=>change({until:e.target.value||null})}/></label>
        <label>Fornecedor<Input value={filter.supplier ?? ''} onChange={e=>change({supplier:e.target.value})}/></label>
        <Select label="O que falta" options={kinds} value={filter.kind} placeholder="Qualquer coisa" onChange={kind=>change({kind})}/>
        <Select label="Situação" options={['Na lista','Regularização','Apta','Devolvida','Pago por inferência do Trello']} value={filter.operation} placeholder="Em acompanhamento" onChange={operation=>change({operation})}/>
        <Select label="Prioridade" options={priorities} value={filter.priority} placeholder="Todas" onChange={priority=>change({priority})}/>
      </Card>}
    </div>
    {data && <>
      <Tabs.Content className="min-w-0" value="queue"><Queue data={data} filter={filter} change={change} open={setModal} clear={filtered?clear:undefined}/></Tabs.Content>
      <Tabs.Content className="min-w-0" value="analysis"><Analysis data={data} filter={filter} change={change} drill={drill} totals={pick(['sent','sentValue','openValue','review'])}/></Tabs.Content>
      {modal==='options' && admin && <Settings options={data.options} close={close} refresh={refresh}/>}
    </>}
    {typeof modal==='number' && <InvoiceDialog username={username} edit={edit} id={modal} close={close} refresh={()=>{manual.current=true;refresh()}}/>}
    {modal==='register' && edit && <ImportForm open={setModal} refresh={refresh} close={close}/>}
    {modal==='share' && <Share text={text} close={close}/>}
  </Tabs.Root>
}
