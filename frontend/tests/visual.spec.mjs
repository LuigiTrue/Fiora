import { test, expect } from '@playwright/test'
import { mockServices, components } from './fixtures.mjs'

test.beforeEach(async ({ page }) => {
  await mockServices(page)
})

test('Biblioteca Terracota', async ({ page }) => {
  await page.goto('/design-system')
  await expect(page.getByRole('heading', { name: 'Design System' })).toBeVisible()
  await page.evaluate(() => document.fonts.ready)
  await expect(page).toHaveScreenshot('library.png', { fullPage: true })
  for (const [name, selector] of Object.entries(components)) {
    await expect(page.locator(selector)).toHaveScreenshot(name + '.png')
  }
  await page.getByText('Abrir diálogo').click()
  await expect(page.getByRole('dialog')).toHaveScreenshot('dialog.png')
  await page.keyboard.press('Escape')
  await expect(page.getByText('Abrir diálogo')).toBeFocused()
})

test('Estados dos controles', async ({ page }) => {
  await page.goto('/design-system')
  const button = page.getByTestId('buttons').getByRole('button', { name: 'default' }).first()
  await button.hover()
  await expect(button).toHaveCSS('transform', 'matrix(1, 0, 0, 1, -1, -1)')
  await page.mouse.down()
  await expect(button).toHaveCSS('transform', 'matrix(1, 0, 0, 1, 1, 1)')
  await page.mouse.up()
  await expect(page.getByRole('button', { name: 'Salvando' })).toBeDisabled()
  await page.keyboard.press('Tab')
  await button.focus()
  await expect(button).toBeFocused()
  await page.getByPlaceholder('Nome do produto').fill('Teste')
  await page.getByRole('combobox', { name: 'Filtrar' }).click()
  await page.getByRole('option', { name: 'Regular' }).click()
  await expect(page.getByLabel('Situação')).toHaveValue('Regular')
})

for (const [width, height] of [
  [1366, 768],
  [1440, 900],
  [1920, 1080],
  [390, 844],
]) {
  test('Dashboard ' + width, async ({ page }) => {
    await page.setViewportSize({ width, height })
    await page.goto('/Home')
    await expect(page.locator('.hd-kpis .stat-card')).toHaveCount(4)
    await expect(page.getByRole('heading', { name: 'O que acaba nos próximos 15 dias?' })).toBeVisible()
    await page.evaluate(() => document.fonts.ready)
    await expect(page).toHaveScreenshot('dashboard-' + width + 'x' + height + '.png')
    expect(await page.evaluate(() => document.body.scrollWidth)).toBe(width)
    if (width === 1440) {
      await page.getByRole('button', { name: 'Recolher navegação' }).click()
      await expect(page.locator('.app-sidebar')).toHaveCSS('width', '76px')
      await page.keyboard.press('/')
      await expect(page.getByRole('dialog')).toBeVisible()
      await page.keyboard.press('Escape')
    }
    if (width === 390) {
      await page.getByRole('button', { name: 'Abrir menu' }).click()
      await expect(page.locator('.app-sidebar')).toBeVisible()
      await page.keyboard.press('Escape')
      await expect(page.locator('.app-sidebar')).not.toBeVisible()
    }
  })
}

test('Navegação entre módulos, perfil e permissões', async ({ page }) => {
  await page.goto('/Home')
  await page.getByRole('button', { name: 'Notas fiscais', exact: true }).click()
  await page.locator('.app-sidebar').getByText('Captura de Notas Fiscais').click()
  await expect(page).toHaveURL(/NotasFiscais\/Captura$/)
  await expect(page.getByLabel('Chave de acesso da NF-e')).toBeVisible()
  await page.getByRole('button', { name: 'Notificações' }).click()
  await expect(page.getByText('Sem novidade por aqui.')).toBeVisible()
  await page.keyboard.press('Escape')
  await page.route('**/api/auth/me', (r) =>
    r.fulfill({ json: { username: 'leitura', name: 'Leitura', canReadModules: false, roles: [] } }),
  )
  await page.goto('/Home')
  await expect(page.locator('.app-sidebar')).toBeVisible()
  await expect(page.locator('.app-sidebar')).not.toContainText('Notas fiscais')
  await expect(page.locator('.hd-kpis')).toHaveCount(0)
  await expect(page.getByText(/Seu perfil ainda não tem acesso aos indicadores de estoque/)).toBeVisible()
})

test('Painel do Início: atalhos e filtros', async ({ page }) => {
  await page.goto('/Home')
  await page.getByRole('link', { name: /Podem faltar em 6 meses/ }).click()
  await expect(page.getByRole('heading', { name: 'O que pode faltar nos próximos 6 meses?' })).toBeFocused()
  const rupture = page.getByRole('region', { name: 'Produtos com ruptura prevista em 6 meses' })
  await expect(rupture.locator('tbody tr')).toHaveCount(4)
  const second = page.getByRole('button', { name: /^Mês 2,/ })
  await second.click()
  await expect(second).toHaveAttribute('aria-pressed', 'true')
  await expect(rupture.locator('tbody tr')).toHaveCount(2)
  await page.getByRole('button', { name: 'Ver os 6 meses' }).click()
  await expect(rupture.locator('tbody tr')).toHaveCount(4)
  const critical = page.getByRole('region', { name: 'Produtos com cobertura abaixo de 15 dias' })
  await page.getByRole('combobox', { name: 'Filtrar faixa de cobertura' }).click()
  await page.getByRole('option', { name: /^Urgente/ }).click()
  await expect(critical.locator('tbody tr')).toHaveCount(1)
  await expect(critical.getByText('000123')).toBeVisible()
  const slow = page.getByRole('region', { name: 'Produtos parados em baixo giro' })
  await page.getByLabel('Valor mínimo (R$)').fill('1.000')
  await expect(slow.locator('tbody tr')).toHaveCount(2)
  await page.getByLabel('Valor mínimo (R$)').fill('abc')
  await expect(page.getByText(/Use só números/)).toBeVisible()
  await page.setViewportSize({ width: 390, height: 844 })
  await expect.poll(() => page.evaluate(() => document.body.scrollWidth)).toBe(390)
})

