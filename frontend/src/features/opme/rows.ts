import type { OpmeKind, OpmeProcess } from '@/api/opme'
import type { LocalFile, MonthDir } from './folders'
import { folderId, kindNames, patientOf, plain } from './names'

export type Status = 'naoiniciado' | OpmeProcess['status']
export type Row = {
  id: string
  folder: string
  patient: string
  /** Dia escrito no nome da pasta. A data completa só existe depois de ler a nota. */
  day?: number
  process?: OpmeProcess
  status: Status
  /** A pasta existe no computador. Falso: o Fiora tem o registro, mas a pasta foi movida ou renomeada. */
  found: boolean
}

/** Pastas do mês com o registro de cada uma. Registro sem pasta continua na lista, para não sumir trabalho feito. */
export function rowsOf(month: MonthDir | undefined, processes: OpmeProcess[]): Row[] {
  const left = new Map(processes.map(p => [plain(p.folder), p]))
  const rows = (month?.folders ?? []).map((folder): Row => {
    const process = left.get(plain(folder))
    left.delete(plain(folder))
    return { id: folderId(folder), folder, ...patientOf(folder), process, status: process?.status ?? 'naoiniciado', found: true }
  })
  for (const process of left.values()) rows.push({ id: folderId(process.folder), folder: process.folder, ...patientOf(process.folder), process, status: process.status, found: false })
  return rows.sort((a, b) => (a.day ?? 32) - (b.day ?? 32) || a.patient.localeCompare(b.patient, 'pt-BR', { numeric: true }))
}

const signatures = (process: OpmeProcess) => process.documents.filter(d => d.kind === 'nota' || d.kind === 'entrada')
  .map(d => `${d.kind === 'nota' ? 'nota' : 'entrada'} ${d.signed} de ${d.signers || (d.kind === 'nota' ? 3 : 1)}`).join(' · ')

/** O que falta para a pasta avançar, em uma linha. */
export function pending({ status, process }: Pick<Row, 'status' | 'process'>) {
  if (!process) return ''
  if (status === 'finalizado') return 'Documentos assinados no cartão'
  if (status === 'aguardando') return 'Assinaturas: ' + signatures(process)
  if (process.missing.length) {
    const here = process.missing.filter(kind => !process.documents.some(d => d.kind === kind && d.name))
    if (here.length) return 'Falta: ' + here.map(kind => kindNames[kind]).join(', ')
    return process.card ? 'Falta anexar documentos ao cartão' : 'Falta criar o cartão no Trello'
  }
  return process.card ? 'Falta enviar para assinatura' : 'Falta criar o cartão no Trello'
}

const signed = / - ASSINADA(?: [0-9A-F]{16})?\.PDF$/i

/** PDF da nota sem os atestos: nem a versão preparada pelo Fiora, nem a assinada. */
export function originals(files: LocalFile[], process?: OpmeProcess) {
  const prepared = process?.documents.find(d => d.kind === 'nota')?.name
  const base = prepared && plain(prepared).replace(signed, '.PDF')
  return files.filter(f => f.kind === 'nota' && !signed.test(f.name) && plain(f.name) !== base)
}

/** Primeira etapa com pendência: é onde a pessoa parou. */
export function firstPending(process?: OpmeProcess) {
  const has = (kind: OpmeKind) => !!process?.documents.some(d => d.kind === kind && d.name)
  if (!has('nota')) return 'nota'
  if (!has('entrada') || !has('saida') || !has('checklist') || !(has('boleto') || process?.payment)) return 'documentos'
  return process!.card && !process!.missing.length ? 'assinaturas' : 'cartao'
}
