import test from 'node:test'
import assert from 'node:assert/strict'
import { criticalColumns, criticalPdf, criticalRow } from '../src/features/home-dashboard/criticalReport.ts'

const product = (itemId, type, over = {}) => ({ itemId, code: String(itemId).padStart(6, '0'), name: `Produto de teste ${itemId}`, unit: 'UN', type,
  stock: 10, dailyAverage: 1, coverage: 10, ruptureOn: '2027-01-02', abc: 'A', xyz: 1, monthlyBasis: false, urgent: false, activePeriods: 8, periods: 13,
  lastConsumption: '2026-12-22', kind: 'Material', reason: 'Cobertura', minimum: null, minimumStock: null, kit: false, ...over })
const arrival = (itemId, invoice, over = {}) => ({ itemId, code: String(itemId).padStart(6, '0'), name: `Produto de teste ${itemId}`, unit: 'UN', invoice,
  supplier: 'Fornecedor de teste', quantity: 50, receivedOn: '2026-12-20', ...over })
const medication = { kind: 'Medication', stock: 0, coverage: 0, urgent: true }
const rows = [product(3, 'Material'), product(1, 'Medicamento', medication), product(2, null, { kind: null }), product(4, 'Soro', { kind: 'Solution' })]

test('o PDF tem só medicamentos e materiais, com quem gerou e sem a coluna Tipo', () => {
  const { sections, notes } = criticalPdf(rows, { readAt: null, rows: [] }, 'Pessoa de Teste')
  // Soro vai com os medicamentos; produto sem tipo, com os materiais. Dentro da parte, a ordem é a da tela.
  assert.deepEqual(sections.map(s => [s.title, s.rows.map(r => r[0])]), [
    ['MEDICAMENTOS: 2 produtos', ['000001', '000004']], ['MATERIAIS: 2 produtos', ['000003', '000002']]])
  for (const s of sections) {
    assert.ok(!s.columns.some(c => c.header === 'Tipo'))
    for (const row of s.rows) assert.equal(row.length, s.columns.length)
  }
  assert.equal(sections[0].columns[2].header, 'Unidade')
  assert.equal(sections[0].rows[0][2], 'UN')
  assert.deepEqual(notes, ['Gerado por Pessoa de Teste', 'Nenhum produto desta lista está em NF com entrada pendente no sistema.'])
  // O Excel continua com o tipo.
  assert.equal(criticalRow(rows[0])[criticalColumns.findIndex(c => c.header === 'Tipo')], 'Material')
  assert.equal(criticalRow(rows[2])[criticalColumns.findIndex(c => c.header === 'Tipo')], 'Sem tipo')
})

test('uma parte sem produto não aparece', () => {
  assert.deepEqual(criticalPdf([rows[0]], null, 'Pessoa de Teste').sections.map(s => s.title), ['MATERIAIS: 1 produto'])
})

test('quem chegou em NF sem entrada aparece marcado e no fim da sua parte, com o estoque do sistema', () => {
  const awaiting = { readAt: '2026-12-23T11:30:00Z', rows: [arrival(1, '4521'), arrival(1, '4533', { code: '000101', name: 'Similar de teste', quantity: 20.5 }), arrival(9, '4533')] }
  const { sections, notes } = criticalPdf(rows, awaiting, 'Pessoa de Teste')
  assert.deepEqual(sections.map(s => s.title), ['MEDICAMENTOS: 2 produtos', 'Medicamentos que já chegaram, sem entrada no sistema: 1 produto', 'MATERIAIS: 2 produtos'])
  assert.equal(sections[0].rows[0][1], 'Produto de teste 1\nJá chegou, sem entrada no sistema: NF 4521, 4533')
  assert.equal(sections[0].rows[0][3], 0)
  assert.equal(sections[2].rows[0][1], 'Produto de teste 3')
  const arrived = sections[1]
  assert.match(arrived.note, /não inclui o que chegou\. Trello lido em 23\/12\/2026, 08:30\./)
  assert.deepEqual(arrived.rows[0], ['000001', 'Produto de teste 1', '0 UN', '4521', 'Fornecedor de teste', '50 UN', '20/12/2026'])
  // Produto da família registrado com outro código, e o 9, que não está na lista, fica fora.
  assert.equal(arrived.rows[1][1], 'Produto de teste 1\nNa NF: 000101 Similar de teste')
  assert.equal(arrived.rows.length, 2)
  assert.equal(notes[1], '1 produto já chegou em NF e aguarda entrada no sistema: veja no fim de cada parte.')
})

test('sem acesso às notas, o PDF sai e diz o que não entrou', () => {
  const { sections, notes } = criticalPdf(rows, null, 'Pessoa de Teste')
  assert.equal(sections.length, 2)
  assert.match(notes[1], /seu perfil não abre o Acompanhamento de Notas Fiscais/)
})
