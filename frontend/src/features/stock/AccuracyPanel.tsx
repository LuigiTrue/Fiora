import { useCallback, useState } from 'react'
import { Boxes, PackageX, Scale, Target } from 'lucide-react'
import { readAccuracy, type AccuracyReport, type AccuracyRow } from '@/api/intelligence'
import { Button } from '@/components/ui/button'
import { useServiceRead } from '@/lib/useServiceRead'
import { brl, date, Metric, period, qty, Table } from './presentation'
import { StockLoading } from './StockLoading'
import { StockSelect } from './StockSelect'
import './accuracy.css'

const percent = (n: number | null | undefined, sign = false) => n == null ? '—'
  : (sign && n > 0 ? '+' : '') + (n * 100).toLocaleString('pt-BR', { maximumFractionDigits: 1 }) + '%'
const days = (n: number | null) => n == null ? 'Sem consumo' : `${n.toLocaleString('pt-BR', { maximumFractionDigits: 0 })} dias`

const groupings = [
  { value: 'pattern', label: 'Por padrão de demanda', key: 'byPattern' },
  { value: 'abc', label: 'Por classe ABC', key: 'byAbc' },
  { value: 'stage', label: 'Por etapa do pedido', key: 'byStage' },
] as const

function Errors({ report }: { report: AccuracyReport }) {
  const [grouping, setGrouping] = useState<(typeof groupings)[number]['value']>('pattern')
  const current = groupings.find(g => g.value === grouping)!
  const rows: AccuracyRow[] = report[current.key]
  return <section className="stk-panel">
    <div className="stk-panel-title"><div><h2>Erro da previsão</h2>
      <p className="stk-caption">{report.origins} pontos de {report.horizon} dias{report.from && report.to ? `, de ${date(report.from)} a ${date(report.to)}` : ''}.
        Em cada ponto, as duas regras usam só o consumo conhecido até ali. WAPE é o erro absoluto sobre o consumo realizado; viés positivo é compra a mais. Valores em R$, pelo último preço.</p></div>
      <StockSelect label="Agrupar o erro" value={grouping} onChange={v => setGrouping(v as typeof grouping)} options={groupings.map(g => ({ value: g.value, label: g.label }))} /></div>
    {rows.length === 0 ? <p className="stk-empty">Sem ensaios com preço neste agrupamento.</p> :
      <Table title={'Erro da previsão ' + current.label.toLowerCase()} columns={['Grupo', 'Produtos', 'WAPE Fiora', 'WAPE planilha', 'Viés Fiora', 'Viés planilha', 'Fiora erra menos']}>
        {[...rows, ...(report.overall ? [report.overall] : [])].map(r => <tr key={r.group} data-total={r === report.overall || undefined}>
          <th scope="row">{r.group}<small className="stk-code">{qty(r.trials)} ensaios · {brl(r.actual)} consumidos</small></th>
          <td data-label="Produtos">{qty(r.items)}</td>
          <td data-label="WAPE Fiora" data-better={r.fioraWape != null && r.sheetWape != null && r.fioraWape < r.sheetWape || undefined}>{percent(r.fioraWape)}</td>
          <td data-label="WAPE planilha">{percent(r.sheetWape)}</td>
          <td data-label="Viés Fiora">{percent(r.fioraBias, true)}</td>
          <td data-label="Viés planilha">{percent(r.sheetBias, true)}</td>
          <td data-label="Fiora erra menos">{r.items ? `${qty(r.fioraBetter)} de ${qty(r.items)}` : '—'}</td></tr>)}
      </Table>}
    {report.unpriced > 0 && <p className="stk-caption acc-note">{report.unpriced} {report.unpriced === 1 ? 'produto ficou' : 'produtos ficaram'} fora por falta de preço importado.</p>}
  </section>
}

