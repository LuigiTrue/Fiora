import { test, expect } from '@playwright/test'
import { mockServices } from './fixtures.mjs'
import { pdf, tree } from './opme-fixtures.mjs'
import { captureApi, key, mockCapture, name, supplier, xmlOf, number } from './capture-fixtures.mjs'

// Com CAPTURE_SHOTS=<pasta>, guarda capturas para inspeção. Sem ela, só confere o comportamento.
const shot = (page, file) => process.env.CAPTURE_SHOTS ? page.screenshot({ path: process.env.CAPTURE_SHOTS + '/' + file + '.png', fullPage: true }) : undefined
const tab = (page, title) => page.getByRole('tab', { name: title })
const stage = (page, title) => page.getByRole('list', { name: 'Andamento da nota' }).getByRole('listitem').filter({ hasText: title })
const called = (api, path) => api.state.calls.filter((c) => c.path === path)
const uploads = (api) => called(api, '/api/acompanhamento/anexo').map((c) => c.input.file).sort()

async function search(page) {
  await page.goto('/NotasFiscais/Captura')
  await page.getByLabel(/^Chave de acesso da NF-e/).fill(key)
  await page.keyboard.press('Enter')
  await expect(page.getByRole('heading', { name: supplier })).toBeVisible()
}
async function attest(page) {
  await page.getByRole('button', { name: 'Posicionar atestos' }).click()
  await page.getByRole('dialog').getByRole('button', { name: 'Confirmar e gerar atestos' }).click()
  await expect(stage(page, 'Nota fiscal')).toContainText('Com atestos, falta enviar', { timeout: 30000 })
}

let errors
test.beforeEach(async ({ page }) => {
  errors = []
  page.on('pageerror', (e) => errors.push(e.message))
  page.on('console', (m) => { if (m.type() === 'error' && !/status of (502|503)/.test(m.text())) errors.push(m.text()) })
  await page.clock.setFixedTime(new Date('2026-12-29T17:30:00Z'))
  await mockServices(page)
})
test.afterEach(() => expect(errors).toEqual([]))

test('Captura: da chave ao cartão, com as etapas livres e só o que terminou bloqueado', async ({ page }) => {
  const api = captureApi()
  await mockCapture(page, api)
  await search(page)
  // As quatro etapas abrem antes de qualquer envio, e a chave não vai para o endereço.
  for (const title of ['4. Cartão no Trello', '3. Cotação e entrada', '2. Assinatura', '1. Nota fiscal']) {
    await tab(page, title).click()
    await expect(tab(page, title)).toHaveAttribute('aria-selected', 'true')
  }
  expect(page.url()).not.toContain(key)
  await attest(page)
  expect(await tree(page, 'NOTAS')).toEqual([name + '/' + name + '.pdf', name + '/' + name + '.xml', 'OUTRO FORNECEDOR 900/leia.txt'])
  await expect(page.getByRole('button', { name: 'Refazer atestos' })).toBeEnabled()
  await page.getByRole('button', { name: 'Ir para assinatura' }).click()
  await page.getByRole('button', { name: 'Enviar nota' }).click()
  await page.getByRole('dialog').getByRole('button', { name: 'Enviar para assinatura' }).click()
  await page.getByRole('dialog').getByRole('button', { name: 'Fechar' }).click()
  await expect(page.getByRole('button', { name: 'Nota enviada' })).toBeDisabled()
  await tab(page, '1. Nota fiscal').click()
  await expect(page.getByRole('button', { name: 'Atestos concluídos' })).toBeDisabled()

  await tab(page, '4. Cartão no Trello').click()
  await expect(page.getByLabel('Título do cartão')).toHaveValue('PREPARAÇÃO PARA APROVAÇÃO DE PAGAMENTO - NF 13001 - ' + supplier + ' - 1234567 - VENCIMENTO 15/01/2027')
  await expect(page.getByLabel('Descrição')).toHaveValue(/Enviada para assinatura pelo Autentique \(Sandbox\)\.[\s\S]*SC 4501: tudo confere\./)
  await page.getByRole('button', { name: 'Criar cartão' }).click()
  await expect(page.getByRole('button', { name: 'Cartão criado' })).toBeDisabled()
  expect(called(api, '/api/trello/notas/cartao')[0].input).toMatchObject({ confirmed: false, quotation: '1234567', due: '2027-01-15', listId: 'l1', checkedIds: [] })
  await expect.poll(() => uploads(api)).toEqual([name + '.pdf', name + '.xml'])
  expect(called(api, '/api/acompanhamento/cartoes/verificar')[0].input.cardId).toBe('b'.repeat(24))
  await expect(stage(page, 'Cartão no Trello')).toContainText('Vinculado')
  await expect(page.getByRole('button', { name: 'Sincronizar anexos' })).toBeEnabled()
})

