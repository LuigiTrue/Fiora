import { test, expect } from '@playwright/test'
import { zipSync } from 'fflate'
import { mockServices } from './fixtures.mjs'
import { invoiceOf, keyOf, mockOpme, opmeApi, pdf, tree } from './opme-fixtures.mjs'

// Com OPME_SHOTS=<pasta>, guarda capturas para inspeção. Sem ela, só confere o comportamento.
const shot = (page, name) => process.env.OPME_SHOTS ? page.screenshot({ path: process.env.OPME_SHOTS + '/' + name + '.png', fullPage: true }) : undefined
const month = '/NotasFiscais/OPME?mes=2026-10'
const one = '05 PACIENTE UM DE TESTE', two = '07 PACIENTE DOIS DE TESTE'
const invoices = { '13001.pdf': invoiceOf(13001, 'PACIENTE UM DE TESTE', '2026-10-05'), '13002.pdf': invoiceOf(13002, 'PACIENTE DOIS DE TESTE', '2026-10-07', 2500) }
const box = { page: 1, pageWidth: 595, pageHeight: 842, x: 200, y: 640, width: 200, height: 60 }
const saved = (number, folder, patient, more = {}) => ({ key: keyOf(number), number: String(number), series: '1', cnpj: '11222333000181', supplier: 'FORNECEDOR DE TESTE', patient, folder, year: 2026, month: 10,
  surgery: '2026-10-05', issued: '2026-10-20', total: 1500, due: '2026-11-20', payment: null, entryBox: box, card: null, documents: [], updated: '2026-10-28T15:00:00Z', ...more })
const doc = (kind, name, more = {}) => ({ kind, name, attached: false, sent: false, signed: 0, signers: 0, ...more })

let errors
test.beforeEach(async ({ page }) => {
  errors = []
  page.on('pageerror', (e) => errors.push(e.message))
  page.on('console', (m) => { if (m.type() === 'error' && !/status of (404|502)/.test(m.text())) errors.push(m.text()) })
  await page.clock.setFixedTime(new Date('2026-10-28T15:00:00Z'))
  await mockServices(page)
})
test.afterEach(() => expect(errors).toEqual([]))

test('OPME: sem pasta configurada, a tela pede a pasta e abre os meses', async ({ page }) => {
  await mockOpme(page, opmeApi({ invoices }))
  await page.goto('/NotasFiscais/OPME')
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Notas Fiscais de OPME')
  await expect(page.getByRole('button', { name: 'Selecionar pasta' })).toBeVisible()
  await shot(page, 'sem-pasta')
  await page.getByRole('button', { name: 'Selecionar pasta' }).click()
  await expect(page.getByRole('list', { name: 'Meses de 2026' }).getByRole('link')).toHaveCount(1)
  await expect(page.getByRole('link', { name: /Outubro/ })).toContainText('Nenhuma pasta')
})

for (const width of [1440, 390]) {
  test(`OPME: abre pelo botão Notas fiscais do menu lateral em ${width}`, async ({ page }) => {
    await page.setViewportSize({ width, height: 900 })
    await mockOpme(page, opmeApi({ invoices }))
    await page.goto('/Home')
    if (width === 390) await page.getByRole('button', { name: 'Abrir menu' }).click()
    const menu = page.locator('.app-sidebar'), button = menu.getByRole('button', { name: 'Notas fiscais', exact: true })
    await button.click()
    await expect(menu.locator('.nav-child')).toHaveText(['Acompanhamento de Notas Fiscais', 'Captura de Notas Fiscais', 'Notas Fiscais de OPME'])
    await menu.getByRole('link', { name: 'Notas Fiscais de OPME' }).press('Enter')
    await expect(page).toHaveURL(/NotasFiscais\/OPME$/)
    await expect(page.getByRole('heading', { level: 1 })).toHaveText('Notas Fiscais de OPME')
    // Na tela aberta, o botão fica marcado e a lista mostra onde a pessoa está.
    if (width === 390) await page.getByRole('button', { name: 'Abrir menu' }).click()
    await expect(button).toHaveClass(/is-active/)
    await expect(menu.getByRole('link', { name: 'Notas Fiscais de OPME' })).toHaveAttribute('aria-current', 'page')
    await shot(page, 'menu-' + width)
  })
}