export function AccuracyPanel() {
  const read = useCallback((signal: AbortSignal) => readAccuracy(signal), [])
  const { data, loading, error, retry } = useServiceRead(read)
  if (loading) return <StockLoading section="acuracia" />
  if (error || !data) return <section className="stk-panel"><p role="alert">Falha ao consultar a acurácia. {error}</p><Button onClick={retry}>Tentar novamente</Button></section>
  const overall = data.overall
  const loss = data.losses.reduce((sum, l) => sum + l.value, 0)
  const lots = data.losses.reduce((sum, l) => sum + l.lots, 0)
  const available = data.availability.rows[0]
  return <>
    <div className="stk-metrics acc-metrics">
      <Metric icon={Target} label="Erro do Fiora (WAPE)" value={percent(overall?.fioraWape)} detail={overall ? `Planilha: ${percent(overall.sheetWape)}` : 'Sem histórico suficiente'} />
      <Metric icon={Scale} label="Viés do Fiora" value={percent(overall?.fioraBias, true)} detail={overall ? `Planilha: ${percent(overall.sheetBias, true)}` : 'Sem histórico suficiente'} />
      <Metric icon={PackageX} label="Perda por validade" value={brl(loss)} detail={`${lots} ${lots === 1 ? 'lote' : 'lotes'} em ${data.losses.length} meses`} />
      <Metric icon={Boxes} label="Disponibilidade" value={percent(available?.share)} detail={data.availability.days ? `${data.availability.days} dias com espelho` : 'Sem espelho nos últimos 90 dias'} />
    </div>
    {overall ? <Errors report={data} /> : <section className="stk-panel"><h2>Erro da previsão</h2>
      <p className="stk-empty">É preciso ter 120 dias de consumo diário importado desde janeiro de 2026 para o primeiro ponto de comparação.</p></section>}
    <section className="stk-panel">
      <div className="stk-panel-title"><div><h2>Cobertura e giro por etapa</h2>
        <p className="stk-caption">Saldo atual nos estoques do pedido contra o consumo diário médio dos últimos 90 dias. Giro anualizado: consumo de um ano ÷ saldo.</p></div></div>
      {data.stocks.length === 0 ? <p className="stk-empty">Sem saldo ou consumo com preço.</p> :
        <Table title="Cobertura e giro por etapa" columns={['Etapa', 'Produtos com saldo', 'Saldo', 'Consumo por dia', 'Cobertura', 'Giro']}>
          {data.stocks.map(s => <tr key={s.stage}><th scope="row">{s.stage}</th><td data-label="Produtos com saldo">{qty(s.items)}</td>
            <td data-label="Saldo">{brl(s.stockValue)}</td><td data-label="Consumo por dia">{brl(s.dailyValue)}</td>
            <td data-label="Cobertura">{days(s.coverageDays)}</td>
            <td data-label="Giro">{s.turnover == null ? 'Sem saldo' : `${s.turnover.toLocaleString('pt-BR', { maximumFractionDigits: 1 })} vezes ao ano`}</td></tr>)}
        </Table>}
    </section>
    <div className="acc-pair">
      <section className="stk-panel">
        <div className="stk-panel-title"><div><h2>Perda por validade</h2>
          <p className="stk-caption">Lotes dos estoques do pedido que ainda tinham saldo no espelho do dia da validade em diante.</p></div></div>
        <Table title="Perda por validade por mês" columns={['Mês', 'Lotes', 'Valor']}>
          {data.losses.map(l => <tr key={l.month}><th scope="row">{period(l.month)}</th><td data-label="Lotes">{l.lots}</td>
            <td data-label="Valor">{brl(l.value)}{l.unpriced > 0 && <small className="stk-code">{l.unpriced} sem preço</small>}</td></tr>)}
        </Table>
      </section>
      <section className="stk-panel">
        <div className="stk-panel-title"><div><h2>Disponibilidade</h2>
          <p className="stk-caption">Dos produtos com consumo nos últimos 90 dias, a parte dos dias com espelho em que havia saldo nos estoques do pedido. Aproxima o nível de serviço até haver ciclos de pedido no Fiora.</p></div></div>
        {data.availability.rows.length === 0 ? <p className="stk-empty">Nenhum espelho importado nos últimos 90 dias. Sem espelho, sem acuracidade: importa um em Atualização de dados.</p> :
          <Table title="Disponibilidade por classe ABC" columns={['Classe', 'Produtos', 'Com saldo']}>
            {data.availability.rows.map(r => <tr key={r.group} data-total={r.group === 'Todos' || undefined}><th scope="row">{r.group}</th>
              <td data-label="Produtos">{qty(r.items)}</td><td data-label="Com saldo">{percent(r.share)}</td></tr>)}
          </Table>}
      </section>
    </div>
  </>
}
