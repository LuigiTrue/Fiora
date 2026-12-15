export async function mockServices(page) {
  await page.route(/\/api\//, (route) => {
    const path = new URL(route.request().url()).pathname
    if (!path.startsWith('/api/')) return route.continue()
    const data = {
      '/api/auth/csrf': { token: 'local' },
      '/api/acompanhamento/painel': {
        metrics: ['all', 'open', 'late', 'urgent', 'sent', 'sentValue', 'openValue', 'review', 'slip', 'contract'].map(
          (id) => ({ id, label: id, value: 0, currency: id.endsWith('Value') }),
        ),
        rows: [], count: 0, page: 1, pages: 1, stale: 0, categories: [], priorities: [], suppliers: [], timeline: [],
        options: { critical: 3, high: 7, moderate: 15, lists: {}, revision: 1 },
      },
      '/api/auth/me': { username: 'teste', name: 'Fiora Teste', roles: ['Admin'], canReadModules: true },
      '/api/estoque/indicadores': {
        month: '2026-01-01',
        today: '2026-01-31',
        updated: '2026-01-31T15:00:00Z',
        criticalDays: 7,
        excessDays: 60,
        critical: 0,
        evaluable: 0,
        risk: 0,
        riskLots: 0,
        turnover: 1.5,
        accuracy: [{ month: '2026-01-01', percent: 98, checkedItems: 98, scope: 100, checks: 100 }],
        rows: [],
        categories: [],
      },
      '/api/estoque/consumo': {
        month: '2026-01-01',
        history: [],
        rows: { pageNumber: 1, pageSize: 25, totalCount: 0, items: [] },
      },
    }
    return route.fulfill({ status: data[path] ? 200 : 404, json: data[path] ?? {} })
  })
}
export const components = {
  buttons: '[data-testid="buttons"]',
  inputs: '[data-testid="inputs"]',
  selects: '[data-testid="selects"]',
  cards: '[data-testid="cards"]',
  table: '.data-table',
  sidebar: '.app-sidebar',
  badges: '[data-testid="badges"]',
}
