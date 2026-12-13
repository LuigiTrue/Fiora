import type { DashboardRow } from '@/api/indicators'
import { date, qty } from '@/features/stock/presentation'

const columns = ['Código', 'Item', 'Local', 'ABC', 'Saldo utilizável', 'Unidade', 'Cobertura (dias)', 'Status']
export async function exportGrid(format: 'xlsx' | 'pdf', rows: DashboardRow[], month: string, updated: string | null) {
  const filename = 'estoque-' + month.slice(0, 7)
  const reference = 'Espelho: ' + (updated ? new Date(updated).toLocaleDateString('pt-BR', { timeZone: 'America/Sao_Paulo' }) : 'indisponível') +
    ' | ABC: ' + date(month).slice(3)
  const values = rows.map(r => [r.code, r.name, r.site, r.abc, r.usable, r.unit, r.coverage, r.status])
  if (format === 'xlsx') {
    const { default: write } = await import('write-excel-file')
    await write([[{ value: reference }], columns.map(value => ({ value, fontWeight: 'bold' as const })),
      ...values.map(row => row.map(value => typeof value === 'number' ? { type: Number, value } : { type: String, value: value ?? '' }))],
      { fileName: filename + '.xlsx', sheet: 'Estoque', columns: [16, 45, 32, 8, 20, 12, 20, 26].map(width => ({ width })) })
  } else {
    const [{ jsPDF }, { autoTable }] = await Promise.all([import('jspdf'), import('jspdf-autotable')])
    const pdf = new jsPDF({ orientation: 'landscape' })
    pdf.setFontSize(14)
    pdf.text('Estoque por item e local', 14, 16)
    pdf.setFontSize(10)
    pdf.text(reference, 14, 23)
    autoTable(pdf, { startY: 29, head: [columns], body: values.map(row =>
      row.map(v => typeof v === 'number' ? qty(v) : v ?? '—')), headStyles: { fillColor: [11, 46, 59] } })
    pdf.save(filename + '.pdf')
  }
}