test('OPME: os ZIPs do e-mail viram pastas do mês, com boleto e checklists', async ({ page }) => {
  const api = opmeApi({ invoices, slips: { 'pv900-1.pdf': { document: 'PV900-1', origin: 'PV', number: '900', amount: 1500, due: '2026-11-20' }, 'pv901-1.pdf': { document: 'PV901-1', origin: 'PV', number: '901', amount: 77, due: '2026-11-20' } } })
  await mockOpme(page, api, { 'OPME/2026/09 SETEMBRO/01 OUTRO PACIENTE/12000.pdf': await pdf(['NF DE TESTE']) })
  await page.goto('/NotasFiscais/OPME')
  await page.getByRole('link', { name: 'Novo processo' }).click()
  const pick = async (name, files) => { const wait = page.waitForEvent('filechooser'); await page.getByRole('button', { name: 'Escolher arquivos · ' + name }).click(); await (await wait).setFiles(files) }
  const zip = (entries) => Buffer.from(zipSync(Object.fromEntries(entries.map(([k, v]) => [k, new Uint8Array(v)]))))
  const file = await pdf(['DOCUMENTO DE TESTE'])
  await pick('Notas fiscais', { name: 'notas.zip', mimeType: 'application/zip', buffer: zip([['13001.pdf', file], ['13002.pdf', file]]) })
  await pick('Boletos', { name: 'boletos.zip', mimeType: 'application/zip', buffer: zip([['pv900-1.pdf', file], ['pv901-1.pdf', file]]) })
  await pick('Checklists digitalizados', { name: 'CHECKLISTS.pdf', mimeType: 'application/pdf', buffer: await pdf(['CHECKLIST'], 4) })
  await page.getByRole('button', { name: 'Ler arquivos' }).click()
  await expect(page.getByRole('list', { name: 'Pastas a criar' }).getByRole('listitem')).toHaveCount(2)
  await shot(page, 'novo-processo')
  await page.getByRole('button', { name: 'Criar 2 pastas' }).click()
  await expect(page.getByText('2 pastas criadas')).toBeVisible()
  expect(await tree(page, 'OPME/2026/10 OUTUBRO')).toEqual([one + '/NF 13001.pdf', one + '/FORNECEDOR DE TESTE LTDA 13001 - BOLETO.pdf', two + '/NF 13002.pdf', 'BOLETOS/pv901-1.pdf', 'CHECKLISTS.pdf'].sort())
  // Repetir não duplica pasta.
  await page.getByRole('button', { name: 'Criar 2 pastas' }).click()
  await expect(page.getByText('2 pastas já existiam e foram completadas')).toBeVisible()
  await page.getByRole('link', { name: 'Ver pastas do mês' }).click()
  const rows = page.getByRole('list', { name: 'Pastas de Outubro de 2026' }).getByRole('link')
  await expect(rows).toHaveCount(2)
  await expect(rows.first()).toContainText('Não iniciado')
  // Só código no endereço: nome de paciente não vai para o histórico do navegador.
  await rows.first().click()
  await expect(page).toHaveURL(/pasta=[0-9a-z]+$/)
})

