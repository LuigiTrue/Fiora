import test from 'node:test'
import assert from 'node:assert/strict'
import { amount, countCompact, days, exact, money, moneyCompact, percent, plural, quantity, rate, stamp, unitPrice } from '../src/lib/format.ts'
import { unitInfo, unitLabel } from '../src/lib/units.ts'

const plain = text => text.replaceAll('\u00a0', ' ')

test('grafias diferentes da mesma unidade viram a mesma sigla', () => {
  for (const unit of ['COMPRIMIDO', 'COMPRIMI DO', 'COMPRIDO', 'comprimido ', 'Cpr.', 'COMPRIMDO']) assert.equal(unitLabel(unit), 'CP', unit)
  for (const unit of ['AMPOLA', 'AMP.', 'ampóla', 'AMPOLAA']) assert.equal(unitLabel(unit), 'AMP', unit)
  for (const unit of ['UNIDADE', 'UNID', 'UN.', 'UNIDAD']) assert.equal(unitLabel(unit), 'UN', unit)
  assert.equal(unitLabel('FRASCO-AMPOLA'), 'FA')
  assert.equal(unitLabel('F/A'), 'FA')
  assert.equal(unitLabel('mililitro'), 'ML')
  assert.equal(unitInfo('TUBO').name, 'Tubo ou bisnaga')
})

test('sigla curta e palavra parecida não são adivinhadas', () => {
  // Uma letra separa AMP de CAP: fora do mapa, a unidade fica como veio.
  for (const unit of ['AMX', 'CPS', 'COMPRESSA', 'MILIGRAMA', 'FRX', 'AMP-1S', 'CX C/100']) {
    assert.equal(unitInfo(unit), null, unit)
    assert.equal(unitLabel(unit), unit)
  }
  assert.equal(unitInfo(''), null)
  assert.equal(unitInfo(null), null)
})

test('quantidade é inteira, com exceção das frações que mudam a leitura', () => {
  assert.equal(quantity(1250, 'COMPRIMIDO'), '1.250 CP')
  assert.equal(quantity(12.4, 'AMPOLA'), '12 AMP')
  assert.equal(quantity(0.5, 'COMPRIMIDO'), '0,5 CP')
  assert.equal(quantity(0.01, 'CP'), '< 0,1 CP')
  assert.equal(quantity(2.5, 'LITRO'), '2,5 L')
  assert.equal(quantity(12.5, 'LITRO'), '13 L')
  assert.equal(quantity(0, 'CP'), '0 CP')
  assert.equal(quantity(null, 'CP'), 'Sem registro')
  assert.equal(quantity(3, 'AMX'), '3 AMX')
  assert.equal(amount(-0.01), '0')
  assert.equal(exact(1250.375, 'CP'), '1.250,375 CP')
  assert.equal(rate(0.01, 'CP'), '< 0,1 CP')
  assert.equal(rate(12.44, 'CP'), '12,4 CP')
})

test('dinheiro tem 2 casas; preço unitário muito baixo mostra até 4', () => {
  assert.equal(plain(money(1234.5)), 'R$ 1.234,50')
  assert.equal(plain(unitPrice(0.0375)), 'R$ 0,0375')
  assert.equal(plain(unitPrice(0.05)), 'R$ 0,05')
  assert.equal(plain(unitPrice(0.159)), 'R$ 0,16')
  assert.equal(plain(unitPrice(0)), 'R$ 0,00')
  assert.equal(unitPrice(null), 'Sem preço')
})

test('card abrevia a partir de 10 mil', () => {
  assert.equal(countCompact(9999), '9.999')
  assert.equal(countCompact(12440), '12,4 mil')
  assert.equal(countCompact(1234567), '1,2 mi')
  assert.equal(countCompact(999960), '1 mi')
  assert.equal(countCompact(-12440), '-12,4 mil')
  assert.equal(plain(moneyCompact(9999.99)), 'R$ 9.999,99')
  assert.equal(plain(moneyCompact(12440)), 'R$ 12,4 mil')
  assert.equal(plain(moneyCompact(2_500_000_000)), 'R$ 2,5 bi')
})

test('cobertura é truncada, percentual tem até 1 casa e o instante sai em Brasília', () => {
  assert.equal(days(14.6), '14 dias')
  assert.equal(days(400), '> 1 ano')
  assert.equal(percent(12.46), '12,5%')
  assert.equal(plural(1, 'produto'), '1 produto')
  assert.equal(plural(1250, 'produto'), '1.250 produtos')
  assert.match(stamp('2026-12-22T01:30:00Z'), /21\/12\/2026.*22:30/)
})
