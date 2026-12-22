import { quantity } from './format'

type Cell = string | number | null | undefined
export type ExportColumn = { header: string; width: number; format?: (value: number) => string }
export type ExportTable = { filename: string; title: string; sheet: string; reference: string; columns: ExportColumn[]; rows: Cell[][] }

// Cabeçalho do PDF na cor primária Terracota (--primary, #853D29).
const terracota: [number, number, number] = [133, 61, 41]

/** Exporta uma tabela para Excel (número continua número) ou PDF (número formatado em pt-BR pela coluna). */
export async function exportTable(format: 'xlsx' | 'pdf', table: ExportTable) {
  if (format === 'xlsx') {
    const { default: write } = await import('write-excel-file')
    await write([[{ value: table.reference }], table.columns.map(c => ({ value: c.header, fontWeight: 'bold' as const })),
      ...table.rows.map(row => row.map(value => typeof value === 'number' ? { type: Number, value } : { type: String, value: value ?? '' }))],
      { fileName: table.filename + '.xlsx', sheet: table.sheet, columns: table.columns.map(c => ({ width: c.width })) })
    return
  }
  const [{ jsPDF }, { autoTable }] = await Promise.all([import('jspdf'), import('jspdf-autotable')])
  const pdf = new jsPDF({ orientation: 'landscape' })
  pdf.setFontSize(14)
  pdf.text(table.title, 14, 16)
  pdf.setFontSize(10)
  pdf.text(table.reference, 14, 23)
  autoTable(pdf, { startY: 29, head: [table.columns.map(c => c.header)], body: table.rows.map(row =>
    row.map((value, i) => typeof value === 'number' ? (table.columns[i]?.format ?? quantity)(value) : value ?? '—')), headStyles: { fillColor: terracota } })
  pdf.save(table.filename + '.pdf')
}
