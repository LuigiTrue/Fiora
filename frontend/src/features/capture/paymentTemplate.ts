import type { CardPlan } from '@/api/trello'
import type { Result } from './workflow'
import { money } from '@/lib/format'

type Template = NonNullable<CardPlan['template']>
const normalize = (value: string) => value.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase()
const date = (iso: string) => iso.slice(0, 10).split('-').reverse().join('/')

export function quotationOptions(text = '') {
  return [...new Set(text.match(/(?<![0-9])[0-9]{7}(?![0-9])/g) ?? [])]
}

export function quotationNumber(text = '') {
  const options = quotationOptions(text)
  return options.length === 1 ? options[0] : ''
}

/** Cotação da nota: a informada pela pessoa ou a única das informações complementares. */
export const quotationOf = (result: Pick<Result, 'quotationNumber' | 'additionalInfo'>) => result.quotationNumber ?? quotationNumber(result.additionalInfo)

/** Vencimentos do XML ou, na nota aberta por PDF, os lidos do documento. */
export function dueDates(result: Pick<Result, 'files' | 'due'>) {
  if (!result.files.xml) return result.due ?? []
  const xml = new DOMParser().parseFromString(new TextDecoder().decode(result.files.xml), 'application/xml')
  const dates = Array.from(xml.getElementsByTagNameNS('*', 'dup'), dup =>
    dup.getElementsByTagNameNS('*', 'dVenc')[0]?.textContent?.trim() ?? '')
  return [...new Set(dates.filter(d => /^\d{4}-\d\d-\d\d$/.test(d)))].sort()
}

/** O que o título do cartão usa da nota. */
export type CardSubject = Pick<Result, 'name'> & { invoice: Pick<Result['invoice'], 'numero' | 'fornecedor'> }
function supplier(result: CardSubject) {
  const suffix = ' ' + result.invoice.numero
  return result.name.endsWith(suffix) ? result.name.slice(0, -suffix.length) : result.invoice.fornecedor
}

export function cardTitle(model: string, result: CardSubject, quotation: string, due: string) {
  const { numero } = result.invoice
  const fornecedor = supplier(result)
  const fields: Record<string, string> = {
    nf: 'NF ' + numero, fornecedor, cotacao: quotation.trim() || 'COTAÇÃO PENDENTE',
  }
  // "VENCIMENTO 01/2027" (o mês muda no modelo) ou "VALIDADE" viram a data do boleto.
  const deadline = (part: string) => /^(vencimento|validade)\b/.exec(normalize(part))?.[1].toUpperCase()
  return model.split(/\s+-\s+/).map(part => {
    const word = deadline(part.trim())
    if (word) return word + ' ' + (due ? date(due) : 'PENDENTE')
    return fields[normalize(part.trim())] ?? part
  }).join(' - ')
}

/** Descrição automática do cartão. Um dado que a nota não trouxe fica de fora, sem valor inventado. */
export function cardDescription(result: Pick<Result, 'name' | 'invoice' | 'receipt'>, template: Template) {
  const { invoice, receipt } = result
  return [
    template.description.trim(), 'Fornecedor: ' + supplier(result),
    'NF-e ' + invoice.numero + ' · Série ' + invoice.serie,
    invoice.emissao && 'Emissão: ' + date(invoice.emissao),
    invoice.valorTotal != null && 'Total: ' + money(invoice.valorTotal),
    receipt?.status === 'sent' && 'Enviada para assinatura pelo Autentique' + (receipt.sandbox ? ' (Sandbox).' : '.'),
  ].filter(Boolean).join('\n')
}

/** Troca o bloco entre os marcadores, ou acrescenta no fim. Devolve nulo se não couber na descrição do cartão. */
export function withSection(description: string, { start, end }: { start: string; end: string }, block?: string | null) {
  const from = description.indexOf(start)
  const to = from < 0 ? -1 : description.indexOf(end, from)
  const base = from >= 0 && to >= 0 ? (description.slice(0, from) + description.slice(to + end.length)).replace(/\n{3,}/g, '\n\n').trimEnd() : description
  const next = block ? base + '\n\n' + start + '\n' + block + '\n' + end : base
  return next.length <= 3000 ? next : null
}
