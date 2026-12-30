import type { OpmeKind } from '@/api/opme'

/** Nomes de pastas e arquivos do OPME: ano | mês | paciente. Só texto, sem tocar em arquivos. */
export const months = ['Janeiro', 'Fevereiro', 'Março', 'Abril', 'Maio', 'Junho', 'Julho', 'Agosto', 'Setembro', 'Outubro', 'Novembro', 'Dezembro']
export const kinds: OpmeKind[] = ['nota', 'entrada', 'saida', 'checklist', 'boleto']
export const kindLabels: Record<OpmeKind, string> = {
  nota: 'Nota fiscal', entrada: 'Entrada no sistema', saida: 'Saída para o setor', checklist: 'Checklist de OPME', boleto: 'Boleto',
}
/** Os mesmos documentos no meio de uma frase. */
export const kindNames: Record<OpmeKind, string> = { nota: 'nota fiscal', entrada: 'entrada', saida: 'saída', checklist: 'checklist', boleto: 'boleto' }
/** Subpasta do mês com os boletos que ainda não têm nota. */
export const slipsFolder = 'BOLETOS'

export const plain = (value: string) => value.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toUpperCase().replace(/\s+/g, ' ').trim()
const plainMonths = months.map(plain)

/** Mês (1 a 12) de uma pasta: "10 OUTUBRO", "OUTUBRO 2026", "10" ou "10-2026". */
export function monthOf(name: string) {
  const text = plain(name)
  const named = plainMonths.findIndex(month => new RegExp('(^|[^A-Z])' + month + '([^A-Z]|$)').test(text))
  if (named >= 0) return named + 1
  const number = /^(0?[1-9]|1[0-2])(?![0-9])/.exec(text)
  // "05 MARIA" é a pasta de um paciente, não o mês de maio.
  return number && !/[A-Z]/.test(text) ? Number(number[1]) : undefined
}

export const yearOf = (name: string) => {
  const year = /(?<![0-9])(20[0-9]{2})(?![0-9])/.exec(name)
  return year ? Number(year[1]) : undefined
}

/** Nome da pasta de um mês novo no mesmo jeito das que já existem ("09 SETEMBRO" → "10 OUTUBRO"). */
export function monthFolderName(month: number, siblings: string[] = []) {
  const sample = siblings.find(name => monthOf(name))
  const number = String(month).padStart(2, '0')
  if (!sample) return number + ' ' + months[month - 1].toUpperCase()
  const from = monthOf(sample)!
  const bare = !/^0?[0-9](?![0-9])/.test(sample) || sample.startsWith('0') ? number : String(month)
  const cased = (text: string) => text === text.toUpperCase() ? months[month - 1].toUpperCase()
    : text === text.toLowerCase() ? months[month - 1].toLowerCase() : months[month - 1]
  // O acento muda o tamanho do texto: compare palavra por palavra.
  return sample.replace(/[\p{L}\p{M}]+/gu, word => plain(word) === plainMonths[from - 1] ? cased(word) : word)
    .replace(/^(0?[1-9]|1[0-2])(?![0-9])/, digits => Number(digits) === from ? bare : digits)
}

const reserved = /^(BOLETOS?|SUBSTITUIDOS|CHECK-? ?LISTS?|NOTAS?( FISCAIS)?|NFS?)$/
/** Pastas do mês que não são de paciente. */
export const isPatientFolder = (name: string) => !/^[.~]/.test(name) && !reserved.test(plain(name))

/** "05 MARIA DE TESTE" → dia 5 e nome do paciente. Sem o dia, o nome é a pasta inteira. */
export function patientOf(folder: string) {
  const match = /^(0?[1-9]|[12][0-9]|3[01])(?:\s*[-–._]\s*|\s+)(\D.*)$/.exec(folder.trim())
  return match ? { day: Number(match[1]), patient: match[2].trim() } : { day: undefined, patient: folder.trim() }
}

/** Nome de pasta aceito pelo Windows. */
export function safeFolder(value: string) {
  const clean = value.normalize('NFC').replace(/[<>:"/\\|?*\p{Cc}\p{Cf}]/gu, ' ').replace(/\s+/g, ' ').trim()
  return Array.from(clean).slice(0, 110).join('').replace(/^[.~ ]+|[. ]+$/g, '')
}

/** "[dia do procedimento] [nome completo do paciente]"; com o nome já ocupado por outra nota, ganha 02, 03… */
export function patientFolderName(day: number, patient: string, taken: Iterable<string> = []) {
  const base = safeFolder(String(day).padStart(2, '0') + ' ' + patient.toUpperCase())
  const used = new Set(Array.from(taken, plain))
  let name = base
  for (let n = 2; used.has(plain(name)); n++) name = base + ' ' + String(n).padStart(2, '0')
  return name
}

const signedSuffix = / - ASSINADA(?: [0-9A-F]{16})?$/
/** Documento a que um PDF da pasta do paciente corresponde, pelo nome. O que não for reconhecido é tratado como nota. */
export function kindOf(file: string, patient: string): OpmeKind | undefined {
  if (/^[.~]/.test(file) || !/\.pdf$/i.test(file)) return
  const text = plain(file.replace(/\.pdf$/i, '')).replace(signedSuffix, '')
  if (/(^|[^A-Z])ENTRADA([^A-Z]|$)/.test(text)) return 'entrada'
  if (/(^|[^A-Z])SAIDA([^A-Z]|$)/.test(text)) return 'saida'
  if (/BOLETO/.test(text) || /^PV ?[0-9]+/.test(text)) return 'boleto'
  if (/CHECK-? ?LIST/.test(text) || text === plain(patient).replace(/ 0[2-9]$/, '') || text === plain(patient)) return 'checklist'
  return 'nota'
}

/** PDF da nota como veio do fornecedor, antes dos atestos. */
export const originalName = (number: string) => 'NF ' + number + '.pdf'

export const documentName = (kind: OpmeKind, supplier: string, number: string, patient: string) => {
  const base = safeFolder(supplier.toUpperCase() + ' ' + number)
  return (kind === 'checklist' ? safeFolder(patient.toUpperCase()) : kind === 'nota' ? safeFolder('NF ' + number + ' - ' + supplier.toUpperCase()) :
    base + { entrada: ' - ENTRADA', saida: ' - SAIDA', boleto: ' - BOLETO' }[kind]) + '.pdf'
}

/** Identificador curto da pasta para o endereço da tela: o nome do paciente não vai para a URL. */
export function folderId(name: string) {
  let hash = 0x811c9dc5
  for (const char of plain(name)) hash = Math.imul(hash ^ char.codePointAt(0)!, 0x01000193) >>> 0
  return hash.toString(36)
}

/** `?mes=2026-10`. */
export function monthParam(value: string | null) {
  const match = /^(20[0-9]{2})-(0[1-9]|1[0-2])$/.exec(value ?? '')
  return match ? { year: Number(match[1]), month: Number(match[2]) } : undefined
}
export const monthKey = (year: number, month: number) => year + '-' + String(month).padStart(2, '0')
export const monthLabel = (year: number, month: number) => months[month - 1] + ' de ' + year
