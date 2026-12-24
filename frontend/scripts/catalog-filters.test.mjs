import test from 'node:test'
import assert from 'node:assert/strict'
import { catalogQuery, catalogTags, readCatalogFilters, similarTerm } from '../src/lib/catalogFilters.ts'

const read = (query) => readCatalogFilters(new URLSearchParams(query))

test('os filtros do endereço viram os nomes da API', () => {
  assert.equal(catalogQuery(read('busca=000123&situacao=confirmar&criticidade=Z&reposicao=demanda&estoque=reposicao')),
    'busca=000123&situacao=Review&criticidade=2&reposicao=OnDemand&estoque=reposicao')
  assert.equal(catalogQuery(read('especie=2&especie=6')), 'especie=2&especie=6')
  assert.equal(catalogQuery(read('especie=sem&criticidade=sem')), 'semEspecie=true&semCriticidade=true')
})

test('valor inválido, repetido ou contraditório sai do filtro', () => {
  assert.equal(read('tipo=abc&situacao=toString&criticidade=W&produto=000123&aba=x').toString(), '')
  assert.equal(read('especie=2&especie=2&especie=-1').toString(), 'especie=2')
  assert.equal(read('especie=2&especie=sem').toString(), 'especie=sem')
})

test('as etiquetas trazem o nome do cadastro', () => {
  const names = { types: [{ id: 1, name: 'Medicamento' }], species: [{ id: 2, name: 'Antibiótico' }], stocks: [{ code: '1055', name: 'CME' }] }
  assert.deepEqual(catalogTags(read('tipo=1&especie=2&especie=9&estoque=1055'), names).map((t) => t.label), ['Medicamento', 'Antibiótico', 'Espécie excluída', 'CME'])
})

test('nome igual ou parecido é acusado sem ligar para acento e caixa', () => {
  const terms = [{ name: 'Uso oral' }, { name: 'Antibiótico' }]
  assert.deepEqual(similarTerm('  antibiotico ', terms), { term: terms[1], same: true })
  assert.deepEqual(similarTerm('Oral', terms), { term: terms[0], same: false })
  assert.equal(similarTerm('Refrigerado', terms), undefined)
  assert.equal(similarTerm('an', terms), undefined)
})
