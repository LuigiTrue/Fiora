import { test, expect } from '@playwright/test'
import { mockServices, session } from './fixtures.mjs'
import { mockOpme, opmeApi, invoiceOf, pdf } from './opme-fixtures.mjs'
import { mockTracking, trackingApi } from './tracking-fixtures.mjs'

// Com BREADCRUMB_SHOTS=<pasta>, guarda capturas para inspeção. Sem ela, só confere o comportamento.
const shot = (page, name) => process.env.BREADCRUMB_SHOTS ? page.screenshot({ path: process.env.BREADCRUMB_SHOTS + '/' + name + '.png' }) : undefined
const path = (page) => page.getByRole('navigation', { name: 'Caminho de navegação' })
const menu = (page) => page.getByRole('complementary', { name: 'Navegação principal' })
/** Texto das paradas à vista, na ordem. */
const shown = (page) => path(page).locator('ol > li').filter({ visible: true, hasText: /\S/ })
const fits = (page, width) => expect.poll(() => page.evaluate(() => document.body.scrollWidth)).toBe(width)
const stored = (page) => page.evaluate(() => sessionStorage.getItem('fiora:caminho'))

let errors
test.beforeEach(async ({ page }) => {
  errors = []
  page.on('pageerror', (e) => errors.push(e.message))
  await mockServices(page)
})
test.afterEach(() => expect(errors).toEqual([]))

for (const width of [1440, 390]) {
  test(`Caminho: aparece em todas as telas em ${width}`, async ({ page }) => {
    await page.setViewportSize({ width, height: 900 })
    await mockTracking(page, trackingApi())
    for (const [href, name] of [
      ['/Home', 'Visão geral'], ['/Estoque/Itens', 'Itens em estoque'], ['/Estoque/Produto', 'Ficha do produto'], ['/Estoque/Produto/000123', 'Ampola de teste 10 mg/2 mL (M)'],
      ['/StockAnalysis', 'Análise de estoque'], ['/DataUpdates', 'Atualização de dados'], ['/PedidoCompras', 'Pedidos de compras'], ['/PedidoCompras?novo=1', 'Novo pedido'],
      ['/PedidoCompras/Entregas', 'Acompanhamento de Entregas'], ['/NotasFiscais/Acompanhamento', 'Acompanhamento de Notas Fiscais'], ['/NotasFiscais/Captura', 'Captura de Notas Fiscais'],
      ['/NotasFiscais/OPME', 'Notas Fiscais de OPME'], ['/NotasFiscais/OPME?mes=2026-10', 'Outubro de 2026'], ['/Reposicao', 'Reposição'], ['/Configuracoes', 'Configurações'],
      ['/acesso-negado', 'Acesso não autorizado'], ['/endereco-que-nao-existe', 'Página não encontrada'], ['/sobre', 'Sobre o Fiora'], ['/privacidade', 'Política de privacidade'],
    ]) {
      await page.goto(href)
      const current = path(page).locator('.breadcrumb-current')
      await expect(current, href).toHaveText(name)
      await expect(current.locator('[aria-current=page]'), href).toHaveCount(1)
      // Toda parada à vista, menos a atual, é um link. No celular fica a volta para a tela anterior.
      if (width === 1440) await expect(current, href).toBeVisible()
      else if (href !== '/Home') await expect(path(page).locator('[data-back="1"]').getByRole('link'), href).toBeVisible()
      await fits(page, width)
    }
  })
}

