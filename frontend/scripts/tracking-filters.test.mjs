import test from 'node:test'
import assert from 'node:assert/strict'
import { readPendency, withPendency } from '../src/lib/trackingFilters.ts'

const read = (query) => readPendency(new URLSearchParams(query))

test('o filtro de pendência do endereço vira o indicador da API', () => {
  assert.equal(read('pendencia=pendentes'), 'open')
  assert.equal(read('pendencia=carta-de-correcao'), 'correction')
  assert.equal(read(''), null)
})

test('endereço editado à mão mostra a lista inteira', () => {
  assert.equal(read('pendencia=qualquer'), null)
  assert.equal(read('pendencia=toString'), null)
})

test('trocar o indicador preserva o resto do endereço, e limpar tira o filtro', () => {
  const start = new URLSearchParams('aba=analises&pendencia=vencidas')
  assert.equal(withPendency(start, 'correction').toString(), 'aba=analises&pendencia=carta-de-correcao')
  assert.equal(withPendency(start, 'all').toString(), 'aba=analises')
  assert.equal(withPendency(start, null).toString(), 'aba=analises')
  assert.equal(start.toString(), 'aba=analises&pendencia=vencidas')
})