test('OPME: do PDF da nota às assinaturas', async ({ page }) => {
  test.setTimeout(50000)
  const api = opmeApi({ invoices, reports: { 'entrada 13001.pdf': { kind: 'entrada', matches: true, evidence: ['NF 13001', 'fornecedor'], number: '555', supplier: 'FORNECEDOR DE TESTE', total: '1.500,00', placement: box },
    'saida outra nota.pdf': { kind: 'saida', matches: false, evidence: ['Nome do paciente', 'Atendimento'], number: '13700', warning: 'As observações citam a NF 13700.' },
    'saida.pdf': { kind: 'saida', matches: true, evidence: ['NF nas observações', 'Nome do paciente'], number: '13001' } } })
  const sheet = await pdf(['CHECKLIST DE TESTE PAGINA'], 4), any = await pdf(['DOCUMENTO DE TESTE'])
  await mockOpme(page, api, { ['OPME/2026/10 OUTUBRO/' + one + '/13001.pdf']: await pdf(['NOTA FISCAL DE TESTE 13001']), 'OPME/2026/10 OUTUBRO/CHECKLISTS.pdf': sheet,
    'RELATORIOS/entrada 13001.pdf': any, 'RELATORIOS/saida.pdf': any, 'RELATORIOS/saida outra nota.pdf': any })
  await page.goto(month)
  await page.getByRole('link', { name: /PACIENTE UM/ }).click()
  await expect(page.getByRole('tab', { name: '1. Nota fiscal' })).toHaveAttribute('aria-selected', 'true')
  await shot(page, 'etapa-1')
  await page.getByRole('button', { name: 'Posicionar atestos' }).click()
  await expect(page.getByRole('dialog')).toBeVisible()
  await page.waitForTimeout(400)
  await shot(page, 'etapa-1-atestos')
  await page.getByRole('dialog').getByRole('button', { name: /Confirmar|Gerar|Salvar/ }).last().click()
  await expect(page.getByText('Pronta para assinatura')).toBeVisible({ timeout: 30000 })
  await page.getByRole('button', { name: 'Ir para documentos' }).click()

  const entrada = page.getByRole('region', { name: /Entrada/ }), saida = page.getByRole('region', { name: /Saída/ }), checklist = page.getByRole('region', { name: /Checklist/ }), boleto = page.getByRole('region', { name: /Boleto/ })
  await expect(entrada.getByText(/Confere com o processo/)).toBeVisible()
  await expect(saida.getByText(/Confere com o processo: NF nas observações/)).toBeVisible()
  await expect(saida.getByText('saida.pdf', { exact: true }).first()).toBeVisible()
  await shot(page, 'etapa-2')
  await entrada.getByRole('button', { name: 'Salvar entrada' }).click()
  await expect(entrada.getByText('Na pasta', { exact: true })).toBeVisible()
  await saida.getByRole('button', { name: 'Salvar saída' }).click()
  await expect(saida.getByText('Na pasta', { exact: true })).toBeVisible()

  await checklist.getByRole('button', { name: 'Ver páginas de CHECKLISTS.pdf' }).click()
  const where = checklist.getByRole('status').filter({ hasText: /^Página/ }), go = checklist.getByRole('textbox', { name: 'Ir para a página' })
  await expect(where).toHaveText('Página 1 de 4')
  await expect(checklist.getByRole('button', { name: 'Salvar checklist' })).toBeDisabled()
  // Digitar o número leva direto à página; um número que não existe avisa e não sai do lugar.
  await go.fill('4')
  await go.press('Enter')
  await expect(where).toHaveText('Página 4 de 4')
  await go.fill('9')
  await expect(checklist.getByRole('alert')).toHaveText('Digite de 1 a 4')
  await go.press('Escape')
  await expect(go).toHaveValue('4')
  // Página errada: dá para retirar pelo botão da página ou pela lista das selecionadas.
  await checklist.getByRole('button', { name: 'Selecionar página 4' }).click()
  await expect(where).toHaveText('Página 4 de 4 · selecionada')
  await checklist.getByRole('button', { name: 'Retirar página 4', exact: true }).click()
  await expect(checklist.getByText('Nenhuma página selecionada')).toBeVisible()
  await checklist.getByRole('button', { name: 'Selecionar página 4' }).click()
  await go.fill('2')
  await go.blur()
  await expect(where).toHaveText('Página 2 de 4')
  await checklist.getByRole('button', { name: 'Selecionar página 2' }).click()
  await checklist.getByRole('group', { name: 'Páginas do checklist' }).focus()
  await page.keyboard.press('ArrowRight')
  await page.keyboard.press('Enter')
  await expect(checklist.getByText('3 páginas selecionadas')).toBeVisible()
  await shot(page, 'etapa-2-selecao')
  await checklist.getByRole('button', { name: 'Retirar página 4 da seleção' }).click()
  await expect(checklist.getByText('2 páginas selecionadas')).toBeVisible()
  await expect(checklist.getByRole('list', { name: 'Páginas selecionadas' }).getByRole('listitem')).toHaveCount(2)
  await shot(page, 'etapa-2-checklist')
  await checklist.getByRole('button', { name: 'Salvar checklist' }).click()
  await expect(checklist.getByText('Na pasta', { exact: true })).toBeVisible()
  expect(await tree(page, 'OPME/2026/10 OUTUBRO/' + one)).toEqual(['13001.pdf', 'FORNECEDOR DE TESTE LTDA 13001 - ENTRADA.pdf', 'FORNECEDOR DE TESTE LTDA 13001 - SAIDA.pdf', 'NF 13001 - FORNECEDOR DE TESTE LTDA.pdf', 'PACIENTE UM DE TESTE.pdf'])

  await boleto.getByRole('radio', { name: 'Sem boleto' }).check()
  await boleto.getByLabel('Dados para pagamento').fill('Banco de teste\nAgência 0000 Conta 00000-0')
  await shot(page, 'etapa-2-pagamento')
  await boleto.getByRole('button', { name: 'Salvar dados' }).click()
  await expect(boleto.getByText('Os dados para pagamento vão na descrição do cartão.')).toBeVisible()
  await expect.poll(() => api.state.suppliers.length).toBe(1)
  await page.getByRole('button', { name: 'Ir para o cartão' }).click()

  await expect(page.getByLabel('Título do cartão')).toHaveValue(/OPME - NF 13001 - FORNECEDOR DE TESTE LTDA - VENCIMENTO 20\/11\/2026/)
  await shot(page, 'etapa-3')
  await page.getByRole('button', { name: 'Criar cartão' }).click()
  await expect(page.getByText('Todos os documentos estão no cartão.')).toBeVisible()
  await page.getByRole('button', { name: 'Ir para assinaturas' }).click()

  await page.getByRole('button', { name: 'Enviar nota' }).click()
  const dialog = page.getByRole('dialog')
  await expect(dialog).toBeVisible()
  await page.waitForTimeout(500)
  await shot(page, 'etapa-4-envio')
  await dialog.getByRole('button', { name: 'Enviar para assinatura' }).click()
  await dialog.getByRole('button', { name: 'Fechar', exact: true }).last().click()
  await page.getByRole('button', { name: 'Enviar entrada' }).click()
  await expect(page.getByRole('region', { name: /Entrada no sistema/ }).getByText('0 de 1 assinatura')).toBeVisible()
  await expect(page.getByText('Aguardando assinaturas')).toBeVisible()
  await shot(page, 'etapa-4')
  await page.getByRole('button', { name: 'Sincronizar assinaturas' }).click()
  await expect(page.getByText(/2 anexos atualizados no cartão. Processo finalizado/)).toBeVisible()
  await shot(page, 'finalizado')
  // O cartão recebeu os dados para pagamento, sem a chave de acesso no texto.
  const card = api.state.calls.find((c) => c.path === '/api/opme/cartao').input
  expect(card).toMatchObject({ listId: 'l1', templateId: 'm1', due: '2026-11-20', taskIds: ['t0', 't1', 't2'] })
  expect(card.title + card.description).not.toContain(keyOf(13001))
  expect(api.state.records.get(keyOf(13001)).payment).toContain('Banco de teste')
})