test('Captura: cartão existente avisa e pergunta, e o novo recebe só os documentos assinados', async ({ page }) => {
  const api = captureApi({ card: 'existing', sent: true })
  const files = { [`NOTAS/${name}/${name}.xml`]: xmlOf(key, number), [`NOTAS/${name}/${name}.pdf`]: await pdf(['NOTA SEM ASSINATURA']), [`NOTAS/${name}/${name} - COTAÇÃO.pdf`]: await pdf(['COTAÇÃO']), [`NOTAS/${name}/BOLETO.pdf`]: await pdf(['BOLETO']) }
  await mockCapture(page, api, files)
  await search(page)
  const alert = page.getByRole('alert').filter({ hasText: 'Já existe um cartão cadastrado para esta nota. Deseja continuar?' })
  await expect(alert).toBeVisible()
  await expect(alert.getByRole('link', { name: 'Abrir cartão' })).toHaveAttribute('href', 'https://trello.exemplo.test/antigo')
  await shot(page, 'cartao-existente')
  // O aviso não trava as etapas e aparece uma vez só.
  await tab(page, '1. Nota fiscal').click()
  await page.getByRole('radio', { name: name, exact: true }).check()
  await tab(page, '4. Cartão no Trello').click()
  await expect(alert).toHaveCount(1)
  await tab(page, '2. Assinatura').click()
  await expect(tab(page, '2. Assinatura')).toHaveAttribute('aria-selected', 'true')
  await alert.getByRole('button', { name: 'Criar outro cartão' }).click()
  await expect(tab(page, '4. Cartão no Trello')).toHaveAttribute('aria-selected', 'true')
  await expect(page.getByText('Só entram no cartão os documentos assinados por todos e os demais arquivos da pasta da nota.')).toBeVisible()
  await page.getByRole('button', { name: 'Criar cartão' }).click()
  await expect(page.getByRole('button', { name: 'Cartão criado' })).toBeDisabled()
  expect(called(api, '/api/trello/notas/cartao')[0].input.confirmed).toBe(true)
  await expect.poll(() => uploads(api)).toEqual(['BOLETO.pdf', name + '.xml'])
  await expect(page.getByText('2 documentos fora do cartão até todos assinarem.')).toBeVisible()
  await shot(page, 'cartao-novo')
})

test('Captura: continuar com o cartão existente não cria outro e leva a versão assinada', async ({ page }) => {
  const api = captureApi({ card: 'existing', sent: true, signed: true })
  await mockCapture(page, api, { [`NOTAS/${name}/${name}.xml`]: xmlOf(key, number), [`NOTAS/${name}/${name}.pdf`]: await pdf(['NOTA SEM ASSINATURA']) })
  await search(page)
  await tab(page, '1. Nota fiscal').click()
  await page.getByRole('radio', { name: name, exact: true }).check()
  await page.getByRole('button', { name: 'Usar este cartão' }).click()
  await expect(stage(page, 'Cartão no Trello')).toContainText('Vinculado')
  await expect.poll(() => uploads(api)).toEqual([expect.stringMatching(/ - ASSINADA [0-9a-f]{16}\.pdf$/), name + '.xml'])
  expect(called(api, '/api/trello/notas/cartao')).toEqual([])
})

test('Captura: nota aberta por um PDF escolhido, sem o portal', async ({ page }) => {
  const api = captureApi({ portal: false })
  await mockCapture(page, api)
  await page.goto('/NotasFiscais/Captura')
  await page.getByLabel(/^Chave de acesso da NF-e/).fill(key)
  await page.getByRole('button', { name: 'Buscar NF' }).click()
  await expect(page.getByRole('alert')).toContainText('O Portal Danfe não respondeu. Para seguir sem o portal, escolha Usar um arquivo PDF.')
  await page.getByRole('radio', { name: 'Usar um arquivo PDF' }).check()
  await page.getByLabel(/^Chave de acesso/).fill('')
  await page.getByRole('button', { name: 'Abrir nota' }).click()
  await expect(page.getByRole('alert')).toContainText('Escolha o PDF da nota.')
  const wait = page.waitForEvent('filechooser')
  await page.getByRole('button', { name: 'Escolher PDF' }).click()
  await (await wait).setFiles({ name: 'digitalizada.pdf', mimeType: 'application/pdf', buffer: await pdf(['NOTA DIGITALIZADA']) })
  await page.getByRole('button', { name: 'Abrir nota' }).click()
  // PDF sem texto: a pessoa digita a chave e o arquivo escolhido continua valendo.
  await expect(page.getByRole('alert')).toContainText('Digite a chave impressa na nota')
  await shot(page, 'arquivo-sem-chave')
  await page.getByLabel(/^Chave de acesso/).fill(key)
  await page.getByRole('button', { name: 'Abrir nota' }).click()
  await expect(page.getByRole('heading', { name: supplier })).toBeVisible()
  await expect(page.getByText('Arquivo escolhido por você')).toBeVisible()
  await expect(page.locator('.opme-facts')).toContainText('TotalNão identificado')
  await shot(page, 'arquivo-aberto')
  await attest(page)
  expect(await tree(page, 'NOTAS/' + name)).toEqual([name + '.pdf'])
  await tab(page, '4. Cartão no Trello').click()
  await expect(page.getByLabel('Vencimento do boleto')).toHaveValue('2027-01-20')
  await expect(page.getByLabel('Descrição')).not.toHaveValue(/Emissão|Total|Enviada/)
  await page.getByRole('button', { name: 'Criar cartão' }).click()
  await expect(page.getByRole('button', { name: 'Cartão criado' })).toBeDisabled()
  await expect.poll(() => uploads(api)).toEqual([name + '.pdf'])
  expect(called(api, '/api/notas-fiscais/captura')).toHaveLength(1)
})

