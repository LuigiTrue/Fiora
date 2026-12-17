import type { Filter, Panel } from '@/api/tracking'
import { Card } from '@/components/ui/card'
import { date, money, Select } from './shared'
import { count } from '@/lib/format'

function Bars({title,data,filter}:{title:string; data:Panel['categories']; filter:(name:string)=>void}) {
  const max=Math.max(...data.map(x=>x.count),1)
  return <Card className="flex min-w-0 flex-col gap-4 p-6"><h3>{title}</h3>
    {data.length===0 && <p className="text-muted-foreground">Sem novidade por aqui.</p>}
    <div className="grid gap-2">{data.map(x=><button type="button" key={x.label} className="track-bar" onClick={()=>filter(x.label)}>
      <span>{x.label}</span><strong>{x.count}</strong><span className="col-span-full h-2 overflow-hidden rounded-full bg-muted">
        <span className="block h-full rounded-full bg-primary" style={{width:x.count/max*100+'%'}}/></span>
    </button>)}</div>
  </Card>
}

function History({data,issues,period}:{data:Panel['timeline'];issues?:boolean;period:string}) {
  const max=Math.max(1,...data.map(d=>issues ? Math.max(d.opened,d.resolved) : d.forwarded))
  return <Card className="flex min-w-0 flex-col gap-4 p-6"><h3>{issues?'Movimento das pendências':'Notas encaminhadas pro pagamento'}</h3>
    <div className="flex gap-4 text-xs text-muted-foreground">
      <span className="flex items-center gap-1"><i className="size-2.5 rounded-sm bg-primary"/>{issues?'Abertas':'Notas distintas por período'}</span>
      {issues && <span className="flex items-center gap-1"><i className="size-2.5 rounded-sm bg-foreground"/>Resolvidas</span>}
    </div>
    <div className="overflow-x-auto"><div className="flex min-w-108 gap-1">
      {data.map(d=>{
        const label=period==='Mês'?date(d.start).slice(3):date(d.start).slice(0,5)
        return <div key={d.start} className="flex-1 text-center text-[11px] tabular-nums">
          <div className="flex h-40 items-end justify-center gap-0.5 border-b border-border">
            {(issues?[d.opened,d.resolved]:[d.forwarded]).map((v,i)=><span key={i}
              title={date(d.start)+' · '+(issues?(i?'Resolvidas':'Abertas'):'Encaminhadas')+' '+v}
              className={'relative block w-4 rounded-t-sm '+(i?'bg-foreground':'bg-primary')} style={{height:v/max*80+'%'}}>
              <span className="absolute inset-x-0 -top-5">{v}</span></span>)}
          </div><span className="mt-2 block text-muted-foreground">{label}</span>
        </div>
      })}
    </div></div>
  </Card>
}

export function Analysis({data,filter,change,drill,totals}:{data:Panel;filter:Filter;change:(f:Filter)=>void;drill:(f:Filter)=>void;totals:Panel['metrics']}) {
  const period=filter.period || 'Dia'
  return <div className="grid grid-cols-1 gap-4">
    <Card className="gap-0 py-0"><dl className="track-stats">{totals.map(m=><div key={m.id} className="track-stat">
      <dt>{m.label}</dt><dd>{m.currency?money(m.value):count(m.value)}</dd></div>)}</dl></Card>
    <div className="flex flex-wrap items-end justify-between gap-3">
      <p className="text-sm text-muted-foreground">Últimos 12 períodos até a data final do filtro ou hoje.</p>
      <Select label="Agrupar por" options={['Dia','Semana','Mês']} value={period} onChange={period=>change({period})}/>
    </div>
    <div className="grid grid-cols-1 gap-4 xl:grid-cols-2"><History data={data.timeline} period={period}/><History data={data.timeline} issues period={period}/></div>
    <div className="grid grid-cols-1 gap-4 lg:grid-cols-3">
      <Bars title="O que mais falta" data={data.categories} filter={kind=>drill({kind})}/>
      <Bars title="Prioridade das notas" data={data.priorities} filter={priority=>drill({priority})}/>
      <Bars title="Fornecedores que mais esquecem" data={data.suppliers} filter={supplier=>drill({supplier})}/>
    </div>
  </div>
}