test('OPME: registro anterior avisa e pergunta se deseja continuar', async ({ page }) => {
  const api = opmeApi({ invoices, existing: ['Esta nota já teve um cartão criado pela Captura.'], card: 'encontrado' })
  await mockOpme(page, api, { ['OPME/2026/10 OUTUBRO/' + one + '/13001.pdf']: await pdf(['NOTA']) })
  await page.goto(month)
  await page.getByRole('link', { name: /PACIENTE UM/ }).click()
  await expect(page.getByText('Já há um registro desta nota. Deseja continuar?')).toBeVisible()
  await shot(page, 'alerta-registro')
  await page.getByRole('button', { name: 'Continuar processo' }).click()
  await page.getByRole('tab', { name: '3. Cartão no Trello' }).click()
  await expect(page.getByText('Já existe um cartão desta nota. Deseja continuar?')).toBeVisible()
  await shot(page, 'alerta-cartao')
  await page.getByRole('button', { name: 'Usar este cartão' }).click()
  await expect(page.getByText('Cartão criado')).toBeVisible()
  expect(api.state.calls.find((c) => c.path === '/api/opme/cartao').input.useCard).toBe('c0')
})

test('OPME: nota refeita ganha o nome com NF e o quadro sem o modelo do OPME avisa', async ({ page }) => {
  // Processo começado antes do prefixo "NF": o registro e a pasta têm o nome antigo.
  const old = 'FORNECEDOR DE TESTE 13001.pdf'
  const api = opmeApi({ invoices, noModel: true, saved: [saved(13001, one, 'PACIENTE UM DE TESTE', { documents: [doc('nota', old)] })] })
  await mockOpme(page, api, { ['OPME/2026/10 OUTUBRO/' + one + '/13001.pdf']: await pdf(['NOTA ORIGINAL']), ['OPME/2026/10 OUTUBRO/' + one + '/' + old]: await pdf(['NOTA COM ATESTOS']) })
  await page.goto(month)
  await page.getByRole('link', { name: /PACIENTE UM/ }).click()
  await page.getByRole('tab', { name: '3. Cartão no Trello' }).click()
  await expect(page.getByText('Modelo do OPME não encontrado')).toBeVisible()
  await expect(page.getByLabel('Modelo do cartão')).toHaveValue('m2')
  await shot(page, 'sem-modelo')
  await page.getByRole('tab', { name: '1. Nota fiscal' }).click()
  await page.getByRole('button', { name: /atestos/i }).first().click()
  await page.getByRole('dialog').getByRole('button', { name: /Confirmar|Gerar|Salvar/ }).last().click()
  await expect.poll(() => tree(page, 'OPME/2026/10 OUTUBRO/' + one), { timeout: 30000 })
    .toEqual(['13001.pdf', 'NF 13001 - FORNECEDOR DE TESTE.pdf', 'Substituídos/' + old])
  await expect(page.getByText('Pronta para assinatura')).toBeVisible()
})

