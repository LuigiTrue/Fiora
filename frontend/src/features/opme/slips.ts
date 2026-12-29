import type { OpmeInvoice, OpmeSlip } from '@/api/opme'
import { date, money } from '@/lib/format'

/** O que o boleto tem em comum com a nota. O número impresso nele costuma ser o do pedido, não o da NF. */
export function compareSlip(slip: OpmeSlip, invoice: OpmeInvoice | undefined, number?: string) {
  if (slip.origin === 'NF' && slip.number && slip.number === number) return { ok: true, text: 'O boleto traz o número desta nota.' }
  if (slip.amount == null) return { ok: false, text: 'O valor do boleto não foi lido. Confira pela imagem.' }
  const parts = invoice?.parts.length ? invoice.parts : invoice?.total != null ? [{ amount: invoice.total, due: undefined }] : []
  if (!parts.length) return { ok: false, text: 'A nota não trouxe valor para comparar. Confira pela imagem.' }
  const same = parts.filter(p => p.amount === slip.amount)
  if (!same.length) return { ok: false, text: `O boleto é de ${money(slip.amount)} e a nota, de ${parts.map(p => money(p.amount)).join(' ou ')}.` }
  if (slip.due && same.some(p => p.due) && !same.some(p => p.due === slip.due)) return { ok: false, text: `O valor confere, mas o boleto vence em ${date(slip.due)} e a nota indica ${same.map(p => p.due ? date(p.due) : 'outra data').join(' ou ')}.` }
  return { ok: true, text: 'Valor e vencimento conferem. Outras notas podem ter o mesmo valor: confirme o documento.' }
}
