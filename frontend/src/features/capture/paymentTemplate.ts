import type { CardPlan, CardDraft } from '@/api/trello'
import type { Result } from './workflow'
import { money } from '@/lib/format'

type Template = NonNullable<CardPlan['template']>
export type PaymentDraft = CardDraft & { quotation: string }
const normalize = (value: string) => value.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase()
const date = (iso: string) => iso.slice(0, 10).split('-').reverse().join('/')

export function quotationOptions(text = '') {
  return [...new Set(text.match(/(?<![0-9])[0-9]{7}(?![0-9])/g) ?? [])]
}

export function quotationNumber(text = '') {
  const options = quotationOptions(text)
  return options.length === 1 ? options[0] : ''
}

export function dueDates(result: Result) {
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

export function preview(result: Result, template: Template, dates: string[]): PaymentDraft {
  const { invoice, receipt } = result
  const quotation = result.quotationNumber ?? quotationNumber(result.additionalInfo)
  const due = dates.length === 1 ? dates[0] : ''
  return {
    quotation, due, listId: '', labelIds: template.labelIds, templateId: template.id,
    taskIds: template.tasks.map(t => t.id), checkedIds: [],
    title: cardTitle(template.name, result, quotation, due),
    description: [
      template.description.trim(), 'Fornecedor: ' + supplier(result),
      'NF-e ' + invoice.numero + ' · Série ' + invoice.serie,
      'Emissão: ' + date(invoice.emissao),
      'Total: ' + money(invoice.valorTotal),
      'Enviada para assinatura pelo Autentique' + (receipt!.sandbox ? ' (Sandbox).' : '.'),
    ].filter(Boolean).join('\n'),
  }
}
