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

/** Tipo do cadastro, gravado ou sugerido. */
export const typeName = (r: CriticalProduct) => r.type ?? 'Sem tipo'

/** Colunas do Excel, com o tipo. O PDF usa as mesmas, menos ela. */
export const criticalColumns: ExportColumn[] = [
  { header: 'Código', width: 12 }, { header: 'Produto', width: 48 }, { header: 'Tipo', width: 30 }, { header: 'Unidade', width: 10 },
  { header: 'Estoque', width: 18 }, { header: 'Média/dia', width: 12, format: v => rate(v) }, { header: 'Saídas', width: 18 },
  { header: 'Última saída', width: 14 }, { header: 'Cobertura (dias)', width: 16, format: v => days(v) }, { header: 'Quando acaba', width: 16 },
  { header: 'Situação', width: 18 }, { header: 'ABC', width: 6 }, { header: 'XYZ', width: 6 },
]
export const criticalRow = (r: CriticalProduct) => [r.code, r.name, typeName(r), unitLabel(r.unit), r.stock, r.dailyAverage,
  frequency(r.activePeriods, r.periods, r.monthlyBasis).replace('saiu em ', ''), r.lastConsumption ? date(r.lastConsumption) : '', r.coverage,
  r.stock <= 0 ? 'Zerado' : r.ruptureOn ? date(r.ruptureOn) : 'Sem previsão', situation(r), r.abc ?? '', r.xyz == null ? '' : 'XYZ'[r.xyz]]

const TYPE = 2
const withoutType = <T>(cells: T[]) => cells.filter((_, i) => i !== TYPE)
// Larguras do papel: a unidade, a curva e as saídas cabem em uma linha, e o nome fica com o resto.
const pdfWidths = [16, 76, 16, 18, 18, 28, 20, 19, 21, 18, 11, 11]
const pdfColumns = withoutType(criticalColumns).map((c, i) => ({ ...c, width: pdfWidths[i]! }))

// Soro é da farmácia, como na reposição. O que não é medicamento, inclusive o produto sem tipo, fica nos materiais.
const isMedication = (r: CriticalProduct) => r.kind === 'Medication' || r.kind === 'Solution'
const arrivalColumns: ExportColumn[] = [{ header: 'Código', width: 12 }, { header: 'Produto', width: 60 }, { header: 'Estoque no sistema', width: 20 },
  { header: 'NF', width: 14 }, { header: 'Fornecedor', width: 42 }, { header: 'Chegou na NF', width: 20 }, { header: 'Recebido em', width: 16 }]

/**
 * PDF dos críticos, em duas partes: medicamentos e materiais, na ordem que a tela já tem. Cada parte termina com os produtos
 * dela que chegaram em NF e ainda não tiveram a entrada feita no sistema. O estoque é sempre o do banco: a quantidade da NF
 * só aparece ao lado. `awaiting` nulo é o perfil que não abre o Acompanhamento de Notas Fiscais, e o arquivo diz isso.
 */
export function criticalPdf(rows: CriticalProduct[], awaiting: AwaitingEntryList | null, author: string): { notes: string[]; sections: ExportSection[] } {
  const arrivals = (r: CriticalProduct) => awaiting?.rows.filter(a => a.itemId === r.itemId) ?? []
  const part = (name: string, group: CriticalProduct[]): ExportSection[] => {
    if (!group.length) return []
    const arrived = group.filter(r => arrivals(r).length)
    return [{
      title: `${name.toUpperCase()}: ${plural(group.length, 'produto')}`, columns: pdfColumns,
      rows: group.map(r => {
        const cells = withoutType(criticalRow(r))
        const invoices = [...new Set(arrivals(r).map(a => a.invoice))]
        if (invoices.length) cells[1] = `${r.name}\nJá chegou, sem entrada no sistema: NF ${invoices.join(', ')}`
        return cells
      }),
    }, ...(arrived.length ? [{
      title: `${name} que já chegaram, sem entrada no sistema: ${plural(arrived.length, 'produto')}`, minor: true,
      note: `Registrados em NF do Acompanhamento de Notas Fiscais com a entrada pendente. O estoque é o do sistema e não inclui o que chegou. Trello lido em ${stamp(awaiting?.readAt, 'data não registrada')}.`,
      columns: arrivalColumns,
      rows: arrived.flatMap(r => arrivals(r).map(a => [r.code, a.code === r.code ? r.name : `${r.name}\nNa NF: ${a.code} ${a.name}`,
        quantity(r.stock, r.unit), a.invoice, a.supplier, quantity(a.quantity, a.unit), date(a.receivedOn)])),
    }] : [])]
  }
  const waiting = rows.filter(r => arrivals(r).length).length
  return {
    notes: [`Gerado por ${author}`, !awaiting ? 'As NFs sem entrada no sistema não entram neste arquivo: seu perfil não abre o Acompanhamento de Notas Fiscais.'
      : waiting ? `${plural(waiting, 'produto já chegou', 'produtos já chegaram')} em NF e ${waiting === 1 ? 'aguarda' : 'aguardam'} entrada no sistema: veja no fim de cada parte.`
        : 'Nenhum produto desta lista está em NF com entrada pendente no sistema.'],
    sections: [...part('Medicamentos', rows.filter(isMedication)), ...part('Materiais', rows.filter(r => !isMedication(r)))],
  }
}
