import assert from 'node:assert/strict'
import test from 'node:test'
import { quotationOptions, preview, quotationNumber } from '../src/features/capture/paymentTemplate.ts'

const result = {
  invoice: { fornecedor: 'BEE', numero: 2849, serie: 1, emissao: '2026-12-10', valorTotal: 155 },
  receipt: { status: 'sent', sandbox: true, signers: [{ link: 'privado' }] },
  key: 'chave-privada', name: 'BEE 2849',
}
const model = {
  id: 'modelo', name: 'PAGAMENTO - NF - FORNECEDOR - COTAÇÃO - VALIDADE', description: 'Departamento',
  tasks: ['NF assinada', 'Boleto', 'Cotação'].map((name, id) => ({ name, id, complete: true })),
}

test('preenche o modelo sem comprovar assinatura ou enviar dados privados', () => {
  const data = preview({ ...result, additionalInfo: 'Ref 0123456' }, model, ['2027-01-05'])
  assert.deepEqual(data.checkedIds, [])
  assert.equal(data.title, 'PAGAMENTO - NF 2849 - BEE - 0123456 - VALIDADE 05/01/2027')
  assert.match(data.description, /^Departamento/)
  assert.doesNotMatch(JSON.stringify(data), /privad[oa]/)
})

test('modelo do almoxarifado: cotação só com o número e vencimento com a data completa', () => {
  const real = { ...model, name: 'PREPARAÇAO PARA APROVAÇÃO DE PAGAMENTO - NF - FORNECEDOR - COTAÇÃO - VENCIMENTO 01/2027' }
  const data = preview({ ...result, additionalInfo: 'Ref 1698427' }, real, ['2027-01-02'])
  assert.equal(data.title, 'PREPARAÇAO PARA APROVAÇÃO DE PAGAMENTO - NF 2849 - BEE - 1698427 - VENCIMENTO 02/01/2027')
  const pending = preview({ ...result, additionalInfo: '' }, real, [])
  assert.equal(pending.title, 'PREPARAÇAO PARA APROVAÇÃO DE PAGAMENTO - NF 2849 - BEE - COTAÇÃO PENDENTE - VENCIMENTO PENDENTE')
})

test('não infere documentos pela cotação ou duplicatas do XML e não escolhe entre parcelas', () => {
  const draft = preview({ ...result, additionalInfo: 'COTAÇÃO Nº 242/2026' }, model, ['2027-01-05', '2027-02-05'])
  assert.deepEqual(draft.checkedIds, [])
  assert.equal(draft.due, '')
  assert.equal(draft.quotation, '')
  assert.equal(quotationNumber('Pedido 13'), '')
})

test('sete dígitos distintos, sem escolher entre vários candidatos', () => {
  assert.equal(quotationNumber('12345678 0012300, 0012300'), '0012300')
  assert.equal(quotationNumber('1234567 ou 1234568'), '')
  assert.deepEqual(quotationOptions('1234567 e 1234568, 1234567'), ['1234567','1234568'])
})
