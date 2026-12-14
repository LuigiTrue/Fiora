import { afterBatch, syncWithFolder } from '../capture/syncDocuments'
import { useEffect, useRef, useState } from 'react'
import { Tabs } from 'radix-ui'
import { ArrowDown, ArrowUp, CalendarClock, ChevronLeft, ChevronRight, CircleAlert, Copy, FileText, ListFilter, Plus, RefreshCw, Settings2, Timer } from 'lucide-react'
import { panel, type Filter, type Panel } from '@/api/tracking'
import { Button } from '@/components/ui/button'
import { Card } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import { PageTabList } from '@/components/ui/PageTabList'
import { Analysis } from './Analysis'
import { ImportForm, Settings } from './Forms'
import { InvoiceDialog } from './InvoiceDialog'
import { date, kinds, Loading, money, priorities, problem, Select, Share, stamp } from './shared'
import './tracking.css'

const tabs=[{id:'queue',label:'Notas fiscais'},{id:'analysis',label:'Análises'}]
const icons=[FileText,CircleAlert,Timer,CalendarClock]
const columns=[['number','Nota fiscal'],['supplier','Fornecedor'],['','Cotação'],['total','Valor'],['due','Vencimento'],
  ['issues','Pendências'],['status','Situação'],['forward','Encaminhamento'],['','Sincronização']]
const initial:Filter={page:1,dateField:'Emissão',sort:'due',period:'Dia'}

const EASE=(t:number)=>1-Math.pow(1-t,4)
const still=()=>window.matchMedia('(prefers-reduced-motion: reduce)').matches

// No celular, as linhas viram um carrossel com encaixe. O arraste é nativo; os botões fazem uma transição curta.
function useCarousel(page:number) {
  const track=useRef<HTMLTableSectionElement>(null)
  const frame=useRef(0)
  const [index,setIndex]=useState(0)
  useEffect(()=>{
    track.current?.scrollTo({left:0})
    setIndex(0)
  },[page])
  useEffect(()=>()=>cancelAnimationFrame(frame.current),[])
  const cards=()=>Array.from(track.current?.children ?? []) as HTMLElement[]
  const offset=(card:HTMLElement)=>card.offsetLeft-(track.current!.clientWidth-card.offsetWidth)/2
  function onScroll() {
    const el=track.current
    if (!el) return
    const center=el.scrollLeft+el.clientWidth/2
    const list=cards()
    let best=0
    list.forEach((c,i)=>{
      if (Math.abs(c.offsetLeft+c.offsetWidth/2-center)<Math.abs(list[best].offsetLeft+list[best].offsetWidth/2-center)) best=i
    })
    setIndex(best)
  }
  function go(step:number) {
    const el=track.current
    const card=cards()[index+step]
    if (!el || !card) return
    cancelAnimationFrame(frame.current)
    const from=el.scrollLeft, to=Math.max(0,offset(card))
    if (still()) { el.scrollLeft=to; return }
    // O encaixe obrigatório desfaria cada quadro da animação. Fica suspenso só durante os 200 ms.
    el.style.scrollSnapType='none'
    const start=performance.now()
    const tick=(now:number)=>{
      const t=Math.min(1,(now-start)/200)
      el.scrollLeft=from+(to-from)*EASE(t)
      if (t<1) frame.current=requestAnimationFrame(tick)
      else el.style.scrollSnapType=''
    }
    frame.current=requestAnimationFrame(tick)
  }
  return {track,index,onScroll,go}
}