test('Caminho: cada opção volta para a tela clicada, com a aba e os filtros dela', async ({ page }) => {
  await page.goto('/Home')
  await expect(shown(page)).toHaveText(['Fiora', 'Visão geral'])
  await page.getByRole('tab', { name: 'Parados' }).click()
  await expect(page.getByRole('tab', { name: 'Parados' })).toHaveAttribute('aria-selected', 'true')
  await menu(page).getByRole('button', { name: 'Estoque' }).click()
  await menu(page).getByRole('link', { name: 'Itens em estoque' }).click()
  await page.getByRole('button', { name: /^Críticos/ }).click()
  await page.getByRole('region', { name: 'Itens em estoque' }).getByRole('link', { name: /Ampola de teste/ }).click()
  await page.getByRole('tab', { name: 'Compras' }).click()
  await expect(page).toHaveURL(/aba=compras/)
  await page.getByRole('link', { name: 'Configurar' }).click()
  await page.getByRole('dialog').getByRole('button', { name: 'Fechar', exact: true }).click()
  await expect(shown(page)).toHaveText(['Fiora', 'Itens em estoque: Críticos', 'Ampola de teste 10 mg/2 mL (M)', 'Configurações'])
  await shot(page, 'percurso-1440')
  // O caminho sobrevive ao recarregar.
  await page.reload()
  await expect(shown(page)).toHaveText(['Fiora', 'Itens em estoque: Críticos', 'Ampola de teste 10 mg/2 mL (M)', 'Configurações'])
  // Ficha: volta na aba Compras, e as telas seguintes saem do caminho.
  await path(page).getByRole('link', { name: /Ampola de teste/ }).click()
  await expect(page.getByRole('tab', { name: 'Compras' })).toHaveAttribute('aria-selected', 'true')
  await expect(shown(page)).toHaveText(['Fiora', 'Itens em estoque: Críticos', 'Ampola de teste 10 mg/2 mL (M)'])
  // Pelo teclado, a lista volta filtrada.
  await path(page).getByRole('link', { name: /Itens em estoque/ }).press('Enter')
  await expect(page).toHaveURL(/\/Estoque\/Itens\?situacao=Critico$/)
  await expect(page.getByRole('region', { name: 'Itens em estoque' }).locator('tbody tr')).toHaveCount(2)
  // Na própria lista, o nome da tela limpa os filtros.
  await path(page).getByRole('link', { name: 'Itens em estoque' }).click()
  await expect(page).toHaveURL(/\/Estoque\/Itens$/)
  // O Início volta na aba em que estava.
  await path(page).getByRole('link', { name: 'Fiora' }).click()
  await expect(page).toHaveURL(/\/Home\?aba=parados$/)
  await expect(shown(page)).toHaveText(['Fiora', 'Visão geral'])
  // O voltar do navegador continua coerente com o caminho.
  await page.goBack()
  await expect(shown(page)).toHaveText(['Fiora', 'Itens em estoque'])
})

test('Caminho: o menu “…” guarda as telas que não cabem, até o limite', async ({ page }) => {
  for (const href of ['/Home', '/Estoque/Itens', '/StockAnalysis?aba=atencao', '/DataUpdates', '/PedidoCompras/Entregas?prazo=atrasada', '/Reposicao', '/Configuracoes']) {
    await page.goto(href)
    await expect(path(page)).toBeVisible()
  }
  // Limite de seis: Itens em estoque, a mais antiga depois do Início, saiu.
  await expect(shown(page)).toHaveText(['Fiora', 'Acompanhamento de Entregas', 'Reposição', 'Configurações'])
  const more = path(page).getByRole('button', { name: 'Telas anteriores' })
  await more.click()
  const list = page.getByRole('dialog', { name: 'Telas anteriores' })
  await expect(list.getByRole('link')).toHaveText(['Visão geral', 'Análise de estoque', 'Atualização de dados', 'Acompanhamento de Entregas', 'Reposição'])
  await shot(page, 'menu-1440')
  await page.keyboard.press('Escape')
  await expect(more).toBeFocused()
  await more.press('Enter')
  await expect(list).toBeFocused()
  await page.keyboard.press('Tab')
  await expect(list.getByRole('link', { name: 'Visão geral' })).toBeFocused()
  await page.keyboard.press('Tab')
  await expect(list.getByRole('link', { name: 'Análise de estoque' })).toBeFocused()
  await page.keyboard.press('Enter')
  await expect(page).toHaveURL(/\/StockAnalysis\?aba=atencao$/)
  await expect(list).toHaveCount(0)
  await expect(shown(page)).toHaveText(['Fiora', 'Análise de estoque'])
  await expect(more).toHaveCount(0)
  // Em tela menor, a barra encolhe e o menu cobre o resto.
  await page.goto('/Reposicao')
  await expect(shown(page)).toHaveText(['Fiora', 'Análise de estoque', 'Reposição'])
  await page.goto('/Configuracoes')
  await page.setViewportSize({ width: 1024, height: 768 })
  await expect(shown(page)).toHaveText(['Fiora', 'Reposição', 'Configurações'])
  await expect(more).toBeVisible()
  await shot(page, 'menor-1024')
})