test('OPME: a etapa 1 reenvia a nota depois do aviso e troca a versão no cartão', async ({ page }) => {
  test.setTimeout(50000)
  const folder = 'OPME/2026/10 OUTUBRO/' + one, base = 'NF 13001 - FORNECEDOR DE TESTE', signedName = base + ' - ASSINADA 0123456789abcdef.pdf'
  const api = opmeApi({ invoices, saved: [saved(13001, one, 'PACIENTE UM DE TESTE', { documents: [doc('nota', signedName, { attached: true, signed: 1, signers: 3 })], card: { id: 'c1', url: 'https://trello.exemplo.test/c1' } })] })
  const receipt = (id) => ({ title: 'NF', sandbox: true, status: 'sent', sentAt: '2026-10-28T15:00:00Z', documentId: id, documentUrl: null,
    signers: ['RECEBIMENTO', 'ATESTO_1', 'ATESTO_2'].map((field) => ({ person: { field, name: 'Pessoa ' + field, email: field.toLowerCase() + '@exemplo.test', role: 'Responsável' }, link: null, status: 'pending' })) })
  api.state.receipts[keyOf(13001) + 'nota'] = receipt('doc-antigo')
  // A pasta já tem uma versão guardada com o mesmo nome: ela não pode ser sobrescrita.
  await mockOpme(page, api, { [folder + '/NF 13001.pdf']: await pdf(['NOTA ORIGINAL']), [folder + '/' + signedName]: await pdf(['NOTA ASSINADA']), [folder + '/Substituídos/' + base + '.pdf']: await pdf(['PRIMEIRA VERSAO']) })
  page.on('dialog', (d) => { throw new Error('O navegador perguntou: ' + d.message()) })
  await page.goto(month)
  await page.getByRole('link', { name: /PACIENTE UM/ }).click()
  await page.getByRole('tab', { name: '1. Nota fiscal' }).click()
  await expect(page.getByText('Enviada para assinatura', { exact: true })).toBeVisible()
  await expect(page.getByRole('button', { name: 'Refazer atestos' })).toHaveCount(0)
  // O aviso não muda nada até a confirmação: Escape e "Manter envio" saem sem chamar o servidor.
  const again = page.getByRole('button', { name: 'Reenviar para assinatura' }), alert = page.getByRole('alertdialog', { name: /já foi enviada para assinatura. Deseja continuar/ })
  await again.click()
  await expect(alert).toContainText('1 de 3 assinaturas')
  await shot(page, 'reenvio-aviso')
  await page.setViewportSize({ width: 390, height: 844 })
  await shot(page, 'reenvio-aviso-390')
  const box390 = await alert.boundingBox()
  expect(box390.x >= 0 && box390.x + box390.width <= 390).toBe(true)
  await page.setViewportSize({ width: 1440, height: 900 })
  await page.keyboard.press('Escape')
  await expect(alert).toHaveCount(0)
  await again.click()
  await alert.getByRole('button', { name: 'Manter envio' }).click()
  expect(api.state.calls.some((c) => c.path === '/api/opme/reenvio')).toBe(false)
  // Outra aba reenviou enquanto o aviso estava aberto: o Fiora recusa e explica.
  await again.click()
  await expect(alert).toBeVisible()
  api.state.receipts[keyOf(13001) + 'nota'] = receipt('doc-recente')
  await alert.getByRole('button', { name: 'Continuar reenvio' }).click()
  await expect(alert.getByRole('alert')).toContainText('O envio desta nota mudou')
  // O navegador registra no console a recusa provocada acima.
  expect(errors.splice(0).every((text) => /status of 409/.test(text))).toBe(true)
  await alert.getByRole('button', { name: 'Manter envio' }).click()
  await again.click()
  await alert.getByRole('button', { name: 'Continuar reenvio' }).click()
  await expect(page.getByText(/Envio anterior desconsiderado. Posicione os atestos/)).toBeVisible()
  expect(api.state.calls.filter((c) => c.path === '/api/opme/reenvio').at(-1).input).toEqual({ key: keyOf(13001), documentId: 'doc-recente' })
  expect(await tree(page, folder)).toEqual(['NF 13001.pdf', 'Substituídos/' + base + '.pdf', 'Substituídos/' + signedName].sort())
  await expect(page.getByText('Falta gerar a versão com os atestos')).toBeVisible()
  await expect(page.getByRole('button', { name: 'Enviar para assinatura', exact: true })).toHaveCount(0)
  await shot(page, 'reenvio-liberado')
  await page.getByRole('button', { name: 'Posicionar atestos' }).click()
  await page.getByRole('dialog').getByRole('button', { name: /Confirmar|Gerar|Salvar/ }).last().click()
  await expect(page.getByText('Pronta para assinatura')).toBeVisible({ timeout: 30000 })
  await expect.poll(() => api.state.calls.filter((c) => c.path === '/api/opme/anexos').length).toBe(1)
  await shot(page, 'reenvio-pronta')
  await page.getByRole('button', { name: 'Enviar para assinatura' }).click()
  const dialog = page.getByRole('dialog')
  await dialog.getByRole('button', { name: 'Enviar para assinatura' }).click()
  await dialog.getByRole('button', { name: 'Fechar', exact: true }).last().click()
  await expect(page.getByText('Enviada para assinatura', { exact: true })).toBeVisible()
  await expect(again).toBeVisible()
  // Nova assinatura: a segunda versão sem assinatura também vai para "Substituídos", ao lado da primeira.
  await page.getByRole('tab', { name: '4. Assinaturas' }).click()
  await page.getByRole('button', { name: 'Sincronizar assinaturas' }).click()
  await expect(page.getByText(/1 anexo atualizado no cartão/)).toBeVisible()
  expect((await tree(page, folder + '/Substituídos')).filter((f) => f.startsWith(base) && !/ASSINADA/.test(f))).toHaveLength(2)
})

