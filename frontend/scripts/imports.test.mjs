import test from 'node:test'
import assert from 'node:assert/strict'
import { brasiliaDay, fileProblem, monthStatus } from '../src/features/imports/model.ts'

test('valida formato, tamanho e limite de nome antes de enviar', () => {
  assert.equal(fileProblem('Consumo', { name: 'dia.CSV', size: 10 * 1024 * 1024 }), '')
  assert.ok(fileProblem('Financeiro', { name: 'a.csv', size: 0 }))
  assert.ok(fileProblem('Consumo', { name: 'a'.repeat(255) + '.csv', size: 5 }))
  // O espelho é aceito em CSV ou PDF.
  assert.equal(fileProblem('PDF', { name: 'saldo.csv', size: 2 }), '')
  assert.ok(fileProblem('PDF', { name: 'saldo.xlsx', size: 2 }))
  assert.ok(fileProblem('PDF', { name: 'saldo.pdf', size: 10 * 1024 * 1024 + 1 }))
})
test('a cobertura diária vence com a virada do dia de Brasília', () => {
  const rec = { kind: 0, status: 2, through: '2026-12-05' }
  assert.equal(brasiliaDay(new Date('2026-12-06T02:59:00Z')), '2026-12-05')
  assert.equal(monthStatus(rec, '2026-12', '2026-12-05'), 'Importado')
  assert.equal(monthStatus(rec, '2026-12', '2026-12-06'), 'Atualização pendente')
  assert.equal(monthStatus({ ...rec, kind: 1 }, '2026-12', '2026-12-06'), 'Importado')
  assert.equal(monthStatus(undefined, '2026-12', '2026-12-06'), 'Pendente')
  assert.equal(monthStatus({ ...rec, through: '2024-02-28' }, '2024-02', '2025-01-01'), 'Atualização pendente')
})
