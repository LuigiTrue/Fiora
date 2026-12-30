import assert from 'node:assert/strict'
import test from 'node:test'
import { filterCards, linksText, pendingSigners, pendingText, readCardFilter, verifyAll, writeCardFilter } from '../src/lib/invoiceCards.ts'
import { rangeProblem } from '../src/lib/period.ts'

const signer = (name, signed, turn = false) => ({ id: name.toLowerCase(), name, role: 'Teste', signed, turn })
const paper = (kind, status, signers = []) => ({ kind, status, signers })
const card = (id, more) => ({ id, title: 'CARTÃO ' + id, number: id, supplier: 'FORNECEDOR ' + id, quote: null, total: 10, due: null, url: 'https://trello.exemplo.test/' + id, status: 'aguardando',
  documents: [paper('nota', 'semenvio'), paper('entrada', 'semenvio'), paper('cotacao', 'semenvio')], tasksDone: 0, tasks: 0, checkedAt: null, problems: [], ...more })
const cards = [
  card('1', { due: '2027-01-20', documents: [paper('nota', 'aguardando', [signer('Ana', true), signer('Beatriz', false, true), signer('Caio', false)]), paper('entrada', 'assinado', [signer('Ana', true)]), paper('cotacao', 'semenvio')] }),
  card('2', { due: '2027-01-05', supplier: 'JOSÉ E FILHOS', documents: [paper('nota', 'assinado', [signer('Beatriz', true)]), paper('entrada', 'assinado', [signer('Ana', true)]), paper('cotacao', 'aguardando', [signer('Beatriz', false, true)])] }),
  card('3', { status: 'verificar', problems: ['O cartão não tem o XML nem o PDF da nota.'] }),
  card('4', { due: '2027-01-08', status: 'assinado', documents: [paper('nota', 'assinado', [signer('Beatriz', true)])] }),
]
const ids = (filter) => filterCards(cards, { term: '', signer: '', status: '', from: '', to: '', ...filter }).map(c => c.id)

test('os filtros se combinam: pendência da Beatriz com vencimento até 10/01', () => {
  assert.deepEqual(ids({}), ['2', '4', '1', '3'])
  assert.deepEqual(ids({ signer: 'beatriz' }), ['2', '1'])
  assert.deepEqual(ids({ signer: 'beatriz', from: '2026-12-30', to: '2027-01-10' }), ['2'])
  // Quem assina depois da Beatriz também está pendente; quem já assinou não está.
  assert.deepEqual(ids({ signer: 'caio' }), ['1'])
  assert.deepEqual(ids({ signer: 'ana' }), [])
  // Sem vencimento, o cartão não entra em nenhum período.
  assert.deepEqual(ids({ from: '2026-01-01' }), ['2', '4', '1'])
  assert.deepEqual(ids({ status: 'assinado' }), ['4'])
  assert.deepEqual(ids({ term: 'jose' }), ['2'])
})

test('os filtros ficam no endereço e um valor inválido não esconde notas', () => {
  const params = writeCardFilter(new URLSearchParams('cartao=abc'), { signer: 'beatriz', from: '2026-12-30', to: '2027-01-10', status: '' })
  assert.equal(params.toString(), 'cartao=abc&signatario=beatriz&de=2026-12-30&ate=2027-01-10')
  assert.deepEqual(readCardFilter(params), { term: '', signer: 'beatriz', status: '', from: '2026-12-30', to: '2027-01-10' })
  assert.deepEqual(readCardFilter(new URLSearchParams('situacao=toString&de=2027-02-01&ate=2027-01-01')), { term: '', signer: '', status: '', from: '', to: '' })
  assert.equal(writeCardFilter(params, { signer: '', from: '', to: '' }).toString(), 'cartao=abc')
})

test('o período do vencimento aceita uma data só e recusa o invertido', () => {
  assert.equal(rangeProblem({ from: '', to: '2027-01-10' }), null)
  assert.equal(rangeProblem({ from: '2026-12-30', to: '' }), null)
  assert.equal(rangeProblem({ from: '2025-01-01', to: '2027-01-10' }), null)
  assert.match(rangeProblem({ from: '2027-01-11', to: '2027-01-10' }), /antes do início/)
  assert.match(rangeProblem({ from: '0027-01-11', to: '' }), /Confira a data/)
})

test('lista quem ainda assina, uma vez por cartão', () => {
  assert.deepEqual(pendingSigners(cards).map(s => [s.name, s.cards]), [['Beatriz', 2], ['Caio', 1]])
})

test('a linha diz o que falta em cada documento', () => {
  assert.equal(pendingText(cards[0]), 'NF: falta Beatriz e Caio')
  assert.equal(pendingText(cards[1], 'beatriz'), 'Falta em Cotação')
  assert.equal(pendingText(cards[2]), 'O cartão não tem o XML nem o PDF da nota.')
  assert.equal(pendingText(card('5', { status: 'enviar' })), 'Sem envio: NF, Entrada e Cotação')
  assert.equal(pendingText(cards[3]), '')
})

test('os links copiados saem divididos por signatário e, com filtro, em uma lista só', () => {
  const beatriz = { id: 'beatriz', name: 'Beatriz', documents: [{ title: 'NF 1', link: 'https://assina.ae/a' }, { title: 'NF 2', link: 'https://assina.ae/b' }] }
  const caio = { id: 'caio', name: 'Caio', documents: [{ title: 'NF 3', link: 'https://assina.ae/c' }] }
  assert.equal(linksText({ signers: [beatriz, caio], waiting: 0, missing: 0 }, true),
    'Beatriz:\n\nNF 1\nhttps://assina.ae/a\n\nNF 2\nhttps://assina.ae/b\n\n\nCaio:\n\nNF 3\nhttps://assina.ae/c')
  assert.equal(linksText({ signers: [beatriz], waiting: 0, missing: 0 }, false), 'NF 1\nhttps://assina.ae/a\n\nNF 2\nhttps://assina.ae/b')
})

test('a verificação segue em lotes, espera o limite e junta os avisos sem repetir', async () => {
  const limit = Object.assign(new Error('limite'), { status: 429 })
  const answers = [{ run: 'r', total: 3, remaining: 2, attached: 1, problems: ['a'] }, limit, { run: 'r', total: 3, remaining: 0, attached: 2, problems: ['a', 'b'], verifiedAt: 'agora' }]
  const asked = [], seen = [], waits = []
  const report = await verifyAll(async run => { asked.push(run); const next = answers.shift(); if (next instanceof Error) throw next; return next }, (done, total) => seen.push([done, total]), async s => { waits.push(s) })
  assert.deepEqual(asked, [undefined, 'r', 'r'])
  assert.deepEqual(seen, [[1, 3], [3, 3]])
  assert.deepEqual(waits, [15])
  assert.deepEqual(report, { total: 3, attached: 3, problems: ['a', 'b'], verifiedAt: 'agora' })
  await assert.rejects(verifyAll(async () => { throw Object.assign(new Error('fora'), { status: 503 }) }, () => {}, async () => {}), /fora/)
})