test('Caminho: no celular, a volta fica à vista e o resto no menu', async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 844 })
  await page.goto('/Estoque/Itens?situacao=Critico&sc=sem')
  await expect(shown(page)).toHaveText(['Visão geral'])
  await page.getByRole('region', { name: 'Itens em estoque' }).getByRole('link', { name: /Ampola de teste/ }).click()
  await expect(page.getByRole('heading', { level: 1, name: /Ampola de teste/ })).toBeVisible()
  await expect(shown(page)).toHaveText([/^Itens em estoque/])
  await shot(page, 'ficha-390')
  await fits(page, 390)
  await path(page).getByRole('button', { name: 'Telas anteriores' }).click()
  await shot(page, 'menu-390')
  await page.getByRole('dialog', { name: 'Telas anteriores' }).getByRole('link', { name: /Itens em estoque/ }).click()
  await expect(page).toHaveURL(/\/Estoque\/Itens\?situacao=Critico&sc=sem$/)
  await path(page).getByRole('link', { name: 'Visão geral' }).click()
  await expect(page).toHaveURL(/\/Home$/)
})

test('Caminho: pedido novo, pedido aberto e volta para a aba da lista', async ({ page }) => {
  const order = { id: 'p9', description: 'Pedido mensal de teste', owner: 'teste', notes: '', reference: '2026-01-31', created: '2026-01-31', complete: false, version: 1, currentProjection: true, canEdit: true,
    historyMonths: ['2025-11-01', '2025-12-01', '2026-01-01'], stages: [], lines: [], unclassified: [], withoutNeed: 0, sectors: [], sectorItems: [], transfersCheckedAt: null, transfersCheckedBy: null,
    mirrorImportedAt: null, mirrorBeforeTransfers: false, pendingStocks: [], configChanges: [], types: [], canClassify: true }
  await page.route((url) => /^\/api\/compras\/pedidos(\/p9)?$/.test(url.pathname), (route) =>
    route.request().method() === 'POST' || route.request().url().endsWith('/p9') ? route.fulfill({ json: order }) : route.fulfill({ json: [] }))
  await page.goto('/PedidoCompras?aba=aprovados')
  await page.getByRole('button', { name: 'Novo pedido' }).click()
  await expect(page).toHaveURL(/\?novo=1$/)
  await expect(shown(page)).toHaveText(['Fiora', 'Pedidos de compras', 'Novo pedido'])
  await page.getByLabel('Nome do pedido').fill('Pedido mensal de teste')
  await path(page).getByRole('link', { name: 'Pedidos de compras' }).click()
  await expect(page.getByRole('tab', { name: 'Aprovados' })).toHaveAttribute('aria-selected', 'true')
  // O rascunho continua no formulário.
  await page.getByRole('button', { name: 'Novo pedido' }).click()
  await expect(page.getByLabel('Nome do pedido')).toHaveValue('Pedido mensal de teste')
  await page.getByLabel(/^Transferências em aberto/).fill('2026-01-31T10:00')
  await page.getByRole('button', { name: /Criar e gerar/ }).click()
  // O pedido criado ocupa o lugar do formulário.
  await expect(shown(page)).toHaveText(['Fiora', 'Pedidos de compras', 'Pedido mensal de teste'])
  await page.goBack()
  await expect(page.getByRole('tab', { name: 'Aprovados' })).toHaveAttribute('aria-selected', 'true')
  // Sem a permissão, o endereço da criação abre a lista.
  await page.route('**/api/auth/me', (r) => r.fulfill({ json: session({ features: ['PurchasingView'] }) }))
  await page.goto('/PedidoCompras?novo=1')
  await expect(page).toHaveURL(/\/PedidoCompras$/)
  await expect(shown(page)).toHaveText(['Fiora', 'Pedidos de compras'])
})