test('OPME: refazer a nota ainda não enviada troca o anexo do cartão', async ({ page }) => {
  const folder = 'OPME/2026/10 OUTUBRO/' + one, name = 'NF 13001 - FORNECEDOR DE TESTE.pdf'
  const api = opmeApi({ invoices, saved: [saved(13001, one, 'PACIENTE UM DE TESTE', { documents: [doc('nota', name, { attached: true })], card: { id: 'c1', url: 'https://trello.exemplo.test/c1' } })] })
  await mockOpme(page, api, { [folder + '/NF 13001.pdf']: await pdf(['NOTA ORIGINAL']), [folder + '/' + name]: await pdf(['NOTA COM ATESTOS']) })
  await page.goto(month)
  await page.getByRole('link', { name: /PACIENTE UM/ }).click()
  await page.getByRole('tab', { name: '1. Nota fiscal' }).click()
  await expect(page.getByRole('button', { name: 'Reenviar para assinatura' })).toHaveCount(0)
  await page.getByRole('button', { name: 'Refazer atestos' }).click()
  await page.getByRole('dialog').getByRole('button', { name: /Confirmar|Gerar|Salvar/ }).last().click()
  await expect.poll(() => api.state.calls.filter((c) => c.path === '/api/opme/anexos').length, { timeout: 30000 }).toBe(1)
})

