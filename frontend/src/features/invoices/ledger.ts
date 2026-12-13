import { useRef, useState } from 'react'
import { useNotifications } from '@/components/layout/Notifications'
import { localDay } from '@/lib/localDay'
import { preferenceKey, savePreference, usePreference } from '@/features/settings/preferences'
import { catalog } from '@/features/settings/catalog'

export interface InvoiceLine {
  code: string
  name: string
  unit: string
  quantity: number
  posted: boolean
}

export interface Invoice {
  id: string
  number: string
  supplier: string
  quotation: string
  cents: number
  due: string
  payments: { date: string; cents: number }[]
  lines: InvoiceLine[]
}

export type Changes = (book: Invoice[]) => Invoice[]
class InvoiceError extends Error {}

export const paid = (invoice: Invoice) => invoice.payments.reduce((sum, payment) => sum + payment.cents, 0)
export const balance = (invoice: Invoice) => invoice.cents - paid(invoice)
export const paymentStatus = (invoice: Invoice) => balance(invoice) === 0 ? 'Paga' : invoice.payments.length ? 'Parcialmente paga' : 'Em aberto'

export function parseCents(value: string) {
  if (!/^\d+(?:[.,]\d{1,2})?$/.test(value.trim())) return 0
  const [whole, fraction = ''] = value.trim().split(/[.,]/)
  const result = Number(whole + fraction.padEnd(2, '0'))
  return Number.isSafeInteger(result) ? result : 0
}

export function productLine(code: string, quantity: number): InvoiceLine {
  const product = catalog.find(item => item.code === code)
  if (!product || !Number.isFinite(quantity) || quantity <= 0) throw new InvoiceError('Selecione um produto e informe uma quantidade positiva.')
  return { code, name: product.name, unit: product.unit, quantity, posted: false }
}

const examples: Invoice[] = [
  { id: 'nf-8462', number: '008462', supplier: 'Vitalis Hospitalar', quotation: 'COT-104', cents: 1845000, due: '2026-12-09', payments: [], lines: [productLine('MED-0234', 200)] },
  { id: 'nf-2318', number: '002318', supplier: 'Norte Sul Distribuidora', quotation: 'COT-103', cents: 1260000, due: '2026-12-03', payments: [{ date: '2026-12-02', cents: 400000 }], lines: [productLine('MAT-0182', 150)] },
  { id: 'nf-5720', number: '005720', supplier: 'Medilar Suprimentos', quotation: 'COT-102', cents: 352050, due: '', payments: [], lines: [] },
  { id: 'nf-1190', number: '001190', supplier: 'Vitalis Hospitalar', quotation: 'COT-101', cents: 94000, due: '2026-12-01', payments: [{ date: '2026-11-30', cents: 94000 }], lines: [] },
]

function readBook(raw: string | null): Invoice[] {
  return raw === null ? examples : JSON.parse(raw)
}

export function addInvoice(invoice: Invoice): Changes {
  return book => {
    if (!invoice.number || !invoice.supplier || !invoice.quotation || invoice.cents <= 0) throw new InvoiceError('Preencha o número, o fornecedor, a cotação e o valor total da nota.')
    if (book.some(row => row.number.toLocaleLowerCase('pt-BR') === invoice.number.toLocaleLowerCase('pt-BR') && row.supplier.localeCompare(invoice.supplier, 'pt-BR', { sensitivity: 'base' }) === 0)) {
      throw new InvoiceError('Já existe uma nota com esse número para este fornecedor.')
    }
    return [invoice, ...book]
  }
}

function editInvoice(id: string, edit: (current: Invoice) => Invoice): Changes {
  return book => {
    if (!book.some(row => row.id === id)) throw new InvoiceError('A nota selecionada não está disponível.')
    return book.map(row => row.id === id ? edit(row) : row)
  }
}

export function addPayment(id: string, cents: number, date: string): Changes {
  return editInvoice(id, row => {
    if (cents <= 0 || cents > balance(row) || !Number.isSafeInteger(cents)) throw new InvoiceError('Informe um valor positivo até o saldo a pagar da nota.')
    if (!date || date > localDay()) throw new InvoiceError('Informe uma data de pagamento até hoje.')
    return { ...row, payments: [...row.payments, { date, cents }] }
  })
}

export function linkProduct(id: string, line: InvoiceLine): Changes {
  return editInvoice(id, row => {
    if (row.lines.some(item => item.code === line.code)) throw new InvoiceError('Este produto já está vinculado à nota.')
    return { ...row, lines: [...row.lines, line] }
  })
}

export function confirmPosting(id: string, code: string): Changes {
  return editInvoice(id, row => ({ ...row, lines: row.lines.map(line => line.code === code ? { ...line, posted: true } : line) }))
}

export function useInvoices(username: string) {
  const key = preferenceKey(username, 'invoices-v1')
  const raw = usePreference(key)
  const { notify } = useNotifications()
  const [busy, setBusy] = useState(false)
  const pending = useRef(false)
  const book = readBook(raw)

  async function commit(change: Changes, message: string) {
    if (pending.current) return false
    pending.current = true
    setBusy(true)
    try {
      const write = () => savePreference(key, change(readBook(localStorage.getItem(key))))
      if (navigator.locks) await navigator.locks.request(key, write)
      else write()
      notify(message)
      return true
    } catch (error) {
      notify(error instanceof InvoiceError ? error.message : 'Não foi possível salvar a alteração neste navegador.', 'error')
      return false
    } finally {
      pending.current = false
      setBusy(false)
    }
  }
  return { book, commit, busy }
}
export type InvoiceStore = ReturnType<typeof useInvoices>
