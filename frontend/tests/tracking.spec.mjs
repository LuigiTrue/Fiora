import { test, expect } from '@playwright/test'
import { mockServices } from './fixtures.mjs'
import { id, mockTracking, trackingApi } from './tracking-fixtures.mjs'

// Com TRACKING_SHOTS=<pasta>, guarda capturas para inspeção. Sem ela, só confere o comportamento.
const shot = (page, name) => process.env.TRACKING_SHOTS ? page.screenshot({ path: process.env.TRACKING_SHOTS + '/' + name + '.png', fullPage: true }) : undefined
const screen = '/NotasFiscais/Acompanhamento'
const rows = (page) => page.getByRole('list', { name: 'Cartões de nota fiscal' }).getByRole('listitem')
const fits = (page, width) => expect.poll(() => page.evaluate(() => document.body.scrollWidth)).toBe(width)

let errors
test.beforeEach(async ({ page, context }) => {
  errors = []
  page.on('pageerror', (e) => errors.push(e.message))
  page.on('console', (m) => { if (m.type() === 'error' && !/status of (404|409|503)/.test(m.text())) errors.push(m.text()) })
  await context.grantPermissions(['clipboard-read', 'clipboard-write'])
  await page.clock.setFixedTime(new Date('2026-12-30T12:10:00Z'))
  await mockServices(page)
})
test.afterEach(() => expect(errors).toEqual([]))

test('Acompanhamento: abrir a tela não verifica assinaturas, e o botão mostra quando foi a última', async ({ page }) => {
  const api = trackingApi()
  await mockTracking(page, api)
  await page.goto(screen)
  await expect(rows(page)).toHaveCount(15)
  await expect(page.getByText('Fora do grid: 4 cartões do OPME e 1 cartão sem nota fiscal')).toBeVisible()
  await expect(page.getByText('Nenhuma verificação feita')).toBeVisible()
  // O vencimento mais próximo abre a lista; o cartão vencido diz há quantos dias.
  await expect(rows(page).first()).toContainText('FORNECEDOR DE TESTE 2')
  await expect(rows(page).first()).toContainText('Venceu há 2 dias')
  expect(api.state.calls).toEqual([])
  await shot(page, 'grid-1440')
  await page.getByRole('button', { name: 'Verificar assinaturas' }).click()
  await expect(page.getByText('18 cartões verificados · 1 documento assinado anexado no Trello.')).toBeVisible()
  await expect(page.getByText(/Última verificação: 30\/12\/2026/)).toBeVisible()
  await expect(page.getByRole('list', { name: 'Avisos da verificação' })).toContainText('não tem o XML nem o PDF')
  expect(api.state.calls.map(([path]) => path.split('/').pop())).toEqual(['sincronizar', 'verificar', 'verificar'])
  await shot(page, 'grid-verificado')
  await page.reload()
  await expect(rows(page)).toHaveCount(15)
  expect(api.state.calls).toHaveLength(3)
})

test('Acompanhamento: filtros combinados, links copiados e volta com os filtros', async ({ page }) => {
  const api = trackingApi()
  await mockTracking(page, api)
  await page.goto(screen)
  await page.getByRole('combobox', { name: 'Assinatura pendente' }).click()
  await page.getByRole('option', { name: /Beatriz Teste/ }).click()
  await expect(page.getByRole('status').filter({ hasText: 'cartões' })).toHaveText('15 cartões')
  await page.getByLabel('De', { exact: true }).fill('2026-12-30')
  await page.getByLabel('Até', { exact: true }).fill('2027-01-10')
  await expect(rows(page)).toHaveCount(1)
  await expect(page).toHaveURL(/signatario=beatrizteste&de=2026-12-30&ate=2027-01-10$/)
  await page.getByRole('button', { name: 'Copiar links pendentes' }).click()
  await expect(page.getByText(/1 link copiado de Beatriz Teste/)).toBeVisible()
  expect(await page.evaluate(() => navigator.clipboard.readText())).toBe('FORNECEDOR DE TESTE 1 1001 · nota\nhttps://assina.exemplo.test/1001-nota')
  expect(api.state.calls.at(-1)[1]).toEqual({ cards: [id(1)], signer: 'beatrizteste' })
  await shot(page, 'grid-filtrado')
  await rows(page).getByRole('link').click()
  await expect(page.getByRole('heading', { level: 2, name: 'FORNECEDOR DE TESTE 1' })).toBeVisible()
  await page.getByRole('link', { name: 'Todos os cartões' }).click()
  await expect(rows(page)).toHaveCount(1)
  await page.getByRole('button', { name: 'Limpar filtros' }).click()
  await expect(page).toHaveURL(/Acompanhamento$/)
  // Sem filtro por signatário, o texto vem dividido pelo nome de cada um.
  await page.getByLabel('Buscar NF, fornecedor ou cotação').fill('1002')
  await page.getByRole('button', { name: 'Copiar links pendentes' }).click()
  await expect(page.getByText(/2 links copiados, de 2 signatários/)).toBeVisible()
  expect(await page.evaluate(() => navigator.clipboard.readText())).toBe('Caio Teste:\n\nFORNECEDOR DE TESTE 2 1002 · nota\nhttps://assina.exemplo.test/1002-nota\n\n\nBeatriz Teste:\n\nFORNECEDOR DE TESTE 2 1002 · cotacao\nhttps://assina.exemplo.test/1002-cotacao')
})

