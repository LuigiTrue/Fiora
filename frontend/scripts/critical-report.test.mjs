import test from 'node:test'
import assert from 'node:assert/strict'
import { criticalColumns, criticalPdf, criticalRow } from '../src/features/home-dashboard/criticalReport.ts'

const product = (itemId, category, over = {}) => ({ itemId, code: String(itemId).padStart(6, '0'), name: `Produto de teste ${itemId}`, unit: 'UN', category,
  stock: 10, dailyAverage: 1, coverage: 10, ruptureOn: '2027-01-02', abc: 'A', xyz: 1, monthlyBasis: false, urgent: false, activePeriods: 8, periods: 13,
  lastConsumption: '2026-12-22', reason: 'Cobertura', minimum: null, minimumStock: null, kit: false, ...over })
const arrival = (itemId, invoice, over = {}) => ({ itemId, code: String(itemId).padStart(6, '0'), name: `Produto de teste ${itemId}`, unit: 'UN', invoice,
  supplier: 'Fornecedor de teste', quantity: 50, receivedOn: '2026-12-20', ...over })
const rows = [product(3, 'Material'), product(1, 'Antibiótico', { stock: 0, coverage: 0, urgent: true }), product(2, 'Material')]

test('o PDF separa os produtos por tipo, sem a coluna Categoria e na ordem da tela', () => {
  const { sections, notes } = criticalPdf(rows, { readAt: null, rows: [] })
  assert.deepEqual(sections.map(s => s.title), ['Antibiótico: 1 produto', 'Material: 2 produtos'])
  assert.deepEqual(sections[1].rows.map(r => r[0]), ['000003', '000002'])
  for (const s of sections) {
    assert.ok(!s.columns.some(c => c.header === 'Categoria'))
    for (const row of s.rows) assert.equal(row.length, s.columns.length)
  }
  assert.equal(sections[0].columns[2].header, 'Unidade')
  assert.equal(sections[0].rows[0][2], 'UN')
  assert.deepEqual(notes, ['Nenhum produto desta lista está em NF com entrada pendente no sistema.'])
  // O Excel continua com a categoria.
  assert.equal(criticalRow(rows[0])[criticalColumns.findIndex(c => c.header === 'Categoria')], 'Material')
})

test('quem chegou em NF sem entrada aparece marcado e na última tabela, com o estoque do sistema', () => {
  const awaiting = { readAt: '2026-12-23T11:30:00Z', rows: [arrival(1, '4521'), arrival(1, '4533', { code: '000101', name: 'Similar de teste', quantity: 20.5 }), arrival(9, '4533')] }
  const { sections, notes } = criticalPdf(rows, awaiting)
  assert.equal(sections[0].rows[0][1], 'Produto de teste 1\nJá chegou, sem entrada no sistema: NF 4521, 4533')
  assert.equal(sections[0].rows[0][3], 0)
  assert.equal(sections[1].rows[0][1], 'Produto de teste 3')
  const last = sections.at(-1)
  assert.equal(last.title, 'Já chegaram, sem entrada no sistema: 1 produto')
  assert.match(last.note, /não inclui o que chegou\. Trello lido em 23\/12\/2026, 08:30\./)
  assert.deepEqual(last.rows[0], ['000001', 'Produto de teste 1', '0 UN', '4521', 'Fornecedor de teste', '50 UN', '20/12/2026'])
  // Produto da família registrado com outro código, e o 9, que não está na lista, fica fora.
  assert.equal(last.rows[1][1], 'Produto de teste 1\nNa NF: 000101 Similar de teste')
  assert.equal(last.rows.length, 2)
  assert.deepEqual(notes, ['1 produto já chegou em NF e aguarda entrada no sistema: veja a última tabela.'])
})

test('sem acesso às notas, o PDF sai e diz o que não entrou', () => {
  const { sections, notes } = criticalPdf(rows, null)
  assert.equal(sections.length, 2)
  assert.match(notes[0], /seu perfil não abre o Acompanhamento de Notas Fiscais/)
})
