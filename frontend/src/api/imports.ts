import { post, request, type CsvKind } from './client'
import type { components } from './schema'

type Schema = components['schemas']
export type Registration = Schema['ReportRegistration']
export type Issue = Schema['ConsumptionImportIssueDto']
export type Preview = Schema['ReportPreview']
export type Kind = CsvKind | 'PDF'

export async function registrations(signal: AbortSignal) {
  const rows: Registration[] = []
  for (let page = 1; ; page++) {
    const response = await request(`/api/importacoes/historico?pagina=${page}`, { signal })
    const data: Schema['ReportRegistrationPagedResultDto'] = await response.json()
    if (!Array.isArray(data.items) || !data.pageSize || data.totalCount == null) throw new Error('Histórico inválido.')
    rows.push(...data.items)
    if (!data.items.length || page * data.pageSize >= data.totalCount) return rows
  }
}

export async function previewFile(kind: CsvKind, file: File, month: string): Promise<Preview> {
  const form = new FormData()
  form.append('arquivo', file)
  form.append('competencia', month + '-01')
  return (await post(`/api/importacoes/${kind}/previa`, form)).json()
}

export async function confirmFile(kind: CsvKind, ticket: string): Promise<Schema['ConsumptionImportResultDto']> {
  return (await post(`/api/importacoes/${kind}/confirmacao`, { ticket })).json()
}

export function discardFile(kind: CsvKind, ticket: string) {
  return post(`/api/importacoes/${kind}/descarte`, { ticket })
}

export async function importMirror(file: File): Promise<Schema['StockImportResult']> {
  const form = new FormData()
  form.append('arquivo', file)
  return (await post('/api/importacoes/estoque/pdf', form)).json()
}
