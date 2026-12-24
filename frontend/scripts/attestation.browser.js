// Execute com browser_run_code_unsafe do Playwright MCP (Chromium) e Vite na porta 5173.
async (page) => {
  const origin = 'http://127.0.0.1:5173'
  const context = await page.context().browser().newContext({
    viewport: { width: 1360, height: 880 }, reducedMotion: 'reduce',
  })
  try {
    const tab = await context.newPage()
    const invoice = { fornecedor: 'TESTE', numero: 1, serie: 1, cnpj: '12345678000195',
      emissao: '2026-10-01', situacao: 'Autorizada', valorTotal: 18.24, xml: 'PE5GZS8+' }
    let captures = 0
    await tab.route(origin + '/api/**', route => {
      const path = new URL(route.request().url()).pathname
      switch (path) {
        case '/api/auth/me':
          return route.fulfill({ json: { username: 'teste', name: 'Teste', admin: false, mustChangePassword: false, complete: false,
            features: ['InvoicesView', 'InvoicesEdit'], seesProducts: true, stocks: ['997'] } })
        case '/api/auth/csrf': return route.fulfill({ json: { token: 'teste' } })
        case '/api/autentique/registro': return route.fulfill({ status: 204 })
        case '/api/autentique/configuracao': return route.fulfill({ json: { signers: [], sandbox: true } })
        case '/api/notas-fiscais/captura':
          captures++
          return route.fulfill({ json: invoice })
        default: return route.abort()
      }
    })
    await tab.addInitScript(() => {
      window.showDirectoryPicker = () => navigator.storage.getDirectory()
      window.draws = 0
      const getContext = HTMLCanvasElement.prototype.getContext
      HTMLCanvasElement.prototype.getContext = function (...args) {
        if (this.closest('.nf-paper')) window.draws++
        return getContext.apply(this, args)
      }
    })
    await tab.goto(origin + '/NotasFiscais/Captura')
    await tab.locator('#nf-key').waitFor()
    const btn = name => tab.getByRole('button', { name, exact: true })
    const field = tab.locator('[data-field="ATESTO_1"]')
    const style = () => field.getAttribute('style')
    async function drag(target, dx, dy) {
      await target.scrollIntoViewIfNeeded()
      const box = await target.boundingBox()
      const x = box.x + box.width / 2, y = box.y + box.height / 2
      await tab.mouse.move(x, y)
      await tab.mouse.down()
      await tab.mouse.move(x + dx, y + dy, { steps: 8 })
      await tab.mouse.up()
    }

    for (const n of [1, 4]) {
      invoice.numero = n
      invoice.pdf = await tab.evaluate(async count => {
        const { PDFDocument } = await import('/node_modules/.vite/deps/pdf-lib.js')
        const doc = await PDFDocument.create()
        for (let i = 1; i <= count; i++) doc.addPage([595, 842]).drawText('TESTE ' + i)
        return btoa(String.fromCharCode(...await doc.save()))
      }, n)
      await tab.fill('#nf-key', String(n).repeat(44))
      await tab.keyboard.press('Enter')
      await field.waitFor()
      const draws = await tab.evaluate(() => window.draws)
      const original = await style()
      await drag(field, -40, -36)
      const moved = await style()
      await drag(field.locator('[data-edge=se]'), -18, -10)
      const resized = await style()
      if (original === moved || moved === resized) throw Error('Gesto ignorado')
      await btn('Desfazer').click()
      if (await style() !== moved) throw Error('Desfazer alterou o arraste')
      await btn('Refazer').click()
      if (await style() !== resized) throw Error('Refazer alterou a largura')
      if (await tab.evaluate(() => window.draws) !== draws) throw Error('PDF redesenhado ao editar')
      await btn('Cancelar').click()
      await btn('Retomar atestos').click()
      await field.waitFor()
      if (await style() !== resized) throw Error('Rascunho divergente')
      await btn('Confirmar e gerar atestos').click()
      await tab.getByText('Visualizar documento', { exact: true }).waitFor()
      const urls = await tab.evaluate(() => [...document.querySelectorAll('a[href^="blob:"]')].map(a => a.href))
      if (urls.length !== 3 || new Set(urls).size !== 2) throw Error('Prévias duplicadas')
      await btn('Cancelar').click()
      await tab.waitForFunction(() => !document.querySelector('.nf-paper'))
      if (tab.workers().length) throw Error('Worker ainda ativo após a confirmação')
    }
    if (captures !== 2) throw Error('A retomada fez nova captura')
    return { captures }
  } finally { await context.close() }
}
