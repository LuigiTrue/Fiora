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
    await expect(page.locator('.inv-card')).toHaveCount(4)
    await expect(page.getByText('Histórico de consumo valorizado')).toBeVisible()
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
  await expect(page.getByText('Nenhuma notificação nesta sessão.')).toBeVisible()
  await page.keyboard.press('Escape')
  await page.route('**/api/auth/me', (r) =>
    r.fulfill({ json: { username: 'leitura', name: 'Leitura', canReadModules: false, roles: [] } }),
  )
  await page.goto('/Home')
  await expect(page.locator('.app-sidebar')).toBeVisible()
  await expect(page.locator('.app-sidebar')).not.toContainText('Notas fiscais')
  await expect(page.locator('.inv-card')).toHaveCount(0)
})

test('Indicadores e filtros no acompanhamento', async ({ page }) => {
  await page.goto('/NotasFiscais/Acompanhamento')
  await expect(page.getByText(/Nenhuma nota nesta seleção/)).toBeVisible()
  const rows = page.locator('.track-stats')
  const first = await rows.first().boundingBox()
  const next = await rows.last().boundingBox()
  expect(next.y).toBeGreaterThanOrEqual(first.y + first.height - 1)
  await page.getByRole('button', { name: 'Filtros', exact: true }).click()
  await expect(page.getByLabel('Período por')).toBeVisible()
  await page.setViewportSize({ width: 390, height: 844 })
  await expect(rows.first()).toBeHidden()
  await page.getByRole('button', { name: 'Ver indicadores financeiros e documentais' }).click()
  await expect(rows.first()).toBeVisible()
  expect(await page.evaluate(() => document.body.scrollWidth)).toBe(390)
})
