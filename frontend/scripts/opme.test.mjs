import assert from 'node:assert/strict'
import test from 'node:test'
import { documentName, folderId, isPatientFolder, kindOf, monthFolderName, monthOf, monthParam, originalName, patientFolderName, patientOf, yearOf } from '../src/features/opme/names.ts'
import { firstPending, originals, pending, rowsOf } from '../src/features/opme/rows.ts'
import { compareSlip } from '../src/features/opme/slips.ts'

test('reconhece o mês pelo número ou pelo nome, sem confundir com a pasta de um paciente', () => {
  for (const name of ['10 OUTUBRO', '10 - Outubro', 'OUTUBRO 2026', '10', '10-2026']) assert.equal(monthOf(name), 10, name)
  assert.equal(monthOf('03 MARÇO'), 3)
  assert.equal(monthOf('05 MARIA DE TESTE'), undefined)
  assert.equal(monthOf('2026'), undefined)
  assert.equal(yearOf('OPME 2026'), 2026)
  assert.equal(yearOf('20260'), undefined)
})

test('cria o mês no mesmo padrão das pastas que já existem', () => {
  assert.equal(monthFolderName(10), '10 OUTUBRO')
  assert.equal(monthFolderName(3, ['09 SETEMBRO']), '03 MARÇO')
  assert.equal(monthFolderName(10, ['3 - Março']), '10 - Outubro')
  assert.equal(monthFolderName(4, ['9 - Setembro']), '4 - Abril')
  assert.equal(monthFolderName(11, ['outubro 2026']), 'novembro 2026')
})

test('separa o dia do procedimento e numera pacientes repetidos', () => {
  assert.deepEqual(patientOf('05 PACIENTE DE TESTE'), { day: 5, patient: 'PACIENTE DE TESTE' })
  assert.deepEqual(patientOf('PACIENTE SEM DIA'), { day: undefined, patient: 'PACIENTE SEM DIA' })
  assert.equal(patientFolderName(5, 'Paciente de Teste'), '05 PACIENTE DE TESTE')
  assert.equal(patientFolderName(5, 'Paciente de Teste', ['05 paciente de teste', '05 PACIENTE DE TESTE 02']), '05 PACIENTE DE TESTE 03')
  assert.equal(patientFolderName(5, 'A/B: C?'), '05 A B C')
  assert.ok(!isPatientFolder('BOLETOS') && !isPatientFolder('Substituídos') && isPatientFolder('05 PACIENTE'))
})

test('classifica os documentos pelo nome do arquivo', () => {
  const kind = name => kindOf(name, 'PACIENTE DE TESTE')
  assert.equal(kind('13001.pdf'), 'nota')
  assert.equal(kind('FORNECEDOR 13001 - ENTRADA - ASSINADA 0123456789abcdef.pdf'), 'entrada')
  assert.equal(kind('FORNECEDOR 13001 - SAÍDA.pdf'), 'saida')
  assert.equal(kind('pv90001-1.pdf'), 'boleto')
  assert.equal(kind('Paciente de Teste.pdf'), 'checklist')
  assert.equal(kind('check-list.pdf'), 'checklist')
  assert.equal(kind('nota.xml'), undefined)
  assert.equal(documentName('boleto', 'Fornecedor', '13001', 'X'), 'FORNECEDOR 13001 - BOLETO.pdf')
  // A nota começa com "NF" e o número, antes e depois dos atestos, e continua reconhecida como nota.
  assert.equal(originalName('13001'), 'NF 13001.pdf')
  assert.equal(documentName('nota', 'Fornecedor Ltda', '13001', 'X'), 'NF 13001 - FORNECEDOR LTDA.pdf')
  for (const name of ['NF 13001.pdf', 'NF 13001 - FORNECEDOR LTDA.pdf', 'NF 13001 - FORNECEDOR LTDA - ASSINADA 0123456789abcdef.pdf']) assert.equal(kind(name), 'nota')
  assert.equal(documentName('checklist', 'Fornecedor', '13001', 'Paciente'), 'PACIENTE.pdf')
})

