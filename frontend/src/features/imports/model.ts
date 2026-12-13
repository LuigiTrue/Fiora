import type { Kind, Registration } from '@/api/imports'

export const tabs = [
  { id: 'Consumo', label: 'Consumo diário' },
  { id: 'Financeiro', label: 'Consumo por estoque' },
  { id: 'Entradas', label: 'Entradas mensais' },
  { id: 'PDF', label: 'Posição de estoque' },
] as const

export const instructions: Record<Kind, string> = {
  Consumo: 'Anexe o R_CONS_DIARIO em CSV para atualizar o consumo diário da competência.',
  Financeiro: 'Anexe o R_SAI_SETOR_ESP_CONSO em CSV. O serviço consolida os preços mensais por produto a partir das saídas por setor.',
  Entradas: 'Anexe o R_RESUMO_ENTRADA em CSV para registrar os movimentos da competência.',
  PDF: 'Anexe o espelho de estoque do Soul MV em PDF.',
}
export const rules: Record<Kind, string> = {
  Consumo: 'Códigos de produto, quantidades, dias duplicados, cobertura e média de consumo.',
  Financeiro: 'Cabeçalho, códigos de produto e valores unitários para o cálculo dos preços mensais.',
  Entradas: 'Cabeçalhos, códigos, datas da competência e total geral quando informado.',
  PDF: 'Assinatura do arquivo PDF. A validação dos produtos e lotes ocorre ao exportar.',
}

export function brasiliaDay(now = new Date()) {
  const parts = new Intl.DateTimeFormat('en-CA', { timeZone: 'America/Sao_Paulo', year: 'numeric', month: '2-digit', day: '2-digit' }).formatToParts(now)
  const part = (name: string) => parts.find(value => value.type === name)?.value
  return [part('year'), part('month'), part('day')].join('-')
}

export function fileProblem(kind: Kind, file: Pick<File, 'name' | 'size'>) {
  const extension = kind === 'PDF' ? '.pdf' : '.csv'
  if (!file.name.toLowerCase().endsWith(extension)) return 'Selecione um arquivo ' + extension.toUpperCase() + '.'
  if (!file.size || file.size > 10 * 1024 * 1024) return 'O arquivo deve ter conteúdo e até 10 MiB.'
  if (kind !== 'PDF' && file.name.length > 255) return 'O nome do CSV deve ter até 255 caracteres.'
  return ''
}

export function monthStatus(record: Registration | undefined, month: string, today: string) {
  if (!record) return 'Pendente'
  if (record.status !== 2) return ['Pendente', 'Em processamento', 'Importado', 'Falhou', 'Cancelado'][record.status ?? 0]
  const [year, number] = month.split('-').map(Number)
  const end = month === today.slice(0, 7) ? today : new Date(Date.UTC(year, number, 0)).toISOString().slice(0, 10)
  return record.kind === 0 && (!record.through || record.through < end) ? 'Atualização pendente' : 'Importado'
}

export type Receipt = { name: string; items: number; at: string }
export function readReceipts(key: string): Receipt[] {
  try {
    const stored = JSON.parse(sessionStorage.getItem(key) ?? '[]')
    return Array.isArray(stored) ? stored.filter(row => row && typeof row.name === 'string' && typeof row.items === 'number' && typeof row.at === 'string') : []
  } catch { return [] }
}
