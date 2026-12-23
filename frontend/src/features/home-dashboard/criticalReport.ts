import type { CriticalProduct } from '@/api/dashboard'
import type { AwaitingEntryList } from '@/api/stockAlerts'
import { date, days, plural, quantity, rate, stamp } from '@/lib/format'
import type { ExportColumn, ExportSection } from '@/lib/exportTable'
import { unitLabel } from '@/lib/units'

/** Situação por extenso, para o arquivo exportado. */
export const situation = (r: CriticalProduct) => !r.reason ? 'Sob demanda' : r.reason === 'Minimo' ? 'Abaixo do mínimo' : r.urgent ? 'Urgente' : 'Crítico'

/** Em quantas semanas o produto saiu; na base mensal, em quantos meses. */
export const frequency = (active: number, periods: number, monthly: boolean) =>
  active > 0 ? `saiu em ${active} de ${periods} ${monthly ? 'meses' : 'semanas'}` : 'sem saída em 3 meses'

/** Colunas do Excel, com a categoria. O PDF usa as mesmas, menos ela, que vira o título de cada tabela. */
export const criticalColumns: ExportColumn[] = [
  { header: 'Código', width: 12 }, { header: 'Produto', width: 48 }, { header: 'Categoria', width: 30 }, { header: 'Unidade', width: 10 },
  { header: 'Estoque', width: 18 }, { header: 'Média/dia', width: 12, format: v => rate(v) }, { header: 'Saídas', width: 18 },
  { header: 'Última saída', width: 14 }, { header: 'Cobertura (dias)', width: 16, format: v => days(v) }, { header: 'Quando acaba', width: 16 },
  { header: 'Situação', width: 18 }, { header: 'ABC', width: 6 }, { header: 'XYZ', width: 6 },
]
export const criticalRow = (r: CriticalProduct) => [r.code, r.name, r.category, unitLabel(r.unit), r.stock, r.dailyAverage,
  frequency(r.activePeriods, r.periods, r.monthlyBasis).replace('saiu em ', ''), r.lastConsumption ? date(r.lastConsumption) : '', r.coverage,
  r.stock <= 0 ? 'Zerado' : r.ruptureOn ? date(r.ruptureOn) : 'Sem previsão', situation(r), r.abc ?? '', r.xyz == null ? '' : 'XYZ'[r.xyz]]

const CATEGORY = 2
const withoutCategory = <T>(cells: T[]) => cells.filter((_, i) => i !== CATEGORY)
// Larguras do papel: a unidade, a curva e as saídas cabem em uma linha, e o nome fica com o resto.
const pdfWidths = [16, 76, 16, 18, 18, 28, 20, 19, 21, 18, 11, 11]
const pdfColumns = withoutCategory(criticalColumns).map((c, i) => ({ ...c, width: pdfWidths[i]! }))

/**
 * PDF dos críticos: uma tabela por tipo de produto, na ordem que a tela já tem, e no fim os que chegaram em NF e ainda não
 * tiveram a entrada feita no sistema. O estoque é sempre o do banco: a quantidade da NF só aparece ao lado.
 * `awaiting` nulo é o perfil que não abre o Acompanhamento de Notas Fiscais, e o arquivo diz isso.
 */
export function criticalPdf(rows: CriticalProduct[], awaiting: AwaitingEntryList | null): { notes: string[]; sections: ExportSection[] } {
  const arrivals = (r: CriticalProduct) => awaiting?.rows.filter(a => a.itemId === r.itemId) ?? []
  const arrived = rows.flatMap(row => arrivals(row).map(note => ({ row, note })))
  const waiting = new Set(arrived.map(a => a.row.itemId)).size
  const types = [...new Set(rows.map(r => r.category))].sort((a, b) => a.localeCompare(b, 'pt-BR'))
  const sections: ExportSection[] = types.map(type => {
    const group = rows.filter(r => r.category === type)
    return {
      title: `${type}: ${plural(group.length, 'produto')}`, columns: pdfColumns,
      rows: group.map(r => {
        const cells = withoutCategory(criticalRow(r))
        const notes = [...new Set(arrivals(r).map(a => a.invoice))]
        if (notes.length) cells[1] = `${r.name}\nJá chegou, sem entrada no sistema: NF ${notes.join(', ')}`
        return cells
      }),
    }
  })
  if (awaiting && arrived.length) sections.push({
    title: `Já chegaram, sem entrada no sistema: ${plural(waiting, 'produto')}`,
    note: `Produtos desta lista registrados em NF do Acompanhamento de Notas Fiscais com a entrada pendente. O estoque é o do sistema e não inclui o que chegou. Trello lido em ${stamp(awaiting.readAt, 'data não registrada')}.`,
    columns: [{ header: 'Código', width: 12 }, { header: 'Produto', width: 60 }, { header: 'Estoque no sistema', width: 20 }, { header: 'NF', width: 14 },
      { header: 'Fornecedor', width: 42 }, { header: 'Chegou na NF', width: 20 }, { header: 'Recebido em', width: 16 }],
    rows: arrived.map(({ row, note }) => [row.code, note.code === row.code ? row.name : `${row.name}\nNa NF: ${note.code} ${note.name}`,
      quantity(row.stock, row.unit), note.invoice, note.supplier, quantity(note.quantity, note.unit), date(note.receivedOn)]),
  })
  return {
    notes: [!awaiting ? 'As NFs sem entrada no sistema não entram neste arquivo: seu perfil não abre o Acompanhamento de Notas Fiscais.'
      : waiting ? `${plural(waiting, 'produto já chegou', 'produtos já chegaram')} em NF e ${waiting === 1 ? 'aguarda' : 'aguardam'} entrada no sistema: veja a última tabela.`
        : 'Nenhum produto desta lista está em NF com entrada pendente no sistema.'],
    sections,
  }
}
