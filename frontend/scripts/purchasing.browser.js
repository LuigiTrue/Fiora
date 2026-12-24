// Com o Vite local ativo, execute este arquivo em browser_run_code_unsafe do Playwright MCP.
async (page) => {
  const session = { username: 'teste-compras', name: 'Teste de compras', admin: false, mustChangePassword: false, complete: true,
    features: ['PurchasingView', 'PurchasingEdit', 'PurchasingApprove'], seesProducts: true, stocks: ['997', '998'] }
  const browser = page.context().browser()
  for (const width of [1280, 390]) {
    const context = await browser.newContext({ viewport: { width, height: 844 }, reducedMotion: 'reduce' })
    try {
      const tab = await context.newPage()
      await tab.route('**/api/auth/me', route => route.fulfill({ json: session }))
      await tab.goto('http://localhost:5173/PedidoCompras?demonstracao=1')
      await tab.getByRole('tab', { name: 'Criar' }).click()
      const submit = tab.getByRole('button', { name: 'Criar pedido' })
      const warning = tab.getByRole('alertdialog', { name: 'Dados desatualizados' })
      const name = tab.getByLabel('Nome do pedido')
      const arrival = tab.getByLabel('Previsão de chegada dos produtos')
      const today = await arrival.getAttribute('min')
      const orderName = 'Reposição de teste'

      await submit.click()
      if (await warning.count() || await name.evaluate(el => el.validity.valid)) throw Error('O nome deve ser obrigatório.')
      await name.fill(orderName)
      await arrival.fill(today)
      await submit.click()
      await warning.getByText(/dados de estoque e consumo estão desatualizados/i).waitFor()
      await warning.getByRole('button', { name: 'Cancelar' }).click()
      await warning.waitFor({ state: 'hidden' })
      if (await name.inputValue() !== orderName || await arrival.inputValue() !== today) throw Error('Cancelamento perdeu o rascunho.')
      if (!await submit.evaluate(el => el === document.activeElement)) throw Error('O foco deve voltar ao botão de criação.')
      const saved = () => tab.evaluate(() => Object.values(JSON.parse(localStorage.getItem('fiora-vital.settings.v1.teste-compras/purchase-orders') ?? '{}')))
      if ((await saved()).length) throw Error('O cancelamento gravou um pedido.')

      await tab.getByRole('button', { name: 'Atualizar prévia de Estoque' }).click()
      await submit.click()
      await warning.getByText(/dados de consumo estão desatualizados/i).waitFor()
      await warning.screenshot({ path: '/tmp/pedido-compras-alerta-' + width + '.png', animations: 'disabled' })
      await warning.getByRole('button', { name: 'Continuar' }).click()
      await tab.getByRole('heading', { name: orderName, exact: true }).waitFor()
      if ((await saved()).filter(order => order.name === orderName).length !== 1) throw Error('A confirmação deve criar um pedido.')

      await tab.getByRole('tab', { name: 'Criar' }).click()
      await tab.getByRole('button', { name: 'Atualizar prévia de Consumo' }).click()
      await name.fill('Pedido com bases atuais')
      await arrival.fill(today)
      await submit.click()
      await tab.getByRole('heading', { name: 'Pedido com bases atuais', exact: true }).waitFor()
      if ((await saved()).filter(order => order.name === 'Pedido com bases atuais').length !== 1) throw Error('Falha na criação direta.')
    } finally {
      await context.close()
    }
  }
}
