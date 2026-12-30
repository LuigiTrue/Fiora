import assert from 'node:assert/strict'
import test from 'node:test'
import { cardDescription, cardTitle, dueDates, quotationNumber, quotationOf, quotationOptions, withSection } from '../src/features/capture/paymentTemplate.ts'

const result = {
  invoice: { fornecedor: 'BEE', numero: 2849, serie: 1, emissao: '2026-12-10', valorTotal: 155 },
  receipt: { status: 'sent', sandbox: true, signers: [{ link: 'privado' }] },
  key: 'chave-privada', name: 'BEE 2849', files: {},
}
const model = {
  id: 'modelo', name: 'PAGAMENTO - NF - FORNECEDOR - COTAÇÃO - VALIDADE', description: 'Departamento',
  tasks: ['NF assinada', 'Boleto', 'Cotação'].map((name, id) => ({ name, id, complete: true })),
}

// Os mesmos passos da etapa Cartão no Trello: a data só vem preenchida quando a nota tem uma parcela.
const draft = (info, template, days) => {
  const note = { ...result, additionalInfo: info, due: days }, dates = dueDates(note), quotation = quotationOf(note), due = dates.length === 1 ? dates[0] : ''
  return { quotation, due, title: cardTitle(template.name, note, quotation, due), description: cardDescription(note, template) }
}

test('preenche o modelo sem comprovar assinatura ou enviar dados privados', () => {
  const data = draft('Ref 0123456', model, ['2027-01-05'])
  assert.equal(data.title, 'PAGAMENTO - NF 2849 - BEE - 0123456 - VALIDADE 05/01/2027')
  assert.match(data.description, /^Departamento/)
  assert.doesNotMatch(JSON.stringify(data), /privad[oa]/)
})

test('modelo do almoxarifado: cotação só com o número e vencimento com a data completa', () => {
  const real = { ...model, name: 'PREPARAÇAO PARA APROVAÇÃO DE PAGAMENTO - NF - FORNECEDOR - COTAÇÃO - VENCIMENTO 01/2027' }
  const data = draft('Ref 1698427', real, ['2027-01-02'])
  assert.equal(data.title, 'PREPARAÇAO PARA APROVAÇÃO DE PAGAMENTO - NF 2849 - BEE - 1698427 - VENCIMENTO 02/01/2027')
  const pending = draft('', real, [])
  assert.equal(pending.title, 'PREPARAÇAO PARA APROVAÇÃO DE PAGAMENTO - NF 2849 - BEE - COTAÇÃO PENDENTE - VENCIMENTO PENDENTE')
})

test('não infere documentos pela cotação ou duplicatas do XML e não escolhe entre parcelas', () => {
  const pending = draft('COTAÇÃO Nº 242/2026', model, ['2027-01-05', '2027-02-05'])
  assert.equal(pending.due, '')
  assert.equal(pending.quotation, '')
  assert.equal(quotationNumber('Pedido 13'), '')
})

test('sete dígitos distintos, sem escolher entre vários candidatos', () => {
  assert.equal(quotationNumber('12345678 0012300, 0012300'), '0012300')
  assert.equal(quotationNumber('1234567 ou 1234568'), '')
  assert.deepEqual(quotationOptions('1234567 e 1234568, 1234567'), ['1234567','1234568'])
})

test('nota aberta por PDF: a descrição traz só o que foi lido, e a cotação digitada prevalece', () => {
  const read = { ...result, receipt: undefined, invoice: { fornecedor: 'BEE', numero: 2849, serie: 1 } }
  assert.equal(cardDescription(read, model), 'Departamento\nFornecedor: BEE\nNF-e 2849 · Série 1')
  assert.equal(quotationOf({ ...read, additionalInfo: 'Ref 1698427', quotationNumber: '7654321' }), '7654321')
  assert.equal(quotationOf({ ...read, additionalInfo: 'Ref 1698427', quotationNumber: '' }), '')
})

test('bloco da descrição é trocado no lugar e não passa do limite do cartão', () => {
  const marks = { start: '--- A ---', end: '--- /A ---' }
  const once = withSection('Texto', marks, 'um')
  assert.equal(once, 'Texto\n\n--- A ---\num\n--- /A ---')
  assert.equal(withSection(once, marks, 'dois'), once.replace('um', 'dois'))
  assert.equal(withSection(once, marks, null), 'Texto')
  assert.equal(withSection('x'.repeat(2990), marks, 'um'), null)
})
