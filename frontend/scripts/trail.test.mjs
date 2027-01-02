import test, { beforeEach } from 'node:test'
import assert from 'node:assert/strict'
import { clearTrail, maxStops, readTrail, rename, screenFor, visit, writeTrail } from '../src/lib/trail.ts'

const store = new Map()
globalThis.sessionStorage = { getItem: k => store.get(k) ?? null, setItem: (k, v) => store.set(k, v), removeItem: k => store.delete(k) }
beforeEach(() => store.clear())

const walk = (...hrefs) => hrefs.reduce((trail, href) => visit(trail, href), [{ href: '/Home' }])
const hrefs = trail => trail.map(stop => stop.href)

test('cada tela nova entra no fim, com o endereço completo', () => {
  assert.deepEqual(hrefs(walk('/Estoque/Itens', '/Estoque/Produto/000123', '/Configuracoes?produto=000123')),
    ['/Home', '/Estoque/Itens', '/Estoque/Produto/000123', '/Configuracoes?produto=000123'])
})

test('aba e filtro atualizam a parada, sem criar outra', () => {
  assert.deepEqual(hrefs(walk('/Estoque/Itens', '/Estoque/Itens?situacao=Critico', '/Estoque/Itens?situacao=Critico&pagina=2')), ['/Home', '/Estoque/Itens?situacao=Critico&pagina=2'])
  assert.deepEqual(hrefs(walk('/StockAnalysis/CurvaABC', '/StockAnalysis?aba=xyz')), ['/Home', '/StockAnalysis?aba=xyz'])
})

test('voltar a uma tela do caminho tira as que vieram depois e guarda o endereço de agora', () => {
  const trail = walk('/Estoque/Itens?situacao=Critico', '/Estoque/Produto/000123', '/Configuracoes')
  assert.deepEqual(hrefs(visit(trail, '/Estoque/Itens?situacao=Critico')), ['/Home', '/Estoque/Itens?situacao=Critico'])
  assert.deepEqual(hrefs(visit(trail, '/Estoque/Itens')), ['/Home', '/Estoque/Itens'])
  assert.deepEqual(hrefs(visit(trail, '/Home?aba=parados')), ['/Home?aba=parados'])
  assert.equal(visit(trail, '/Configuracoes'), trail)
})

test('pedido, produto, cartão e mês são telas próprias', () => {
  assert.deepEqual(hrefs(walk('/PedidoCompras?aba=aprovados', '/PedidoCompras?pedido=a', '/PedidoCompras?pedido=b')),
    ['/Home', '/PedidoCompras?aba=aprovados', '/PedidoCompras?pedido=a', '/PedidoCompras?pedido=b'])
  assert.notEqual(screenFor('/Estoque/Produto/0123').key, screenFor('/Estoque/Produto/123').key)
  assert.equal(screenFor('/PedidoCompras?novo=1').name, 'Novo pedido')
  assert.equal(screenFor('/NotasFiscais/Acompanhamento?cartao=c1').name, 'Nota fiscal')
  assert.equal(screenFor('/NotasFiscais/OPME?mes=2026-10').name, 'Outubro de 2026')
  assert.equal(screenFor('/NotasFiscais/OPME?mes=2026-13').name, 'Notas Fiscais de OPME')
  assert.equal(screenFor('/NotasFiscais/OPME?mes=2026-10&pasta=x1').name, 'Processo do paciente')
})

test('o limite tira a mais antiga e mantém o Início', () => {
  const trail = walk('/Estoque/Itens', '/StockAnalysis', '/PedidoCompras', '/PedidoCompras/Entregas', '/Reposicao', '/Configuracoes')
  assert.equal(trail.length, maxStops)
  assert.deepEqual(hrefs(trail), ['/Home', '/StockAnalysis', '/PedidoCompras', '/PedidoCompras/Entregas', '/Reposicao', '/Configuracoes'])
})