test('OPME: Sincronizar tudo guarda as versões assinadas e fecha o processo', async ({ page }) => {
  const names = { nota: 'FORNECEDOR DE TESTE 13001.pdf', entrada: 'FORNECEDOR DE TESTE 13001 - ENTRADA.pdf', saida: 'FORNECEDOR DE TESTE 13001 - SAIDA.pdf', checklist: 'PACIENTE UM DE TESTE.pdf', boleto: 'FORNECEDOR DE TESTE 13001 - BOLETO.pdf' }
  const documents = Object.entries(names).map(([kind, name]) => doc(kind, name, { attached: true, ...(kind === 'nota' ? { sent: true, signers: 3, signed: 1 } : kind === 'entrada' ? { sent: true, signers: 1 } : {}) }))
  const api = opmeApi({ invoices, saved: [saved(13001, one, 'PACIENTE UM DE TESTE', { documents, card: { id: 'c1', url: 'https://trello.exemplo.test/c1' } }),
    saved(13002, two, 'PACIENTE DOIS DE TESTE', { documents: [doc('nota', 'FORNECEDOR DE TESTE 13002.pdf')] })] })
  const file = await pdf(['DOCUMENTO'])
  await mockOpme(page, api, { ...Object.fromEntries(Object.values(names).map((n) => ['OPME/2026/10 OUTUBRO/' + one + '/' + n, file])), ['OPME/2026/10 OUTUBRO/' + two + '/13002.pdf']: file, 'OPME/2026/10 OUTUBRO/09 PACIENTE TRES DE TESTE': null })
  await page.goto(month)
  const row = page.getByRole('link', { name: /PACIENTE UM/ })
  await expect(row).toContainText('Aguardando assinaturas')
  await expect(page.getByRole('link', { name: /PACIENTE DOIS/ })).toContainText('Em andamento')
  await expect(page.getByRole('link', { name: /PACIENTE TRES/ })).toContainText('Não iniciado')
  await shot(page, 'mes')
  await page.getByRole('button', { name: 'Sincronizar tudo' }).click()
  await expect(page.getByText(/1 pasta conferida · 2 anexos atualizados · 2 cópias assinadas guardadas · 1 processo finalizado/)).toBeVisible()
  await expect(row).toContainText('Finalizado')
  const files = await tree(page, 'OPME/2026/10 OUTUBRO/' + one)
  expect(files.filter((f) => /ASSINADA/.test(f))).toHaveLength(2)
})