test('Captura: a entrada só é salva com a SC ou com a opção sem solicitação', async ({ page }) => {
  const api = captureApi({ receiptRead: { entryCode: '778001', registeredBy: 'USUARIO.TESTE' } })
  await mockCapture(page, api)
  await search(page)
  await attest(page)
  await tab(page, '3. Cotação e entrada').click()
  const entry = page.getByRole('region', { name: /^Comprovante de entrada/ })
  await entry.locator('input[type=file]').setInputFiles({ name: 'entrada.pdf', mimeType: 'application/pdf', buffer: await pdf(['COMPROVANTE DE TESTE']) })
  // O que foi lido do comprovante já vem preenchido.
  await expect(entry.getByLabel('Código da entrada')).toHaveValue('778001')
  await expect(entry.getByLabel('Registrada por')).toHaveValue('USUARIO.TESTE')
  const save = entry.getByRole('button', { name: 'Só salvar na pasta' })
  await save.click()
  await expect(entry.getByRole('alert')).toHaveText('Informe a SC ou marque entrada sem solicitação de compras.')
  await expect(entry.getByLabel(/^Código da SC/)).toBeFocused()
  expect(called(api, '/api/documentos-apoio/entrada')).toEqual([])
  await entry.getByLabel(/^Código da SC/).fill('900001, 900002')
  await shot(page, 'entrada')
  await save.click()
  await expect(entry.getByText('Salvo na pasta')).toBeVisible()
  expect(called(api, '/api/documentos-apoio/entrada')[0].input).toEqual({ key, solicitations: ['900001', '900002'], withoutSolicitation: false, entryCode: '778001', registeredBy: 'USUARIO.TESTE' })
  await entry.getByRole('checkbox', { name: 'Entrada sem solicitação de compras' }).check()
  await expect(entry.getByLabel(/^Código da SC/)).toBeDisabled()
  await save.click()
  await expect.poll(() => called(api, '/api/documentos-apoio/entrada').length).toBe(2)
  expect(called(api, '/api/documentos-apoio/entrada')[1].input).toMatchObject({ solicitations: [], withoutSolicitation: true })
  await page.setViewportSize({ width: 390, height: 844 })
  await expect.poll(() => page.evaluate(() => document.body.scrollWidth)).toBe(390)
  await shot(page, 'entrada-celular')
})

test('Captura: Trello fora do ar não impede as outras etapas', async ({ page }) => {
  await mockCapture(page, captureApi({ fail: 'trello' }))
  await search(page)
  await tab(page, '4. Cartão no Trello').click()
  await expect(page.getByRole('alert')).toContainText('O Trello não respondeu')
  await expect(page.getByRole('button', { name: 'Conferir cartão' })).toBeEnabled()
  await shot(page, 'trello-fora')
  await tab(page, '1. Nota fiscal').click()
  await expect(page.getByRole('button', { name: 'Posicionar atestos' })).toBeEnabled()
  await page.getByRole('button', { name: 'Buscar outra nota' }).click()
  await expect(page.getByLabel(/^Chave de acesso da NF-e/)).toBeFocused()
})

for (const [width, height] of [[390, 844], [1366, 768], [1440, 900], [1920, 1080]]) {
  test(`Captura: busca e etapas em ${width}`, async ({ page }) => {
    await page.setViewportSize({ width, height })
    await mockCapture(page, captureApi(), { [`NOTAS/OUTRA EMPRESA ${number}/leia.txt`]: Buffer.from('teste') })
    await page.goto('/NotasFiscais/Captura')
    await expect(page.getByRole('heading', { name: 'Abrir uma nota' })).toBeVisible()
    const fits = () => expect.poll(() => page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
    await fits()
    await shot(page, 'busca-' + width)
    await search(page)
    // Há pasta com o mesmo número: a pessoa escolhe antes de salvar.
    await expect(page.getByRole('button', { name: 'Posicionar atestos' })).toBeDisabled()
    await shot(page, 'etapa-1-' + width)
    await page.getByRole('radio', { name: 'Criar a pasta ' + name }).check()
    await expect(page.getByRole('button', { name: 'Posicionar atestos' })).toBeEnabled()
    // Teclado: as setas trocam de etapa.
    await tab(page, '1. Nota fiscal').focus()
    for (const [i, title] of ['2. Assinatura', '3. Cotação e entrada', '4. Cartão no Trello'].entries()) {
      await page.keyboard.press('ArrowRight')
      await expect(tab(page, title)).toBeFocused()
      if (i === 2) await expect(page.getByLabel('Título do cartão')).toBeVisible()
      await fits()
      await shot(page, `etapa-${i + 2}-${width}`)
    }
    await expect(page).toHaveURL(/\?etapa=cartao$/)
  })
}
