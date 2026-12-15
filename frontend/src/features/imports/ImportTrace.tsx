import { FileCheck2, Search } from 'lucide-react'
import type { Issue, Kind } from '@/api/imports'
import { Spinner } from '@/components/ui/spinner'
import { Marker, MarkerContent, MarkerIcon } from '@/components/ui/marker'
import { rules } from './model'

export type Phase = 'empty' | 'badFile' | 'selected' | 'validating' | 'invalid' | 'review' | 'saving' | 'failed' | 'unknown' | 'done'
const occurrenceCount = (n: number) => n + (n === 1 ? ' ocorrência' : ' ocorrências')
const severity = ['Informação', 'Aviso', 'Erro', 'Crítico']

export function ImportIssues({ issues, stage, expanded }: { issues: Issue[]; stage: string; expanded: boolean }) {
  if (!issues.length) return null
  return <details className="imp-review imp-reveal" open={expanded || undefined}>
    <summary>{stage} · {occurrenceCount(issues.length)}</summary>
    <ul className="imp-issues">{issues.map((issue, i) => <li key={i}>
    <strong>{severity[issue.severity ?? 0]}</strong> · {issue.message || issue.code}
    <small>{[issue.rowNumber != null && 'Linha ' + issue.rowNumber, issue.columnName && 'Coluna ' + issue.columnName,
      issue.itemCode && 'Produto ' + issue.itemCode, issue.code].filter(Boolean).join(' · ')}</small>
  </li>)}</ul>
  </details>
}

export function ImportTrace({ kind }: { kind: Kind }) {
  return <div className="imp-trace">
    <Marker><MarkerIcon><FileCheck2 /></MarkerIcon><MarkerContent>Extensão e tamanho conferidos</MarkerContent></Marker>
    <Marker role="status"><MarkerIcon><Spinner /></MarkerIcon>
      <MarkerContent className="imp-shimmer">{kind === 'PDF' ? 'Verificando o formato do espelho…' : 'Lendo o relatório linha por linha. Sem pular nenhuma, ao contrário de certas contagens…'}</MarkerContent>
    </Marker>
    <Marker variant="separator"><MarkerContent>Verificações do arquivo</MarkerContent></Marker>
    <Marker><MarkerIcon><Search /></MarkerIcon><MarkerContent>{rules[kind]}</MarkerContent></Marker>
  </div>
}