test('Acompanhamento: a página do cartão mostra as assinaturas, grava o checklist e lista os produtos', async ({ page }) => {
  const api = trackingApi()
  await mockTracking(page, api)
  await page.goto(screen)
  await rows(page).first().getByRole('link').press('Enter')
  await expect(page).toHaveURL(new RegExp('cartao=' + id(2)))
  await expect(page.getByRole('dialog')).toHaveCount(0)
  await expect(page.getByRole('link', { name: 'Abrir no Trello' })).toHaveAttribute('href', 'https://trello.exemplo.test/2')
  await expect(page.getByRole('region', { name: 'Nota fiscal' })).toContainText('2 de 3 assinaturas')
  await expect(page.getByRole('region', { name: 'Entrada' })).toContainText('Assinada por todos')
  await expect(page.getByText('Ampola de teste 10 mg/2 mL')).toBeVisible()
  await shot(page, 'cartao-1440')
  const task = page.getByRole('checkbox', { name: 'NF assinada' })
  await task.focus()
  await page.keyboard.press('Space')
  await expect(page.getByText('2 de 3 itens concluídos')).toBeVisible()
  await expect(task).toBeChecked()
  expect(api.state.calls).toEqual([['/api/acompanhamento/cartoes/' + id(2) + '/checklist', { itemId: 't1', complete: true }]])
  // O que muda no Trello aparece quando a pessoa volta para a aba.
  api.state.tasks = api.state.tasks.map((t) => ({ ...t, complete: true }))
  await page.clock.setFixedTime(new Date('2026-12-30T12:11:00Z'))
  await page.evaluate(() => document.dispatchEvent(new Event('visibilitychange')))
  await expect(page.getByText('3 de 3 itens concluídos')).toBeVisible()
  await page.getByRole('button', { name: 'Sincronizar assinaturas' }).click()
  await expect(page.getByRole('region', { name: 'Nota fiscal' })).toContainText('Assinada por todos')
  await expect(page.getByText('1 documento assinado anexado no Trello.')).toBeVisible()
  expect(api.state.calls.filter(([path]) => path.endsWith('verificar'))).toEqual([['/api/acompanhamento/cartoes/verificar', { cardId: id(2) }]])
})

test('Acompanhamento: cartão fora da lista, cartão sem NF e Trello fora do ar', async ({ page }) => {
  await mockTracking(page, trackingApi({ failure: 'O Trello não respondeu. A lista é a da última leitura.' }))
  await page.goto(screen + '?cartao=' + id(99))
  await expect(page.getByText(/não está mais na lista acompanhada/)).toBeVisible()
  await page.getByRole('link', { name: 'Todos os cartões' }).click()
  await expect(page.getByRole('alert')).toContainText('A lista é a da última leitura')
  await page.goto(screen + '?cartao=' + id(4))
  await expect(page.getByText('Número da NF não identificado')).toBeVisible()
  await expect(page.getByText(/ainda não tem a ficha desta nota/)).toBeVisible()
  await shot(page, 'cartao-sem-nf')
})

for (const [width, height] of [[390, 844], [1366, 768], [1920, 1080]]) {
  test(`Acompanhamento: grid e cartão em ${width}`, async ({ page }) => {
    await page.setViewportSize({ width, height })
    await mockTracking(page, trackingApi({ verifiedAt: '2026-12-29T17:30:00Z' }))
    await page.goto(screen)
    await expect(rows(page)).toHaveCount(15)
    await fits(page, width)
    await shot(page, 'grid-' + width)
    await rows(page).first().getByRole('link').click()
    await expect(page.getByRole('region', { name: 'Nota fiscal' })).toBeVisible()
    await expect(page.getByText('Ampola de teste 10 mg/2 mL')).toBeVisible()
    await fits(page, width)
    await shot(page, 'cartao-' + width)
  })
}

test('Acompanhamento: o administrador escolhe a lista do Trello', async ({ page }) => {
  const api = trackingApi()
  await mockTracking(page, api)
  await page.goto(screen)
  await page.getByRole('button', { name: 'Configurar lista' }).click()
  const dialog = page.getByRole('dialog')
  await dialog.getByLabel('Lista de origem no Trello').selectOption('l2')
  await dialog.getByRole('button', { name: 'Salvar lista' }).click()
  await expect(dialog).toHaveCount(0)
  expect(api.state.calls.find(([path]) => path.endsWith('opcoes'))[1]).toEqual({ critical: 3, high: 7, moderate: 15, lists: { l2: 'Origem' }, revision: 1 })
})