for (const [width, height] of [[390, 844], [1366, 768], [1440, 900], [1920, 1080]]) {
  test('OPME: telas em ' + width, async ({ page }) => {
    await page.setViewportSize({ width, height })
    const long = '12 PACIENTE COM NOME BEM COMPRIDO DE TESTE DA SILVA SOBRINHO DOS SANTOS'
    const file = await pdf(['DOCUMENTO'])
    const documents = [doc('nota', 'FORNECEDOR DE TESTE 13001.pdf', { sent: true, signers: 3, signed: 1 }), doc('entrada', 'FORNECEDOR DE TESTE 13001 - ENTRADA.pdf')]
    const api = opmeApi({ invoices, portal: false, slips: { 'pv900-1.pdf': { document: 'PV900-1', origin: 'PV', number: '900', amount: 1500, due: '2026-11-20', beneficiary: 'FORNECEDOR DE TESTE LTDA' } }, saved: [saved(13001, long, long.slice(3), { documents })] })
    const base = 'OPME/2026/10 OUTUBRO/'
    await mockOpme(page, api, { [base + long + '/13001.pdf']: file, [base + long + '/' + documents[0].name]: file, [base + long + '/' + documents[1].name]: file, [base + two + '/13002.pdf']: file, [base + 'CHECKLISTS.pdf']: await pdf(['CHECKLIST'], 3),
      [base + 'BOLETOS/pv900-1.pdf']: file, 'OPME/2026/09 SETEMBRO/01 OUTRO PACIENTE/12000.pdf': file })
    const fits = async (name) => { await shot(page, name + '-' + width); expect(await page.evaluate(() => document.documentElement.scrollWidth), name).toBe(width) }
    await page.goto('/NotasFiscais/OPME')
    await expect(page.getByRole('list', { name: 'Meses de 2026' }).getByRole('link')).toHaveCount(2)
    await fits('t1-meses')
    // A linha inteira é o botão: Enter abre o mês.
    await page.getByRole('link', { name: /Outubro/ }).focus()
    await page.keyboard.press('Enter')
    await expect(page.getByRole('link', { name: /PACIENTE COM NOME/ })).toBeVisible()
    await fits('t2-mes')
    await page.getByRole('link', { name: /PACIENTE COM NOME/ }).click()
    await expect(page.getByRole('tab', { name: '2. Documentos' })).toHaveAttribute('aria-selected', 'true')
    await page.getByRole('button', { name: 'Procurar nos boletos' }).click()
    await page.getByRole('radio', { name: /pv900-1/ }).check()
    await expect(page.getByText(/Valor e vencimento conferem/)).toBeVisible()
    await page.getByRole('button', { name: 'Ver páginas de CHECKLISTS.pdf' }).click()
    await expect(page.getByText('Página 1 de 3')).toBeVisible()
    await page.waitForTimeout(400)
    await fits('t3-documentos')
    await page.getByRole('button', { name: 'Confirmar boleto' }).click()
    await expect(page.getByRole('region', { name: /Boleto/ }).getByText('Na pasta', { exact: true })).toBeVisible()
    expect(await tree(page, base.slice(0, -1))).not.toContain('BOLETOS/pv900-1.pdf')
    await page.getByRole('tab', { name: '3. Cartão no Trello' }).click()
    await expect(page.getByLabel('Título do cartão')).toBeVisible()
    await fits('t4-cartao')
    await page.getByRole('tab', { name: '4. Assinaturas' }).click()
    await expect(page.getByRole('button', { name: 'Enviar entrada' })).toBeVisible()
    await fits('t5-assinaturas')
    // Portal fora do ar: a nota da pasta entra no lugar, com aviso.
    await page.goto(month)
    await page.getByRole('link', { name: /PACIENTE DOIS/ }).click()
    await page.getByRole('radio', { name: 'Nova pelo Portal Danfe' }).check()
    await fits('t6-nota')
    await page.getByRole('button', { name: 'Posicionar atestos' }).click()
    await expect(page.getByRole('dialog')).toBeVisible()
    await page.keyboard.press('Escape')
    await expect(page.getByText('O Portal Danfe não encontrou a nota. O PDF da pasta foi usado no lugar.')).toBeVisible()
  })
}
