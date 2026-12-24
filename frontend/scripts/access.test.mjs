import test from 'node:test'
import assert from 'node:assert/strict'
import { changes, missing, toggleFeature, waiting } from '../src/features/access/access.ts'
import { modulesFor, opens, solicitationsTitle } from '../src/modules.ts'

const feature = (code, requires = null, needsComplete = false) => ({ feature: code, requires, needsComplete })
const features = [feature('StockView'), feature('StockEdit', 'StockView'), feature('PurchasingView', null, true),
  feature('PurchasingEdit', 'PurchasingView', true), feature('PurchasingApprove', 'PurchasingEdit', true)]
const directory = { features, stocks: [{ id: 1, active: true }, { id: 2, active: false }], types: [{ id: 7, active: true }] }
const user = (...codes) => ({ features: codes })

test('marcar uma alteração traz a consulta; desmarcar a consulta tira o que depende dela', () => {
  assert.deepEqual(toggleFeature(features, [], 'PurchasingApprove', true), ['PurchasingView', 'PurchasingEdit', 'PurchasingApprove'])
  assert.deepEqual(toggleFeature(features, ['StockView', 'PurchasingView', 'PurchasingEdit', 'PurchasingApprove'], 'PurchasingView', false), ['StockView'])
  assert.deepEqual(toggleFeature(features, ['StockView', 'StockEdit'], 'StockEdit', false), ['StockView'])
})

test('acesso completo conta também estoque e tipo desativados', () => {
  const part = { features: ['StockView', 'PurchasingView'], stocks: [1], types: [7] }
  assert.deepEqual(missing(directory, part), { stocks: 1, types: 0 })
  assert.deepEqual(waiting(directory, part).map(f => f.feature), ['PurchasingView'])
  assert.deepEqual(waiting(directory, { ...part, stocks: [1, 2] }), [])
})

test('histórico mostra o que foi liberado e o que foi retirado', () => {
  assert.deepEqual(changes(['a', 'b'], ['b', 'c']), { added: ['c'], removed: ['a'] })
  assert.deepEqual(changes(null, ['a']), { added: ['a'], removed: [] })
})

test('menu e links seguem as funcionalidades; sem nenhuma, resta Configurações', () => {
  assert.deepEqual(modulesFor(user()).map(m => m.path), ['/Configuracoes'])
  assert.deepEqual(modulesFor(null).map(m => m.path), ['/Configuracoes'])
  assert.deepEqual(modulesFor(user('SolicitationsView')).map(m => [m.name, m.href])[0], [solicitationsTitle, '/PedidoCompras?aba=sc'])
  for (const [codes, href, expected] of [
    [['StockView'], '/Estoque/Produto/01234', true], [['AnalysisView'], '/Estoque/Produto/01234', false],
    [['CriticalityView'], '/StockAnalysis?aba=xyz', true], [['CriticalityView'], '/StockAnalysis?aba=parados', false],
    [['CountsView'], '/Reposicao?aba=contagens', true], [['CountsView'], '/Reposicao?aba=avisos', false],
    [['SolicitationsView'], '/PedidoCompras?pedido=9', false], [['PurchasingView'], '/PedidoCompras?pedido=9', true],
    [[], '/Configuracoes', true], [[], '/Configuracoes?produto=01234', false], [['CatalogView'], '/Configuracoes?situacao=confirmar', true],
    [[], '#conteudo', true], [['InvoicesView'], '/NotasFiscais/Captura', false],
  ]) assert.equal(opens(user(...codes), href), expected, codes + ' ' + href)
})
