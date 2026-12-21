import { ChevronRight } from 'lucide-react'
import { dataHealth, type QualityCheck, type SourceHealth, type UnitUse } from '@/api/intelligence'
import { useServiceRead } from '@/lib/useServiceRead'
import { Button } from '@/components/ui/button'
import { Skeleton } from '@/components/ui/skeleton'
import { date, Table } from '@/features/stock/presentation'
import { count as formatCount, stamp } from '@/lib/format'
import { unitInfo } from '@/lib/units'

const statusLabel: Record<string, string> = { EmDia: 'Em dia', Atencao: 'Atenção', Atrasado: 'Atrasado', SemDados: 'Sem dados' }
const count = (n: number, one: string, many: string) => formatCount(n) + ' ' + (n === 1 ? one : many)

function lag(source: SourceHealth) {
  if (source.lagDays == null || source.lagDays === 0) return ''
  return ' · ' + count(source.lagDays, 'dia', 'dias')
}

export function DataHealthSkeleton() {
  return <div className="imp-health" role="status"><span className="sr-only">Vendo quem esqueceu de importar…</span>
    {[4, 3].map(rows => <section key={rows} className="stk-panel"><Skeleton className="stk-sk-title" />
      <div className="stk-sk-table">{Array.from({ length: rows }, (_, n) => <div key={n}><Skeleton /><Skeleton /><Skeleton /></div>)}</div></section>)}
  </div>
}

function Sources({ sources }: { sources: SourceHealth[] }) {
  const current = sources.filter(s => s.status === 'EmDia').length
  return <section className="stk-panel" aria-labelledby="imp-health-sources">
    <div className="stk-panel-title"><h2 id="imp-health-sources">Fontes de dados</h2>
      <span className="stk-caption">{current} de {sources.length} em dia</span></div>
    <Table title="Atualidade das fontes de dados" columns={['Fonte', 'Rotina', 'Situação', 'Dados até', 'Importado em', 'Afeta']}>
      {sources.map(source => <tr key={source.key}>
        <th scope="row">{source.name}<small className="stk-code">{source.detail}</small></th>
        <td data-label="Rotina" className="imp-nowrap">{source.cadence}</td>
        <td data-label="Situação"><span className="imp-status" data-status={source.status}>{statusLabel[source.status] ?? source.status}{lag(source)}</span></td>
        <td data-label="Dados até" className="imp-nowrap">{source.coveredThrough ? date(source.coveredThrough) : '—'}</td>
        <td data-label="Importado em">{stamp(source.importedAt)}</td>
        <td data-label="Afeta">{source.impact}</td>
      </tr>)}
    </Table>
  </section>
}

function Check({ check }: { check: QualityCheck }) {
  const label = <><span className="imp-check-title">{check.count > 0 && <ChevronRight className="imp-chevron" size={16} aria-hidden="true" />}{check.title}</span>
    <span className="imp-status" data-status={check.count === 0 ? 'EmDia' : check.severity === 'Alta' ? 'Atrasado' : 'Atencao'}>
      {check.count === 0 ? 'Sem novidade' : count(check.count, 'ocorrência', 'ocorrências')}</span></>
  if (check.count === 0) return <li className="imp-check"><div className="imp-check-head">{label}</div></li>
  const hidden = check.count - check.examples.length
  return <li className="imp-check"><details>
    <summary className="imp-check-head">{label}</summary>
    <p className="stk-caption">{check.impact}</p>
    <Table title={'Exemplos: ' + check.title} columns={['Código', 'Produto', 'Ocorrência']}>
      {check.examples.map((example, i) => <tr key={i}><th scope="row"><span className="stk-code">{example.code}</span></th>
        <td data-label="Produto">{example.name}</td><td data-label="Ocorrência">{example.detail}</td></tr>)}
    </Table>
    {hidden > 0 && <p className="stk-caption">Mais {count(hidden, 'ocorrência', 'ocorrências')} além dos exemplos.</p>}
  </details></li>
}

function Checks({ checks }: { checks: QualityCheck[] }) {
  const ordered = [...checks].sort((a, b) => Number(b.count > 0) - Number(a.count > 0)
    || Number(b.severity === 'Alta') - Number(a.severity === 'Alta'))
  const open = checks.filter(c => c.count > 0).length
  return <section className="stk-panel" aria-labelledby="imp-health-checks">
    <div className="stk-panel-title"><h2 id="imp-health-checks">Verificações de qualidade</h2>
      <span className="stk-caption">{open === 0 ? 'Sem novidade' : count(open, 'verificação com ocorrências', 'verificações com ocorrências')}</span></div>
    <ul className="imp-checks">{ordered.map(check => <Check key={check.key} check={check} />)}</ul>
  </section>
}

/** Unidades gravadas que o mapa de siglas ainda não reconhece: aparecem na tela como vieram do Soul MV. */
function Units({ units }: { units: UnitUse[] }) {
  const unknown = units.filter(u => !unitInfo(u.unit))
  return <section className="stk-panel" aria-labelledby="imp-health-units">
    <div className="stk-panel-title"><h2 id="imp-health-units">Unidades sem sigla</h2>
      <span className="stk-caption">{unknown.length === 0 ? 'Sem novidade' : `${formatCount(unknown.length)} de ${count(units.length, 'unidade', 'unidades')}`}</span></div>
    {unknown.length === 0 ? <p className="stk-caption">Todas as unidades do cadastro e das entradas recentes têm sigla.</p>
      : <><p className="stk-caption">Aparecem como vieram do Soul MV. Diga a sigla certa para incluir no mapa.</p>
        <Table title="Unidades sem sigla" columns={['Unidade no banco', 'Produtos', 'Exemplo']} numeric={[1]}>
          {unknown.map(u => <tr key={u.unit}><th scope="row">{u.unit || 'Em branco'}</th>
            <td data-label="Produtos" className="numeric">{formatCount(u.products)}</td>
            <td data-label="Exemplo">{u.exampleName}<small className="stk-code">{u.exampleCode}</small></td></tr>)}
        </Table></>}
  </section>
}

export function DataHealthPanel() {
  const { data, loading, error, retry } = useServiceRead(dataHealth)
  if (loading) return <DataHealthSkeleton />
  if (error || !data) return <section className="stk-panel"><h2>Situação dos dados</h2>
    <p role="alert">{error || 'A situação dos dados não carregou. Tenta de novo em alguns segundos.'}</p>
    <Button variant="outline" onClick={retry}>Tentar novamente</Button></section>
  return <div className="imp-health">
    <div className="imp-tools imp-health-bar"><span className="stk-caption">Situação em {date(data.asOf)}</span>
      <Button variant="outline" onClick={retry}>Atualizar situação</Button></div>
    <Sources sources={data.sources} />
    <Checks checks={data.checks} />
    <Units units={data.units} />
  </div>
}