test('Caminho: nota fiscal pelo número e volta para a lista filtrada', async ({ page }) => {
  await page.clock.setFixedTime(new Date('2026-12-30T12:10:00Z'))
  await mockTracking(page, trackingApi())
  await page.goto('/NotasFiscais/Acompanhamento?busca=1002')
  await page.getByRole('list', { name: 'Cartões de nota fiscal' }).getByRole('link').first().click()
  await expect(shown(page)).toHaveText(['Fiora', 'Acompanhamento de Notas Fiscais', 'NF 1002'])
  await path(page).getByRole('link', { name: 'Acompanhamento de Notas Fiscais' }).click()
  await expect(page).toHaveURL(/Acompanhamento\?busca=1002$/)
})

test('Caminho: o nome do paciente do OPME não fica no navegador', async ({ page }) => {
  await page.clock.setFixedTime(new Date('2026-10-28T15:00:00Z'))
  await mockOpme(page, opmeApi({ invoices: { '13001.pdf': invoiceOf(13001, 'PACIENTE UM DE TESTE', '2026-10-05') } }),
    { 'OPME/2026/10 OUTUBRO/05 PACIENTE UM DE TESTE/13001.pdf': await pdf(['NOTA FISCAL DE TESTE 13001']) })
  await page.goto('/NotasFiscais/OPME')
  await page.getByRole('link', { name: /Outubro/ }).click()
  await page.getByRole('link', { name: /PACIENTE UM/ }).click()
  await expect(page.getByRole('heading', { name: 'PACIENTE UM DE TESTE' })).toBeVisible()
  await expect(shown(page)).toHaveText(['Fiora', 'Notas Fiscais de OPME', 'Outubro de 2026', /^Processo d/])
  await expect(path(page)).not.toContainText('PACIENTE')
  expect(await stored(page)).not.toMatch(/PACIENTE/i)
  await path(page).getByRole('link', { name: 'Outubro de 2026' }).click()
  await expect(page).toHaveURL(/\?mes=2026-10$/)
})

test('Caminho: só telas liberadas, um por pessoa, e some ao sair', async ({ page }) => {
  await page.goto('/Reposicao')
  await expect(shown(page)).toHaveText(['Fiora', 'Reposição'])
  await page.goto('/Estoque/Itens')
  await expect(shown(page)).toHaveText(['Fiora', 'Reposição', 'Itens em estoque'])
  // A Reposição saiu do acesso: o caminho não oferece um link que não abre.
  await page.route('**/api/auth/me', (r) => r.fulfill({ json: session({ features: ['StockView'] }) }))
  await page.reload()
  await expect(shown(page)).toHaveText(['Fiora', 'Itens em estoque'])
  // Outra pessoa na mesma aba começa do zero.
  await page.route('**/api/auth/me', (r) => r.fulfill({ json: session({ username: 'outra', features: ['StockView'] }) }))
  await page.reload()
  await expect(shown(page)).toHaveText(['Fiora', 'Itens em estoque'])
  expect(JSON.parse(await stored(page))).toEqual({ user: 'outra', stops: [{ href: '/Home' }, { href: '/Estoque/Itens' }] })
  let out = false
  await page.route('**/api/auth/me', (r) => out ? r.fulfill({ status: 401, json: {} }) : r.fulfill({ json: session({ username: 'outra', features: ['StockView'] }) }))
  await page.route('**/api/auth/logout', (r) => { out = true; return r.fulfill({ status: 204, body: '' }) })
  await page.getByRole('button', { name: 'Sair' }).click()
  await expect(page.getByRole('heading', { name: 'Entrar' })).toBeVisible()
  expect(await stored(page)).toBeNull()
})
