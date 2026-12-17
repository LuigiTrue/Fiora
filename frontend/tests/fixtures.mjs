// Painel do Início com dados sintéticos: nomes e números inventados, nada do hospital.
const windows = [1, 2, 3, 4, 5, 6].map((month, i) => {
  const day = (n) => new Date(Date.UTC(2026, 0, 31 + n)).toISOString().slice(0, 10)
  return { month, from: day(i * 30), to: day(i * 30 + 29), products: [1, 2, 0, 0, 1, 0][i] }
})
export const panel = {
  today: '2026-01-31',
  freshness: {
    mirrorAt: '2026-01-31T15:00:00Z', consumptionThrough: '2026-01-30', coveredDays: 88, monthlyBasis: false,
    sectorFrom: '2025-08-01', sectorTo: '2026-01-01', unitMismatch: 1,
  },
  rules: { criticalDays: 15, urgentDays: 7, windowDays: 90, horizonDays: 180, slowCoverageDays: 180, slowWindowDays: 180, concentration: 0.9, expiryDays: 90 },
  kpis: { critical: 3, urgent: 1, rupture: 4, idleValue: 18450.5, idleItems: 4, idleUnpriced: 1, transfers: 3, transferProducts: 3 },
  critical: [
    { itemId: 1, code: '000123', name: 'Ampola de teste 10 mg/2 mL (M)', unit: 'AMP', category: 'Controlados', stock: 70, dailyAverage: 12.5,
      coverage: 5.6, ruptureOn: '2026-02-05', incoming: 0, nextDelivery: null, lateQuantity: 100, abc: 'A', xyz: 0, monthlyBasis: false },
    { itemId: 2, code: '000456', name: 'Solução de teste 0,9% bolsa 500 mL', unit: 'FR', category: 'Medicamentos e soluções farmacêuticas', stock: 900,
      dailyAverage: 85, coverage: 10.6, ruptureOn: '2026-02-10', incoming: 600, nextDelivery: '2026-02-06', lateQuantity: 0, abc: 'A', xyz: 1, monthlyBasis: false },
    { itemId: 3, code: '000789', name: 'Luva de teste tamanho M', unit: 'UN', category: 'Proteção e vestuário de segurança', stock: 140, dailyAverage: 10,
      coverage: 14, ruptureOn: null, incoming: 2000, nextDelivery: '2026-02-03', lateQuantity: 0, abc: 'B', xyz: null, monthlyBasis: true },
  ],
  rupture: [
    { itemId: 4, code: '001010', name: 'Equipo de teste para bomba', unit: 'UN', category: 'Dispositivos e insumos de hemodiálise', stock: 300, dailyRate: 12,
      ruptureOn: '2026-02-25', days: 25, month: 1, incoming: 0, lateQuantity: 0, abc: 'A', xyz: 1 },
    { itemId: 5, code: '001020', name: 'Seringa de teste 10 mL', unit: 'UN', category: 'Insumos médico-hospitalares', stock: 1200, dailyRate: 30,
      ruptureOn: '2026-03-12', days: 40, month: 2, incoming: 300, lateQuantity: 50, abc: 'B', xyz: 2 },
    { itemId: 6, code: '001030', name: 'Comprimido de teste 500 mg', unit: 'CP', category: 'Medicamento comum', stock: 2600, dailyRate: 48.4,
      ruptureOn: '2026-03-26', days: 54, month: 2, incoming: 0, lateQuantity: 0, abc: 'C', xyz: 2 },
    { itemId: 7, code: '001040', name: 'Fita de teste para autoclave', unit: 'RL', category: 'Esterilização e controle do processamento', stock: 61, dailyRate: 0.4,
      ruptureOn: '2026-06-20', days: 140, month: 5, incoming: 0, lateQuantity: 0, abc: null, xyz: null },
  ],
  ruptureWindows: windows,
  slow: [
    { itemId: 8, code: '002010', name: 'Cateter de teste 20G', unit: 'UN', category: 'Insumos médico-hospitalares', stock: 4200, value: 12600, partialValue: false,
      dailyAverage: 4, coverage: 1050, lastConsumption: '2026-01-29', expiringQuantity: 300, expiringValue: 900, nextExpiry: '2026-03-15', abc: 'B' },
    { itemId: 9, code: '002020', name: 'Avental de teste descartável', unit: 'UN', category: 'Proteção e vestuário de segurança', stock: 950, value: 5225.5, partialValue: true,
      dailyAverage: 0, coverage: null, lastConsumption: '2025-06-02', expiringQuantity: 0, expiringValue: null, nextExpiry: null, abc: 'C' },
    { itemId: 10, code: '002030', name: 'Frasco de teste 250 mL', unit: 'FR', category: 'Medicamentos e soluções farmacêuticas', stock: 75, value: 625, partialValue: false,
      dailyAverage: 0.3, coverage: 250, lastConsumption: '2026-01-12', expiringQuantity: 0, expiringValue: null, nextExpiry: null, abc: 'C' },
    { itemId: 11, code: '002040', name: 'Kit de teste para curativo', unit: 'KIT', category: 'Insumos médico-hospitalares', stock: 40, value: null, partialValue: true,
      dailyAverage: 0, coverage: null, lastConsumption: null, expiringQuantity: 0, expiringValue: null, nextExpiry: null, abc: null },
  ],
  transfers: [
    { itemId: 1, code: '000123', name: 'Ampola de teste 10 mg/2 mL (M)', unit: 'AMP', fromCode: '999', fromName: 'Estoque de teste 999', quantity: 10,
      toCode: '997', toName: 'Farmácia de teste 997', rule: 'Controlado', reason: 'Medicamento controlado: a guarda fica no 997.' },
    { itemId: 4, code: '001010', name: 'Equipo de teste para bomba', unit: 'UN', fromCode: '999', fromName: 'Estoque de teste 999', quantity: 150,
      toCode: '2390', toName: 'Estoque de teste da hemodiálise', rule: 'Consumo concentrado', reason: '95% do consumo de 6 meses é do setor HEMODIÁLISE DE TESTE.' },
    { itemId: 7, code: '001040', name: 'Fita de teste para autoclave', unit: 'RL', fromCode: '998', fromName: 'Estoque de teste 998', quantity: 12,
      toCode: '1055', toName: 'Estoque de teste da CME', rule: 'Tipo do produto', reason: 'Controle de esterilização: fica no estoque da CME.' },
  ],
}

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
      '/api/inicio/painel': panel,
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
