import test from 'node:test'
import assert from 'node:assert/strict'
import { addMonths, lastMonths, periodOf, periodProblem, writePeriod } from '../src/lib/period.ts'
import { matchesDelivery, readDeliveryFilters } from '../src/lib/deliveryFilters.ts'

test('período vai até 3 meses, com o último dia do mês curto', () => {
  assert.equal(addMonths('2026-05-31', -3), '2026-02-28')
  assert.equal(addMonths('2025-12-21', 3), '2026-03-21')
  assert.deepEqual(lastMonths('2026-01-31'), { from: '2025-10-31', to: '2026-01-31' })
  // A mesma conta da API: 28/02 a 31/05 cabe, 27/02 a 31/05 passa.
  assert.equal(periodProblem({ from: '2026-02-28', to: '2026-05-31' }), null)
  assert.equal(periodProblem({ from: '2026-02-27', to: '2026-05-31' }), 'O período vai até 3 meses.')
  assert.equal(periodProblem({ from: '2026-05-31', to: '2026-05-30' }), 'O fim vem antes do início.')
  for (const from of ['', '0002-05-01', 'ontem']) assert.equal(periodProblem({ from, to: '2026-05-31' }), 'Preencha as duas datas.')
})

test('endereço com período inválido volta para o padrão, que não fica escrito', () => {
  const today = '2026-01-31'
  assert.deepEqual(periodOf(new URLSearchParams('de=2025-01-01&ate=2026-01-31'), today), lastMonths(today))
  assert.deepEqual(periodOf(new URLSearchParams('de=2025-11-01&ate=2025-12-01'), today), { from: '2025-11-01', to: '2025-12-01' })
  const params = new URLSearchParams('aba=sc')
  writePeriod(params, { from: '2025-11-01', to: '2025-12-01' }, today)
  assert.equal(params.toString(), 'aba=sc&de=2025-11-01&ate=2025-12-01')
  writePeriod(params, lastMonths(today), today)
  assert.equal(params.toString(), 'aba=sc')
})

test('filtros de entrega se combinam e aceitam código com zeros à esquerda', () => {
  const row = { destination: 'CAF', description: 'SOLUÇÃO DE TESTE', code: '902', number: '7001', status: 'Pendente', missing: 10, expected: null, daysLate: 0 }
  const matches = query => matchesDelivery(row, readDeliveryFilters(new URLSearchParams(query)))
  for (const query of ['', 'destino=CAF', 'produto=solucao', 'produto=000902', 'sc=0700', 'situacao=Pendente&prazo=sem', 'situacao=inventada']) assert.ok(matches(query), query)
  for (const query of ['destino=Almoxarifado', 'produto=luva', 'sc=9', 'situacao=Recebido', 'prazo=atrasada', 'destino=CAF&sc=8']) assert.ok(!matches(query), query)
})