function Queue({data,filter,change,open}:{data:Panel;filter:Filter;change:(f:Filter)=>void;open:(id:number)=>void}) {
  const carousel=useCarousel(data.page)
  const total=data.rows.length
  return <Card className="gap-0 py-0">
    <div className="overflow-auto">
      <div className="flex items-center gap-2 border-b border-border bg-muted px-4 py-2 md:hidden">
        <span className="text-xs">Ordenar</span>
        <select aria-label="Ordenar notas por" value={filter.sort ?? 'due'} onChange={e=>change({sort:e.target.value,descending:false})}>
          {columns.filter(([key])=>key).map(([key,label])=><option key={key} value={key}>{label}</option>)}
        </select>
        <Button size="icon" variant="outline" aria-label="Inverter ordem" onClick={()=>change({descending:!filter.descending})}>
          {filter.descending?<ArrowDown/>:<ArrowUp/>}
        </Button>
      </div>
      <table className="track-table data-table">
        <thead><tr>{columns.map(([key,label])=><th key={label} aria-sort={key===filter.sort?(filter.descending?'descending':'ascending'):undefined}>
          {key?<button type="button" onClick={()=>change({sort:key,descending:filter.sort===key && !filter.descending})}>
            {label}{filter.sort===key && (filter.descending?<ArrowDown size={14}/>:<ArrowUp size={14}/>)}</button>:label}
        </th>)}</tr></thead>
        <tbody ref={carousel.track} onScroll={carousel.onScroll}>{data.rows.map(n=><tr key={n.id} onClick={()=>open(n.id)} data-titled={n.title?true:undefined}>
          <td><button className="font-semibold text-(--action-ink)" onClick={e=>{e.stopPropagation();open(n.id)}}>
            <span className="track-nf">NF {n.number}</span>{n.title && <span className="track-card-title">{n.title}</span>}
          </button></td>
          <td className="max-w-55 min-w-36 font-medium wrap-anywhere">{n.supplier}</td>
          <td>{n.quote || '—'}</td><td className="whitespace-nowrap">{money(n.total)}</td>
          <td><strong>{date(n.due)}</strong><small data-level={n.priority}>{n.operation==='Pago por inferência do Trello'?'Baixa presumida':n.priority}{n.days!=null && ' · '+(n.days===0?'hoje':n.days<0?'há '+(-n.days)+' d':n.days+' d')}</small></td>
          <td className="max-w-56 min-w-36">{n.issues.length?n.issues.join(' · '):'—'}</td>
          <td><span className={n.operation==='Movido para análise' || n.operation==='Devolvida'?'font-semibold text-(--action-ink)':undefined}>{n.operation}</span><small>{n.document}</small></td>
          <td>{date(n.forwarded)}</td><td>{n.synced?date(n.synced):'Pendente'}<small>{n.error?'Falha na consulta':n.synced?stamp(n.synced).slice(-5):''}</small></td>
        </tr>)}</tbody>
      </table>
    </div>
    {total>1 && <div className="track-carousel-nav md:hidden">
      <Button variant="outline" size="icon" aria-label="Nota anterior" disabled={carousel.index<=0} onClick={()=>carousel.go(-1)}><ChevronLeft/></Button>
      <span aria-live="polite">Nota {carousel.index+1} de {total}</span>
      <Button variant="outline" size="icon" aria-label="Próxima nota" disabled={carousel.index>=total-1} onClick={()=>carousel.go(1)}><ChevronRight/></Button>
    </div>}
    {!data.count && <div className="p-8 text-center text-muted-foreground">Nenhuma nota nesta seleção. Confira os filtros e sincronize a lista do Trello.</div>}
    <div className="flex flex-wrap items-center justify-between gap-2 border-t border-border px-4 py-2">
      <span>{data.count} {data.count===1?'nota':'notas'}</span>
      <div className="flex items-center gap-2">
        <Button variant="outline" size="icon" aria-label="Página anterior" disabled={data.page<=1} onClick={()=>change({page:data.page-1})}><ChevronLeft/></Button>
        {data.page} de {data.pages}
        <Button variant="outline" size="icon" aria-label="Próxima página" disabled={data.page>=data.pages} onClick={()=>change({page:data.page+1})}><ChevronRight/></Button>
      </div>
    </div>
  </Card>
}

