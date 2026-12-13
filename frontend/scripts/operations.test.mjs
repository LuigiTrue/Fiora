import assert from 'node:assert/strict'
import test from 'node:test'
import { accuracy, debtorGroups, outstanding, recordReturn, supplyGroup, supplyStatus } from '../src/features/operations/model.ts'

test('reposição exclui psicotrópicos mesmo com tipo reclassificado', () => {
  assert.equal(supplyGroup(6, true), null)
  assert.equal(supplyGroup(3, false), 'Medicamentos')
  assert.equal(supplyGroup(7, false), 'Materiais')
  assert.equal(supplyGroup(24, false), null)
})

test('abastecimento depende de saldo positivo, mínimo e consumo conhecido', () => {
  assert.equal(supplyStatus(0, 0, 0), 'Em ruptura')
  assert.equal(supplyStatus(4, 5, 0), 'Repor')
  assert.equal(supplyStatus(4, 3, 5), 'Repor')
  assert.equal(supplyStatus(5, 5, 5), 'Abastecido')
  assert.equal(supplyStatus(5, null, 5), 'Sem consumo informado')
})

test('acurácia distingue ausência de contagens, divergência e conformidade', () => {
  assert.equal(accuracy([]).percent, null)
  assert.deepEqual(accuracy([{ expected: 3, counted: 2 }, { expected: 0, counted: 0 }]), { errors: 1, percent: 50 })
})

test('devoluções parciais preservam o saldo e agrupam somente empréstimos pendentes', () => {
  const loan = { debtor: 'Unidade A', amount: 1.2, due: '2026-12-15', returns: [] }
  const partial = recordReturn(loan, 0.8, '2026-12-10')
  assert.equal(outstanding(partial), 0.4)
  assert.throws(() => recordReturn(partial, 0.401, '2026-12-10'))
  assert.throws(() => recordReturn(partial, 0, '2026-12-10'))
  const closed = recordReturn(partial, 0.4, '2026-12-11')
  assert.equal(outstanding(closed), 0)
  assert.deepEqual(debtorGroups([closed, partial, { ...loan, debtor: 'unidade a', due: '2026-12-14' }]),
    [{ name: 'Unidade A', count: 2, earliest: '2026-12-14' }])
})
