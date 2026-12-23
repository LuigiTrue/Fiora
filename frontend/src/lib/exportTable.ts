import { quantity } from './format'

type Cell = string | number | null | undefined
export type ExportColumn = { header: string; width: number; format?: (value: number) => string }
/** Tabela do PDF com título próprio, repetido a cada página. A largura das colunas é proporcional a `width`. `minor`: complemento da tabela anterior. */
export type ExportSection = { title: string; minor?: boolean; note?: string; columns: ExportColumn[]; rows: Cell[][] }
/** `notes` e `sections` valem só no PDF: linhas abaixo da referência e várias tabelas no lugar de `columns` e `rows`. */
export type ExportTable = {
  filename: string; title: string; sheet: string; reference: string; columns: ExportColumn[]; rows: Cell[][]
  notes?: string[]; sections?: ExportSection[]
}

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
  const body = ({ columns, rows }: Pick<ExportTable, 'columns' | 'rows'>) => rows.map(row =>
    row.map((value, i) => typeof value === 'number' ? (columns[i]?.format ?? quantity)(value) : value ?? '—'))
  let top = 23
  for (const note of table.notes ?? []) pdf.text(note, 14, top += 6)
  if (!table.sections) autoTable(pdf, { startY: top + 6, head: [table.columns.map(c => c.header)], body: body(table), headStyles: { fillColor: terracota } })
  const { width, height } = { width: pdf.internal.pageSize.getWidth() - 28, height: pdf.internal.pageSize.getHeight() }
  top += 6
  for (const section of table.sections ?? []) {
    // Título, cabeçalho e ao menos uma linha na mesma página.
    if (top > height - 45) { pdf.addPage(); top = 14 }
    const total = section.columns.reduce((sum, c) => sum + c.width, 0)
    const line = (content: string, fontSize: number, bold: boolean) => [{ content, colSpan: section.columns.length,
      styles: { fillColor: false as const, textColor: bold ? terracota : 60, fontSize, fontStyle: bold ? 'bold' as const : 'normal' as const, cellPadding: { top: 1, bottom: 1 } } }]
    autoTable(pdf, {
      startY: top, margin: { left: 14, right: 14 }, rowPageBreak: 'avoid', styles: { fontSize: 8.5, cellPadding: 1.5 }, headStyles: { fillColor: terracota },
      head: [line(section.title, section.minor ? 9.5 : 12, true), ...(section.note ? [line(section.note, 8.5, false)] : []), section.columns.map(c => c.header)],
      body: body(section), columnStyles: Object.fromEntries(section.columns.map((c, i) => [i, { cellWidth: width * c.width / total }])),
      didDrawPage: ({ cursor }) => { top = (cursor?.y ?? top) + 8 },
    })
  }
  pdf.save(table.filename + '.pdf')
}