export default function TrackingPage({admin,username}:{admin:boolean;username:string}) {
  const [data,setData]=useState<Panel>()
  const [filter,setFilter]=useState(initial)
  const [tab,setTab]=useState('queue')
  const [expanded,setExpanded]=useState(false)
  const [totals,setTotals]=useState(false)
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
    if(previous===undefined || !data.success || previous===data.success || automatic.current) return
    const controller=new AbortController()
    automatic.current=controller
    afterBatch(username,controller.signal).then(message=>{
      if(!controller.signal.aborted && message) setMessage(message)
    }).catch(()=>{if(!controller.signal.aborted) setMessage('Confira a pasta e sincronize os anexos novamente.')})
      .finally(()=>{automatic.current=null})
  },[data,username])
  const refresh=()=>setVersion(v=>v+1)
  const close=()=>setModal(undefined)
  const change=(patch:Filter)=>setFilter(f=>({...f,page:1,...patch}))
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
  const fields=[filter.kind,filter.document,filter.supplier,filter.priority,filter.operation,filter.from,filter.until].filter(Boolean)
  const metric=(m:Panel['metrics'][number],i:number)=>{
    const Icon=i<icons.length ? icons[i] : undefined
    return <button key={m.id} type="button" aria-pressed={m.id===(filter.metric||'all')}
      className={Icon?'track-metric':'track-stat'} onClick={()=>drill({metric:m.id===filter.metric?'all':m.id})}>
      <span>{m.label}</span><strong>{m.currency?money(m.value):m.value.toLocaleString('pt-BR')}</strong>
      {Icon && <span className="track-icon"><Icon size={19}/></span>}
    </button>
  }
  return <Tabs.Root value={tab} onValueChange={setTab} className="track grid min-w-0 gap-4">
    <div className="flex flex-wrap items-center justify-between gap-3">
      <PageTabList label="Acompanhamento de notas" tabs={tabs}/>
      <div className="flex flex-wrap gap-2">
        {admin && <Button variant="outline" size="icon" aria-label="Configurar acompanhamento" disabled={!data} onClick={()=>setModal('options')}><Settings2/></Button>}
        <Button variant="outline" disabled={!!busy} onClick={()=>void run('sync')}><RefreshCw className={busy==='sync'?'motion-safe:animate-spin':''}/>{busy==='sync'?'Sincronizando…':'Sincronizar'}</Button>
        <Button onClick={()=>setModal('register')}><Plus/>Registrar nota</Button>
      </div>
    </div>
    {error && <div role="alert">{error} <Button variant="outline" onClick={refresh}>Tentar novamente</Button></div>}
    {message && <span role="status">{message}</span>}
    {!data && loading && <Loading/>}
    {data && <>
      <div className="track-metrics">{metrics.slice(0,4).map(metric)}</div>
      <Button className="md:hidden" variant="outline" aria-expanded={totals} onClick={()=>setTotals(!totals)}>
        {totals?'Recolher indicadores':'Ver indicadores financeiros e documentais'}
      </Button>
      <Card className={'gap-0 py-0 '+(totals?'':'hidden md:block')}>
        <div className="track-stats">{metrics.slice(4,8).map((m,i)=>metric(m,i+4))}</div>
        <div className="track-stats track-categories">{metrics.slice(8).map((m,i)=>metric(m,i+8))}</div>
      </Card>
      <div className="flex flex-wrap items-center justify-between gap-2 text-xs text-muted-foreground">
        <span>Trello · Última sincronização de lote · {stamp(data.success)} {data.stale>0 && ' · '+data.stale+' com dados pendentes ou desatualizados'}</span>
        {loading && <span role="status">Atualizando…</span>}
        {data.failure && <span role="alert">{data.failure}</span>}
      </div>
    </>}
    <div className="grid gap-3">
      <div className="flex flex-wrap items-center gap-2">
        <Input className="track-search min-w-48 flex-1 bg-card" type="search" aria-label="Pesquisar nota" placeholder="Número, fornecedor ou cotação" value={filter.search ?? ''} onChange={e=>change({search:e.target.value})}/>
        <Button variant="outline" aria-expanded={expanded} onClick={()=>setExpanded(!expanded)}><ListFilter/>Filtros{fields.length?' ('+fields.length+')':''}</Button>
        {(fields.length>0 || filter.search || (filter.metric && filter.metric!=='all')) && <Button variant="ghost" onClick={()=>setFilter(initial)}>Limpar filtros</Button>}
        <Button variant="outline" disabled={!!busy || !data || loading} onClick={()=>void run('share')}><Copy/>Relação de pendências</Button>
      </div>
      {fields.length>0 && !expanded && <span className="text-xs text-muted-foreground">
        {filter.from || filter.until ? filter.dateField+' · ' : ''}{fields.join(' · ')}</span>}
      {expanded && <Card className="track-filters grid grid-cols-1 gap-3 p-6 sm:grid-cols-2 lg:grid-cols-4">
        <Select label="Período por" options={['Emissão','Entrada','Vencimento','Encaminhamento']} value={filter.dateField} onChange={dateField=>change({dateField})}/>
        <label>De<Input type="date" value={filter.from ?? ''} onChange={e=>change({from:e.target.value||null})}/></label>
        <label>Até<Input type="date" value={filter.until ?? ''} onChange={e=>change({until:e.target.value||null})}/></label>
        <label>Fornecedor<Input value={filter.supplier ?? ''} onChange={e=>change({supplier:e.target.value})}/></label>
        <Select label="Pendência" options={kinds} value={filter.kind} placeholder="Todas" onChange={kind=>change({kind})}/>
        <Select label="Documentação" options={['Pendente','Conferir','Regular','Fora da lista']} value={filter.document} placeholder="Todas" onChange={document=>change({document})}/>
        <Select label="Situação operacional" options={['Na lista','Regularização','Apta','Movido para análise','Devolvida','Pago por inferência do Trello']} value={filter.operation} placeholder="Em acompanhamento" onChange={operation=>change({operation})}/>
        <Select label="Prioridade" options={priorities} value={filter.priority} placeholder="Todas" onChange={priority=>change({priority})}/>
      </Card>}
    </div>
    {data && <>
      <Tabs.Content className="min-w-0" value="queue"><Queue data={data} filter={filter} change={change} open={setModal}/></Tabs.Content>
      <Tabs.Content className="min-w-0" value="analysis"><Analysis data={data} filter={filter} change={change} drill={drill}/></Tabs.Content>
      {modal==='options' && admin && <Settings options={data.options} close={close} refresh={refresh}/>}
    </>}
    {typeof modal==='number' && <InvoiceDialog username={username} id={modal} close={close} refresh={()=>{manual.current=true;refresh()}}/>}
    {modal==='register' && <ImportForm open={setModal} refresh={refresh} close={close}/>}
    {modal==='share' && <Share text={text} close={close}/>}
  </Tabs.Root>
}