test('Ficha do produto: link, busca, filho e abas', async ({ page }) => {
  await page.goto('/Home')
  await page.getByRole('region', { name: 'Produtos com cobertura abaixo de 15 dias' }).getByRole('link', { name: 'Ampola de teste 10 mg/2 mL (M)' }).click()
  await expect(page).toHaveURL(/\/Estoque\/Produto\/000123$/)
  await expect(page.getByRole('heading', { level: 1, name: 'Ampola de teste 10 mg/2 mL (M)' })).toBeVisible()
  await expect(page.locator('.pd-status')).toContainText('Crítico')
  await expect(page.getByRole('listitem').filter({ hasText: 'Ruptura prevista' })).toContainText('25/02/2026')
  const search = page.getByRole('combobox', { name: 'Buscar produto pelo código ou nome' })
  await search.fill('fabricante')
  await expect(page.getByRole('option')).toHaveCount(3)
  await search.press('ArrowDown')
  await search.press('Enter')
  await expect(page).toHaveURL(/\/Estoque\/Produto\/000124$/)
  await expect(page.getByText(/filho deste mestre/)).toBeVisible()
  await page.getByRole('button', { name: 'Ver família' }).click()
  await expect(page.getByRole('tab', { name: 'Família' })).toHaveAttribute('aria-selected', 'true')
  await expect(page.locator('tr[data-highlight]')).toContainText('000124')
  for (const tab of ['Consumo', 'Estoque e lotes', 'Compras']) {
    await page.getByRole('tab', { name: tab }).click()
    await expect(page.getByRole('tabpanel')).toBeVisible()
  }
  await expect(page.getByRole('region', { name: 'Pedidos em aberto' }).locator('tbody tr')).toHaveCount(3)
  await page.goto('/Estoque/Produto/999999')
  await expect(page.getByRole('heading', { name: 'Produto não encontrado' })).toBeVisible()
  await page.setViewportSize({ width: 390, height: 844 })
  await page.goto('/Estoque/Produto/000123')
  await expect(page.getByRole('heading', { level: 1 })).toBeVisible()
  await expect.poll(() => page.evaluate(() => document.body.scrollWidth)).toBe(390)
})

test('Indicadores e filtros no acompanhamento', async ({ page }) => {
  await page.goto('/NotasFiscais/Acompanhamento')
  await expect(page.getByText(/Sem novidade: nenhum cartão na lista/)).toBeVisible()
  await expect(page.locator('.track-metric')).toHaveCount(4)
  await page.getByRole('button', { name: 'Filtros', exact: true }).click()
  await expect(page.getByLabel('Período por')).toBeVisible()
  await expect(page.getByLabel('O que falta')).toBeVisible()
  await page.getByRole('tab', { name: 'Análises' }).click()
  await expect(page.locator('.track-stat')).toHaveCount(4)
  await page.setViewportSize({ width: 390, height: 844 })
  // O menu lateral recolhe logo após o redimensionamento; mede depois que o layout assenta.
  await expect.poll(() => page.evaluate(() => document.body.scrollWidth)).toBe(390)
})

test('Tipos de produto: fila a confirmar, gravação e confirmação em lote', async ({ page }) => {
  await page.goto('/Configuracoes?aba=types')
  await expect(page.getByRole('heading', { name: 'Tipos de produto' })).toBeVisible()
  const list = page.getByRole('list', { name: 'Produtos e tipos' })
  // Fila inicial: só os produtos dos estoques da reposição com sugestão pelo nome ou sem sugestão.
  await expect(list.getByRole('listitem')).toHaveCount(3)
  const loose = list.getByRole('listitem').filter({ hasText: 'Produto de teste sem tipo' })
  await expect(loose.getByRole('combobox', { name: 'Espécie de Produto de teste sem tipo' })).toBeDisabled()
  await loose.getByRole('radio', { name: 'Material' }).click()
  await expect(loose).toContainText('Gravado por você')
  await expect(loose.getByRole('radio', { name: 'Material' })).toBeChecked()
  // Quem acabou de mudar continua na fila; a confirmação em lote leva só os que ainda têm sugestão a confirmar.
  await expect(list.getByRole('listitem')).toHaveCount(3)
  await page.getByRole('button', { name: 'Confirmar sugestões (2)' }).click()
  await page.getByRole('button', { name: 'Gravar 2' }).click()
  await expect(page.getByText('2 tipos gravados. Menos labuta na reposição.', { exact: true })).toBeVisible()
  await page.getByRole('combobox', { name: 'Mostrar produtos' }).click()
  await page.getByRole('option', { name: 'Fora da reposição' }).click()
  await expect(list.getByRole('listitem')).toHaveCount(2)
  await expect(list).toContainText('Controlado: fora da reposição')
  await expect(list).toContainText('Abastecimento direto no 997: fora da reposição')
  await page.getByRole('combobox', { name: 'Mostrar produtos' }).click()
  await page.getByRole('option', { name: 'Todos' }).click()
  await expect(list.getByRole('listitem')).toHaveCount(7)
  await page.getByRole('button', { name: 'Só os da reposição' }).click()
  await expect(list.getByRole('listitem')).toHaveCount(8)
  await page.setViewportSize({ width: 390, height: 844 })
  await expect.poll(() => page.evaluate(() => document.body.scrollWidth)).toBe(390)
})
