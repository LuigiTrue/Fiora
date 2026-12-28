import test from 'node:test'
import assert from 'node:assert/strict'
import { keepScope, readScope, scopeKey, scopeMatcher, scopeTags, withScope } from '../src/lib/productScope.ts'
import { activeFilters, apiQuery, filterTrail, readFilters } from '../src/lib/stockFilters.ts'

// Grupo 10: espécies 1 e 2. Espécie 3 sem grupo.
const classes = {
  types: [{ id: 1, name: 'Medicamento' }, { id: 3, name: 'Material' }],
  species: [{ id: 1, name: 'Uso oral', groupId: 10 }, { id: 2, name: 'Injetável', groupId: 10 }, { id: 3, name: 'Antibiótico', groupId: null }],
  groups: [{ id: 10, name: 'Via' }],
  products: [
    { code: '00101', typeId: 1, species: [1, 3] }, { code: '00102', typeId: 1, species: [2] },
    { code: '00103', typeId: 3, species: [] }, { code: '00104', typeId: null, species: [2, 3] },
  ],
}
const found = (query) => classes.products.map((p) => p.code).filter(scopeMatcher(readScope(query), classes))

test('tipo e espécie se combinam: qualquer uma do grupo, uma de cada grupo', () => {
  assert.deepEqual(found('tipoProduto=1'), ['00101', '00102'])
  assert.deepEqual(found('especie=1&especie=2'), ['00101', '00102', '00104'])
  assert.deepEqual(found('especie=1&especie=2&especie=3'), ['00101', '00104'])
  assert.deepEqual(found('tipoProduto=1&especie=2'), ['00102'])
})

test('sem tipo e sem espécie incluem o produto fora do cadastro', () => {
  assert.deepEqual(found('tipoProduto=sem'), ['00104'])
  assert.deepEqual(found('especie=sem'), ['00103'])
  assert.equal(scopeMatcher(readScope('tipoProduto=sem'), classes)('99999'), true)
  assert.equal(scopeMatcher(readScope('tipoProduto=1'), classes)('99999'), false)
})

test('código da SC sem os zeros à esquerda acha o produto; o código exato vem primeiro', () => {
  assert.equal(scopeMatcher(readScope('tipoProduto=1'), classes)('101'), true)
  const twins = { ...classes, products: [{ code: '0101', typeId: 3, species: [] }, { code: '101', typeId: 1, species: [] }] }
  assert.equal(scopeMatcher(readScope('tipoProduto=3'), twins)('0101'), true)
  assert.equal(scopeMatcher(readScope('tipoProduto=1'), twins)('101'), true)
})

test('valor inválido sai do filtro; espécie que ninguém usa não esvazia a lista', () => {
  assert.deepEqual(readScope('tipoProduto=abc&especie=-1&especie=2&especie=2&tipo=3'), { type: '', species: ['2'] })
  assert.deepEqual(readScope('especie=2&especie=sem').species, ['sem'])
  assert.equal(found('especie=99').length, 4)
  assert.deepEqual(found('tipoProduto=99'), [])
})

test('trocar de aba mantém o filtro e sem filtro o endereço não muda', () => {
  assert.equal(keepScope('aba=x&tipoProduto=1&especie=2&busca=y', { aba: 'atencao' }).toString(), 'aba=atencao&tipoProduto=1&especie=2')
  assert.equal(withScope('/StockAnalysis?aba=criticos', 'especie=2'), '/StockAnalysis?aba=criticos&especie=2')
  assert.equal(withScope('/Home', 'aba=parados'), '/Home')
  assert.equal(scopeKey(readScope('aba=x')), '')
})

test('as etiquetas trazem o nome do cadastro', () => {
  assert.deepEqual(scopeTags(readScope('tipoProduto=3&especie=2&especie=9'), classes).map((t) => t.label), ['Material', 'Injetável', 'Espécie sem produto'])
  assert.deepEqual(scopeTags(readScope('tipoProduto=sem&especie=sem'), classes).map((t) => t.label), ['Sem tipo', 'Sem espécie'])
})

test('Itens em estoque manda o filtro geral para o servidor junto com os outros', () => {
  assert.equal(apiQuery('situacao=Critico&tipoProduto=1&especie=2&especie=3'), 'situacao=Critico&tipoProduto=1&especie=2&especie=3')
  assert.equal(apiQuery('tipoProduto=sem&especie=sem'), 'tipoProduto=sem&semEspecie=true')
  assert.equal(readFilters('tipoProduto=x&especie=abc').toString(), '')
  // O filtro antigo de grupo saiu: um endereço guardado com ele abre a lista sem esse filtro.
  assert.equal(apiQuery('grupo=3&situacao=Critico'), 'situacao=Critico')
  // A lista não repete a barra do alto; o caminho de navegação mostra um item só.
  assert.deepEqual(activeFilters('situacao=Critico&tipoProduto=1&especie=2').map((f) => f.key), ['situacao'])
  assert.deepEqual(filterTrail('situacao=Critico&tipoProduto=1&especie=2&especie=3'), ['Tipo e espécie', 'Críticos'])
})