test('o endereço da pasta não traz o nome do paciente e ignora caixa e acento', () => {
  assert.match(folderId('05 PACIENTE DE TESTE'), /^[0-9a-z]{1,7}$/)
  assert.equal(folderId('05 JOÃO'), folderId('05 joao'))
  assert.notEqual(folderId('05 PACIENTE'), folderId('05 PACIENTE 02'))
  assert.deepEqual(monthParam('2026-10'), { year: 2026, month: 10 })
  assert.equal(monthParam('2026-13'), undefined)
})

const doc = (kind, more = {}) => ({ kind, name: kind + '.pdf', attached: false, sent: false, signed: 0, signers: 0, ...more })
const process = (more = {}) => ({ key: '1', number: '13001', supplier: 'FORNECEDOR', folder: '05 PACIENTE', documents: [], missing: ['nota', 'entrada', 'saida', 'checklist', 'boleto'], status: 'andamento', ...more })

test('junta as pastas do computador com os registros, sem perder registro de pasta movida', () => {
  const rows = rowsOf({ month: 10, folders: ['07 SEM REGISTRO', '05 PACIENTE'] }, [process(), process({ folder: '09 PASTA MOVIDA', status: 'aguardando' })])
  assert.deepEqual(rows.map(r => [r.folder, r.status, r.found]), [['05 PACIENTE', 'andamento', true], ['07 SEM REGISTRO', 'naoiniciado', true], ['09 PASTA MOVIDA', 'aguardando', false]])
  assert.equal(pending(rows[0]), 'Falta: nota fiscal, entrada, saída, checklist, boleto')
  assert.equal(pending({ status: 'aguardando', process: process({ documents: [doc('nota', { signed: 1, signers: 3 }), doc('entrada', { signers: 1 })] }) }), 'Assinaturas: nota 1 de 3 · entrada 0 de 1')
})

test('retoma na primeira etapa com pendência; sem boleto, valem os dados para pagamento', () => {
  assert.equal(firstPending(), 'nota')
  const files = ['nota', 'entrada', 'saida', 'checklist'].map(k => doc(k))
  assert.equal(firstPending(process({ documents: files })), 'documentos')
  assert.equal(firstPending(process({ documents: files, payment: 'Banco de teste' })), 'cartao')
  assert.equal(firstPending(process({ documents: files, payment: 'Banco de teste', card: { id: '1', url: 'x' }, missing: [] })), 'assinaturas')
})

test('não usa a nota já carimbada como original', () => {
  const files = ['13001.pdf', 'FORNECEDOR 13001.pdf', 'FORNECEDOR 13001 - ASSINADA 0123456789abcdef.pdf'].map(name => ({ name, kind: 'nota' }))
  assert.deepEqual(originals(files, process({ documents: [doc('nota', { name: 'FORNECEDOR 13001 - ASSINADA 0123456789abcdef.pdf' })] })).map(f => f.name), ['13001.pdf'])
  const current = ['NF 13001.pdf', 'NF 13001 - FORNECEDOR.pdf'].map(name => ({ name, kind: 'nota' }))
  assert.deepEqual(originals(current, process({ documents: [doc('nota', { name: 'NF 13001 - FORNECEDOR.pdf' })] })).map(f => f.name), ['NF 13001.pdf'])
})

test('compara o boleto com as parcelas da nota', () => {
  const invoice = { total: 300, parts: [{ due: '2026-11-10', amount: 100 }, { due: '2026-12-10', amount: 200 }] }
  assert.ok(compareSlip({ origin: 'PV', number: '9', amount: 200, due: '2026-12-10' }, invoice, '13001').ok)
  assert.ok(!compareSlip({ origin: 'PV', number: '9', amount: 200, due: '2026-12-11' }, invoice, '13001').ok)
  assert.ok(!compareSlip({ origin: 'PV', number: '9', amount: 300, due: '2026-12-10' }, invoice, '13001').ok)
  assert.ok(compareSlip({ origin: 'NF', number: '13001', amount: null }, invoice, '13001').ok)
})