test('de produto em produto, a lista de origem continua no caminho', () => {
  const trail = walk('/Estoque/Itens?abc=A', ...[1, 2, 3, 4, 5, 6, 7].map(n => '/Estoque/Produto/00' + n))
  assert.deepEqual(hrefs(trail), ['/Home', '/Estoque/Itens?abc=A', ...[4, 5, 6, 7].map(n => '/Estoque/Produto/00' + n)])
})

test('redirecionamento ocupa o lugar da tela anterior', () => {
  const trail = walk('/PedidoCompras', '/PedidoCompras?novo=1')
  assert.deepEqual(hrefs(visit(trail, '/PedidoCompras?pedido=a', true)), ['/Home', '/PedidoCompras', '/PedidoCompras?pedido=a'])
  assert.deepEqual(hrefs(visit([{ href: '/Home' }], '/Estoque/Itens', true)), ['/Home', '/Estoque/Itens'])
})

test('página inexistente aparece, mas não fica no caminho', () => {
  const lost = walk('/Estoque/Itens', '/nada')
  assert.deepEqual(hrefs(lost), ['/Home', '/Estoque/Itens', '/nada'])
  assert.deepEqual(hrefs(visit(lost, '/Reposicao')), ['/Home', '/Estoque/Itens', '/Reposicao'])
})

test('link aberto sem caminho guardado começa pelas telas de cima', () => {
  assert.deepEqual(hrefs(visit([], '/Home')), ['/Home'])
  assert.deepEqual(hrefs(visit([], '/Estoque/Produto/000123')), ['/Home', '/Estoque/Itens', '/Estoque/Produto/000123'])
  assert.deepEqual(hrefs(visit([], '/NotasFiscais/OPME?mes=2026-10&pasta=x1')),
    ['/Home', '/NotasFiscais/OPME?ano=2026', '/NotasFiscais/OPME?mes=2026-10', '/NotasFiscais/OPME?mes=2026-10&pasta=x1'])
  // O ?voltar= diz de onde o link saiu, mesmo um dentro do outro.
  const list = '/Estoque/Itens?situacao=Critico', sheet = '/Estoque/Produto/000123?voltar=' + encodeURIComponent(list)
  const settings = '/Configuracoes?produto=000123&voltar=' + encodeURIComponent(sheet)
  assert.deepEqual(hrefs(visit([], settings)), ['/Home', list, sheet, settings])
  assert.deepEqual(hrefs(visit([], '/Configuracoes?voltar=' + encodeURIComponent('//fora.test/x'))).length, 2)
})

test('a tela dá o nome da própria parada', () => {
  const trail = rename(walk('/Estoque/Itens', '/Estoque/Produto/000123'), '/Estoque/Produto/000123?aba=compras', 'Ampola de teste')
  assert.equal(trail[2].name, 'Ampola de teste')
  assert.equal(rename(trail, '/Estoque/Produto/000123', 'Ampola de teste'), trail)
  assert.equal(rename(trail, '/Reposicao', 'Nada'), trail)
  // O nome continua quando a aba muda.
  assert.deepEqual(visit(trail, '/Estoque/Produto/000123?aba=consumo')[2], { href: '/Estoque/Produto/000123?aba=consumo', name: 'Ampola de teste' })
})

test('o caminho guardado é da pessoa e só aceita telas do Fiora', () => {
  const trail = walk('/Estoque/Itens')
  writeTrail('ana', trail)
  assert.deepEqual(readTrail('ana'), trail)
  assert.deepEqual(readTrail('bia'), [])
  writeTrail('ana', [{ href: '/Home' }, { href: '//fora.test' }, { href: 'https://fora.test' }, { href: '/nada' }, { href: '/Reposicao', name: 3 }, null, { href: '/Reposicao' }])
  assert.deepEqual(readTrail('ana'), [{ href: '/Home' }, { href: '/Reposicao' }])
  store.set('fiora:caminho', '{quebrado')
  assert.deepEqual(readTrail('ana'), [])
  writeTrail('ana', trail)
  clearTrail()
  assert.deepEqual(readTrail('ana'), [])
})
