// Painel do Início com dados sintéticos: nomes e números inventados, nada do hospital.
const windows = [1, 2, 3].map((month, i) => {
  const day = (n) => new Date(Date.UTC(2026, 0, 31 + n)).toISOString().slice(0, 10)
  return { month, from: day(i * 30), to: day(i * 30 + 29), products: [1, 2, 1][i] }
})
export const panel = {
  today: '2026-01-31',
  freshness: {
    mirrorAt: '2026-01-31T15:00:00Z', consumptionThrough: '2026-01-30', coveredDays: 88, monthlyBasis: false, coverageFrom: '2025-11-02', coverageTo: '2026-01-30',
    sectorFrom: '2025-08-01', sectorTo: '2026-01-01', unitMismatch: 1,
  },
  rules: { criticalDays: 15, urgentDays: 7, windowDays: 90, horizonDays: 90, slowCoverageDays: 180, slowWindowDays: 180, concentration: 0.9, expiryDays: 90, coverageDays: 90, recurringWeeks: 3 },
  kpis: { critical: 4, urgent: 2, rupture: 4, idleValue: 18450.5, idleItems: 4, idleUnpriced: 1, transfers: 3, transferProducts: 3, shared: 0 },
  critical: [
    { itemId: 21, kind: 'Medication', code: '000321', name: 'Antídoto de teste 1 g', unit: 'FA', category: 'Medicamentos e soluções farmacêuticas', stock: 0, dailyAverage: 0.1, coverage: 0,
      ruptureOn: '2026-01-31', abc: 'C', xyz: 2, monthlyBasis: false, urgent: true, reason: 'SemEstoque', activePeriods: 1, periods: 13, lastConsumption: '2025-12-02',
      minimum: null, minimumStock: null, kit: true },
    { itemId: 1, kind: 'Medication', code: '000123', name: 'Ampola de teste 10 mg/2 mL (M)', unit: 'AMP', category: 'Controlados', stock: 70, dailyAverage: 12.5,
      coverage: 5.6, ruptureOn: '2026-02-05', abc: 'A', xyz: 0, monthlyBasis: false, urgent: true, reason: 'Cobertura', activePeriods: 13, periods: 13,
      lastConsumption: '2026-01-30', minimum: 120, minimumStock: '997', kit: false },
    { itemId: 2, kind: 'Solution', code: '000456', name: 'Solução de teste 0,9% bolsa 500 mL', unit: 'FR', category: 'Medicamentos e soluções farmacêuticas', stock: 900,
      dailyAverage: 85, coverage: 10.6, ruptureOn: '2026-02-10', abc: 'A', xyz: 1, monthlyBasis: false, urgent: false, reason: 'Cobertura', activePeriods: 11, periods: 13,
      lastConsumption: '2026-01-28', minimum: null, minimumStock: null, kit: false },
    { itemId: 3, kind: 'Material', code: '000789', name: 'Luva de teste tamanho M', unit: 'UN', category: 'Proteção e vestuário de segurança', stock: 140, dailyAverage: 0.7,
      coverage: 210, ruptureOn: null, abc: 'B', xyz: null, monthlyBasis: false, urgent: false, reason: 'Minimo', activePeriods: 2, periods: 13,
      lastConsumption: '2026-01-20', minimum: 200, minimumStock: '997', kit: false },
  ],
  onDemand: [
    { itemId: 22, kind: 'Material', code: '000654', name: 'Lâmina de teste especial n.º 60', unit: 'UN', category: 'Insumos médico-hospitalares', stock: 1, dailyAverage: 0.1, coverage: 10,
      ruptureOn: null, abc: 'C', xyz: null, monthlyBasis: false, urgent: false, reason: null, activePeriods: 2, periods: 13, lastConsumption: '2026-01-25',
      minimum: null, minimumStock: null, kit: false },
    { itemId: 23, kind: null, code: '000655', name: 'Conector de teste para cateter', unit: 'UN', category: 'Insumos médico-hospitalares', stock: 0, dailyAverage: 0.2, coverage: 0,
      ruptureOn: '2026-01-31', abc: null, xyz: 0, monthlyBasis: false, urgent: false, reason: null, activePeriods: 2, periods: 13, lastConsumption: '2026-01-18',
      minimum: null, minimumStock: null, kit: false },
  ],
  rupture: [
    { itemId: 4, code: '001010', name: 'Equipo de teste para bomba', unit: 'UN', category: 'Dispositivos e insumos de hemodiálise', stock: 300, dailyRate: 12,
      ruptureOn: '2026-02-25', days: 25, month: 1, incoming: 0, lateQuantity: 0, abc: 'A', xyz: 1 },
    { itemId: 5, code: '001020', name: 'Seringa de teste 10 mL', unit: 'UN', category: 'Insumos médico-hospitalares', stock: 1200, dailyRate: 30,
      ruptureOn: '2026-03-12', days: 40, month: 2, incoming: 300, lateQuantity: 50, abc: 'B', xyz: 2 },
    { itemId: 6, code: '001030', name: 'Comprimido de teste 500 mg', unit: 'CP', category: 'Medicamento comum', stock: 2600, dailyRate: 48.4,
      ruptureOn: '2026-03-26', days: 54, month: 2, incoming: 0, lateQuantity: 0, abc: 'C', xyz: 2 },
    { itemId: 7, code: '001040', name: 'Fita de teste para autoclave', unit: 'RL', category: 'Esterilização e controle do processamento', stock: 30, dailyRate: 0.4,
      ruptureOn: '2026-04-16', days: 75, month: 3, incoming: 0, lateQuantity: 0, abc: null, xyz: null },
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

// Ficha do produto com dados sintéticos: família de teste (mestre 000123 e dois filhos), números inventados.
const plus = (iso, n) => new Date(Date.parse(iso + 'T00:00:00Z') + n * 864e5).toISOString().slice(0, 10)
const members = [
  { itemId: 1, code: '000123', name: 'Ampola de teste 10 mg/2 mL (M)', unit: 'AMP', active: true, isMaster: true },
  { itemId: 12, code: '000124', name: 'Ampola de teste 10 mg/2 mL fabricante A', unit: 'AMP', active: true, isMaster: false },
  { itemId: 13, code: '000125', name: 'Ampola de teste 10 mg/2 mL fabricante B', unit: 'AMP', active: false, isMaster: false },
]
/** Simulação igual à do servidor (FEFO, chegadas no dia, vencimento no dia seguinte à validade) só para a curva ficar coerente. */
// Chegou em NF sem entrada no sistema: um dos críticos e um produto que não está na lista.
const awaitingEntry = { readAt: '2026-01-31T11:30:00Z', rows: [
  { itemId: 2, code: '000456', name: 'Solução de teste 0,9% bolsa 500 mL', unit: 'FR', invoice: '4521', supplier: 'Fornecedor de teste A', quantity: 600, receivedOn: '2026-01-29' },
  { itemId: 99, code: '000999', name: 'Produto de teste fora da lista', unit: 'UN', invoice: '4521', supplier: 'Fornecedor de teste A', quantity: 10, receivedOn: '2026-01-29' },
] }

function simulate(today, lots, arrivals, rate, horizon = 90) {
  const stock = lots.map((l) => ({ ...l }))
  const points = []
  const events = []
  let rupture = null
  for (let i = 0; i < horizon; i++) {
    const date = plus(today, i)
    for (const a of arrivals.filter((x) => x.date === date)) {
      stock.push({ quantity: a.quantity, expiry: '9999-12-31' })
      events.push({ date, kind: 'Chegada', quantity: a.quantity, reference: a.reference })
    }
    stock.sort((a, b) => a.expiry.localeCompare(b.expiry))
    const lost = stock.filter((l) => l.expiry < date).reduce((sum, l) => sum + l.quantity, 0)
    if (lost > 0) events.push({ date, kind: 'Vencimento', quantity: Math.round(lost * 10) / 10, reference: null })
    let need = rate
    for (const lot of stock.filter((l) => l.expiry >= date)) {
      const take = Math.min(lot.quantity, need)
      lot.quantity -= take
      need -= take
    }
    for (let j = stock.length - 1; j >= 0; j--) if (stock[j].quantity <= 0 || stock[j].expiry < date) stock.splice(j, 1)
    if (need > 0 && !rupture) {
      rupture = date
      events.push({ date, kind: 'Ruptura', quantity: Math.round(need * 10) / 10, reference: null })
    }
    points.push({ date, stock: Math.round(stock.reduce((sum, l) => sum + l.quantity, 0) * 10) / 10 })
  }
  return { points, events, rupture }
}

export function productSheet(highlight = null) {
  const today = '2026-01-31'
  const lots = [
    { code: '000124', batch: 'T-0001', location: '999', locationName: 'Estoque de teste 999', quantity: 25, expiry: '2026-02-02' },
    { code: '000123', batch: 'T-0002', location: '997', locationName: 'Farmácia de teste 997', quantity: 40, expiry: '2026-02-20' },
    { code: '000124', batch: 'T-0003', location: '999', locationName: 'Estoque de teste 999', quantity: 10, expiry: '2026-12-31' },
    { code: '000123', batch: 'T-0004', location: '997', locationName: 'Farmácia de teste 997', quantity: 20, expiry: '2027-06-30' },
  ]
  const rate = 7.4
  const projection = simulate(today, lots, [
    { date: '2026-02-06', quantity: 100, reference: '7007' },
    { date: '2026-04-15', quantity: 150, reference: '7011' },
  ], rate)
  const lotRows = [...lots.map((l) => {
    const days = Math.round((Date.parse(l.expiry) - Date.parse(today)) / 864e5)
    return { ...l, days, state: days < 0 ? 'Vencido' : days <= 90 ? 'VenceEmBreve' : 'Valido', atRisk: l.batch === 'T-0001' ? 10 : 0 }
  }), { code: '000123', batch: 'T-0099', location: '996', locationName: 'Estoque de teste 996', quantity: 3, expiry: '2026-01-10', days: -21, state: 'Vencido', atRisk: 0 },
  { code: '000123', batch: 'SEM LOTE', location: '3001', locationName: 'Carrinho de teste', quantity: 5, expiry: null, days: null, state: 'SemValidade', atRisk: 0 }]
  const monthly = [182, 190, null, 201, 196, 210, 205, 214, 220, 0, 231, 118]
  return {
    today,
    product: { itemId: 1, code: '000123', name: 'Ampola de teste 10 mg/2 mL (M)', unit: 'AMP', category: 'Controlados', active: true, abc: 'A', xyz: 0, hasChildren: true },
    highlight,
    status: 'Critico',
    rules: { defaultStock: '997', defaultStockName: 'Farmácia de teste 997', directTo997: true, minimum: 120, minimumStock: '997', maximum: 600, pack: 50,
      section: 'Medicamentos', sourceUnit: 'CX', targetUnit: 'AMP', factor: 50, milliliters: 2, stocks: [{ code: '997', name: 'Farmácia de teste 997' }] },
    kpis: { shared: false, total: 100, usable: 95, average90: 7, average30: 7.4, rate, monthlyBasis: false, coverage: 13.57, ruptureOn: projection.rupture, value: 232.5,
      recurring: true, activePeriods: 13, periods: 13, averageThrough: null,
      partialValue: true, lastPurchase: { unitPrice: 2.6, on: '2026-01-21', code: '000124', supplier: 'Fornecedor de teste A', unit: 'AMP' } },
    family: {
      members: [
        { ...members[0], stock: 65, usable: 60, consumption: 315, share: 0.5, lastPurchase: { unitPrice: 2.4, on: '2025-11-03', code: '000123', supplier: 'Fornecedor de teste B', unit: 'AMP' } },
        { ...members[1], stock: 35, usable: 35, consumption: 220.5, share: 0.35, lastPurchase: { unitPrice: 2.6, on: '2026-01-21', code: '000124', supplier: 'Fornecedor de teste A', unit: 'AMP' } },
        { ...members[2], stock: 0, usable: 0, consumption: 94.5, share: 0.15, lastPurchase: null },
      ],
      shareDays: 90, shareMonthly: false,
      suggestions: [{ itemId: 14, code: '000126', name: 'Ampola de teste 10 mg/2 mL fabricante C', unit: 'AMP', masterItemId: 1, masterCode: '000123',
        masterName: 'Ampola de teste 10 mg/2 mL (M)', high: true, evidence: 'Mesma descrição sem o (M), mesma dose e mesma unidade.' }],
    },
    locations: [
      { code: '997', name: 'Farmácia de teste 997', role: 'Compras', counts: true, quantity: 60, expired: 0 },
      { code: '999', name: 'Estoque de teste 999', role: 'Compras', counts: true, quantity: 35, expired: 0 },
      { code: '3001', name: 'Carrinho de teste', role: null, counts: false, quantity: 5, expired: 0 },
      { code: '996', name: 'Estoque de teste 996', role: 'Compras', counts: true, quantity: 0, expired: 3 },
    ],
    lots: lotRows.sort((a, b) => (a.expiry ?? '9999').localeCompare(b.expiry ?? '9999')),
    consumption: {
      months: monthly.map((quantity, i) => ({ month: i < 11 ? `2025-${String(i + 2).padStart(2, '0')}-01` : '2026-01-01', quantity, complete: i < 11 })),
      monthlyAverage: 184.9,
      trend: { direction: 'Alta', slope: 4.1, percent: 0.021, from: '2025-02-01', fromValue: 180.2, to: '2025-12-01', toValue: 221.3 },
      days: Array.from({ length: 60 }, (_, i) => ({ date: plus('2025-12-02', i), quantity: i % 13 === 6 ? null : [6, 8, 7, 9, 5, 11, 7, 6, 8][i % 9] })),
      dailyAverage: 7.3,
      sectors: [
        { code: '1201', name: 'UTI de teste', quantity: 610, share: 0.55 },
        { code: '1202', name: 'Centro cirúrgico de teste', quantity: 300, share: 0.27 },
        { code: '1203', name: 'Pronto atendimento de teste', quantity: 140, share: 0.13 },
        { code: '1204', name: 'Enfermaria de teste', quantity: 56, share: 0.05 },
      ],
      sectorFrom: '2025-08-01', sectorTo: '2026-01-01',
    },
    projection: { available: true, rate, level: Math.round(rate * 15 * 10) / 10, ruptureOn: projection.rupture, points: projection.points, events: projection.events },
    purchases: {
      orders: [
        { number: '7003', code: '000124', supplier: 'Fornecedor de teste A', quantity: 80, received: 50, remaining: 30, expected: '2026-01-20', deadline: null, late: true },
        { number: '7007', code: '000123', supplier: 'Fornecedor de teste B', quantity: 100, received: 0, remaining: 100, expected: '2026-02-06', deadline: null, late: false },
        { number: '7011', code: '000123', supplier: 'Fornecedor de teste B', quantity: 150, received: 0, remaining: 150, expected: '2026-04-15', deadline: null, late: false },
      ],
      requests: [
        { request: 'PED-0042', reference: '2026-01-15', code: '000123', quantity: 200, state: 'AprovadoSemSc' },
        { request: 'PED-0045', reference: '2026-01-29', code: '000124', quantity: null, state: 'EmElaboracao' },
      ],
      entries: [
        { date: '2026-01-21', code: '000124', supplier: 'Fornecedor de teste A', invoice: '100234', quantity: 50, unit: 'AMP', unitPrice: 2.6, total: 130 },
        { date: '2025-12-12', code: '000124', supplier: 'Fornecedor de teste A', invoice: '100101', quantity: 2, unit: 'CX', unitPrice: 120, total: 240 },
        { date: '2025-11-03', code: '000123', supplier: 'Fornecedor de teste B', invoice: '99871', quantity: 200, unit: 'AMP', unitPrice: 2.4, total: 480 },
        { date: '2025-08-19', code: '000123', supplier: 'Fornecedor de teste B', invoice: '99010', quantity: 150, unit: 'AMP', unitPrice: 2.35, total: 352.5 },
      ],
      prices: { average: 2.45, last: 2.6, lastOn: '2026-01-21', previous: 2.4, previousOn: '2025-11-03', variation: 0.0612, entries: 3 },
    },
    alerts: [
      { kind: 'Cobertura', level: 'Critico', quantity: 13.6, value: null, date: projection.rupture, count: null, reference: null, target: null, detail: null },
      { kind: 'EntregaVencida', level: 'Atencao', quantity: 30, value: null, date: '2026-01-20', count: 1, reference: '7003', target: null, detail: null },
      { kind: 'Transferencia', level: 'Atencao', quantity: 35, value: null, date: null, count: null, reference: '999', target: '997 · Farmácia de teste 997', detail: 'Medicamento controlado: a guarda fica no 997.' },
      { kind: 'Validade', level: 'Atencao', quantity: 10, value: 24, date: '2026-02-02', count: 1, reference: null, target: null, detail: null },
      { kind: 'LoteVencido', level: 'Atencao', quantity: 3, value: null, date: null, count: 1, reference: null, target: null, detail: null },
      { kind: 'UnidadeEntrada', level: 'Informativo', quantity: null, value: null, date: '2025-12-12', count: null, reference: 'CX', target: null, detail: 'AMP' },
      { kind: 'ValorParcial', level: 'Informativo', quantity: null, value: null, date: null, count: null, reference: null, target: null, detail: null },
      { kind: 'Sugestoes', level: 'Informativo', quantity: null, value: null, date: null, count: 1, reference: null, target: null, detail: null },
    ],
    thresholds: panel.rules,
    freshness: panel.freshness,
    editable: true,
  }
}
export const productHits = [...members, { itemId: 14, code: '000126', name: 'Ampola de teste 10 mg/2 mL fabricante C', unit: 'AMP', active: true },
  { itemId: 2, code: '000456', name: 'Solução de teste 0,9% bolsa 500 mL', unit: 'FR', active: true }]
  .map((m) => ({ itemId: m.itemId, code: m.code, name: m.name, unit: m.unit, active: m.active,
    masterCode: m.isMaster === false ? '000123' : null, masterName: m.isMaster === false ? members[0].name : null }))

const plain = (text) => text.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase()

// Catálogo de Configurações com dados sintéticos: um produto de cada situação e outros 41 iguais, para a lista chegar em duas partes.
// Tipos 1 a 3 e espécies 1 a 5 são os do sistema, como no banco.
const catalogRow = (n, code, name, extra = {}) => ({ itemId: 700 + n, code, name, unit: 'UN', active: true, typeId: 3, species: [], basis: 'Saved', review: false, family: null,
  criticality: null, restock: 'Automatic', defaultStock: '997', stocks: ['997'], excluded: false, alerts: 0, ...extra })
export const catalogProducts = [
  catalogRow(1, '000123', 'Ampola de teste 10 mg/2 mL (M)', { unit: 'AMP', typeId: 1, species: [2, 6, 7], basis: 'Saved', criticality: 2, alerts: 1, stocks: ['997', '1055'] }),
  catalogRow(2, '000456', 'Avental de teste', { defaultStock: null, stocks: [], alerts: 1 }),
  catalogRow(3, '003010', 'Ampola de teste controlada 10 mg', { unit: 'AMP', typeId: 1, species: [1], basis: 'Species', family: 'PSICOTRÓPICOS', excluded: true }),
  catalogRow(4, '003020', 'Comprimido de teste 500 mg', { unit: 'CP', typeId: 1, basis: 'Name' }),
  catalogRow(5, '003030', 'Solução de teste 0,9% bolsa 500 mL', { unit: 'FR', typeId: 2, basis: 'Name', stocks: ['997', '1059'] }),
  catalogRow(6, '003040', 'Produto de teste sem tipo', { typeId: null, basis: 'None' }),
  ...Array.from({ length: 41 }, (_, i) => catalogRow(i + 7, String(5000 + i).padStart(6, '0'), `Produto de teste ${String(i + 1).padStart(2, '0')}`)),
].map((p) => ({ ...p, review: p.typeId != null && p.basis === 'Name' }))
const speciesRow = (id, name, groupId, extra = {}) => ({ id, name, groupId, inReplenishment: true, active: true, system: id <= 5, ...extra })
export const catalogTerms = {
  types: [[1, 'Medicamento', false], [2, 'Soro', false], [3, 'Material', true]].map(([id, name, warehouse]) => ({ id, name, warehouse, active: true, system: true })),
  species: [speciesRow(1, 'Controlado', 1, { inReplenishment: false }), speciesRow(2, 'Antibiótico', 2), speciesRow(3, 'Antifúngico', 2), speciesRow(4, 'Antiviral', 2),
    speciesRow(5, 'Alta vigilância', 1), speciesRow(6, 'Uso oral', 3), speciesRow(7, 'Refrigerado', null)],
  groups: [{ id: 1, name: 'Controle' }, { id: 2, name: 'Ação' }, { id: 3, name: 'Via de uso' }],
}
/** O catálogo como a API devolve: filtra, recorta, grava e desfaz em memória. */
function catalogApi() {
  let products = catalogProducts, { types, species, groups } = catalogTerms
  const count = (ok) => products.filter(ok).length
  const show = { Review: (p) => p.review, NoType: (p) => p.typeId == null, Alert: (p) => p.alerts > 0, Excluded: (p) => p.excluded, Saved: (p) => p.basis === 'Saved' }
  const put = (id, change) => { products = products.map((p) => p.itemId === id ? { ...p, ...change } : p) }
  const saved = (change) => ({ ...change, basis: 'Saved', review: false })
  const effect = ({ itemIds, action, typeId, species: ids = [], restock }) => {
    const result = { changed: 0, same: 0, noType: 0, confirmed: 0, undo: null }, writes = []
    for (const p of products.filter((p) => itemIds.includes(p.itemId))) {
      const next = action === 'SetType' ? { typeId } : action === 'SetRestock' ? { restock } : action === 'AddSpecies' ? { species: [...new Set([...p.species, ...ids])] }
        : action === 'RemoveSpecies' ? { species: p.species.filter((id) => !ids.includes(id)) } : {}
      const same = Object.entries(next).every(([key, value]) => JSON.stringify(p[key]) === JSON.stringify(value)) && (action !== 'Confirm' && action !== 'SetType' || p.basis === 'Saved')
      if (same) result.same++
      else if (p.typeId == null && action !== 'SetType' && action !== 'SetRestock') result.noType++
      else { result.changed++; if (p.basis !== 'Saved') result.confirmed++; writes.push([p, action === 'SetRestock' ? next : saved(next)]) }
    }
    return { result, writes }
  }
  return (rest, query, input, method) => {
    if (rest === 'classificacao') return { types: types.map((t) => ({ ...t, products: count((p) => p.typeId === t.id) })), species: species.map((s) => ({ ...s, products: count((p) => p.species.includes(s.id)) })), groups,
      counts: { products: products.length, review: count(show.Review), noType: count(show.NoType), alerts: count(show.Alert) }, editable: true, termsEditable: true, criticalityEditable: true, typeRequired: false }
    if (rest === 'produtos') {
      const wanted = query.getAll('especie').map(Number), group = (id) => species.find((s) => s.id === id)?.groupId ?? null
      const rows = products.filter((p) => plain(p.code + ' ' + p.name).includes(plain(query.get('busca') ?? '')) && (!query.get('tipo') || p.typeId === Number(query.get('tipo')))
        && (!query.get('situacao') || show[query.get('situacao')](p)) && (!query.get('criticidade') || p.criticality === Number(query.get('criticidade')))
        && (!query.get('reposicao') || p.restock === query.get('reposicao')) && (query.get('semEspecie') !== 'true' || !p.species.length)
        && (!query.get('estoque') || (query.get('estoque') === 'reposicao' ? p.stocks.some((c) => ['997', '998', '1059'].includes(c)) : p.stocks.includes(query.get('estoque'))))
        && wanted.every((id) => wanted.some((other) => group(other) === group(id) && p.species.includes(other))))
      return { products: rows.slice(0, Number(query.get('limite'))), total: rows.length, codes: rows.map((p) => p.code), itemIds: rows.map((p) => p.itemId) }
    }
    if (rest === 'produtos/lote/previa') return effect(input).result
    if (rest === 'produtos/lote') {
      const { result, writes } = effect(input)
      for (const [p, change] of writes) put(p.itemId, change)
      return { ...result, undo: { at: '2026-01-31T15:00:00Z', restock: input.restock, products: writes.map(([p]) => ({ itemId: p.itemId, typeId: p.basis === 'Saved' ? p.typeId : null, species: p.species, restock: p.restock })) } }
    }
    if (rest === 'produtos/lote/desfazer') {
      for (const before of input.products) put(before.itemId, input.restock ? { restock: before.restock } : before.typeId == null ? catalogProducts.find((p) => p.itemId === before.itemId) : { typeId: before.typeId, species: before.species })
      return { restored: input.products.length, kept: 0 }
    }
    if (rest.startsWith('produtos/')) {
      if (method === 'POST') {
        put(Number(rest.slice(9)), saved({ typeId: input.typeId, species: input.species, restock: input.restock, defaultStock: input.settings.defaultStock, stocks: input.settings.stocks,
          ...(input.criticality && { criticality: input.criticality.criticality ?? null }) }))
        return null
      }
      const p = products.find((p) => p.code === decodeURIComponent(rest.slice(9)))
      return p && { product: p, balance: 120, stockValue: 240, directTo997: false, suggested: { typeId: p.typeId, species: [], basis: 'Species' }, masterCode: null, masterName: null, criticalityVersion: p.criticality == null ? 0 : 1,
        issues: p.alerts ? [p.defaultStock ? 'Abaixo do mínimo em todos os estoques: 70 de 100 UN.' : 'Selecione o estoque padrão para incluir o produto na reposição.'] : [],
        classifiedAt: p.basis === 'Saved' ? '2026-01-20T14:00:00Z' : null, classifiedBy: p.basis === 'Saved' ? 'outra' : null,
        settings: { version: 0, sourceUnit: null, targetUnit: null, factor: 1, minimum: null, minimumLocationId: null, priceFactor: 1, directTo997: null, defaultStock: p.defaultStock, catalogVersion: 1, stocks: p.stocks, defaultElsewhere: false, minimumElsewhere: false } }
    }
    if (rest === 'grupos/ordem') { groups = input.ids.map((id) => groups.find((g) => g.id === id)); return null }
    const [kind, id, remove] = rest.split('/')
    if (!['tipos', 'especies', 'grupos'].includes(kind)) return undefined
    const list = { tipos: types, especies: species, grupos: groups }[kind]
    const next = id ? Number(id) : Math.max(...list.map((t) => t.id)) + 1
    const rows = remove ? list.filter((t) => t.id !== next) : id ? list.map((t) => t.id === next ? { ...t, ...input } : t) : [...list, { system: false, ...input, id: next }]
    if (kind === 'tipos') types = rows; else if (kind === 'especies') species = rows; else groups = rows
    return remove ? null : { id: next }
  }
}
const site = (id, code, name, role, extra = {}) => ({ id, code, name, purchaseRole: role, roleSaved: role != null, products: 3, suggestedRole: null, similar: [], linked: 0, sectorOrders: 0, suggestionReason: null, ...extra })
export const settingsSites = [site(1, '997', 'Farmácia de teste', 0, { linked: 45 }), site(2, '1055', 'CME de teste', 0, { linked: 50, sectorOrders: 1 }), site(3, '990', 'Carrinho de teste', null)]
const linkedProducts = Array.from({ length: 50 }, (_, i) => ({ itemId: 800 + i, code: String(8000 + i).padStart(6, '0'), name: `Vinculado de teste ${String(i + 1).padStart(2, '0')}`,
  unit: 'UN', linked: true, isDefault: i === 0, sectorOrder: i === 1, inherited: false, balance: i, hint: null }))
const looseProducts = Array.from({ length: 3 }, (_, i) => ({ itemId: 900 + i, code: String(9000 + i).padStart(6, '0'), name: `Solto de teste ${i + 1}`,
  unit: 'UN', linked: false, isDefault: false, sectorOrder: false, inherited: false, balance: 5, hint: 'Tem saldo neste estoque.' }))

// Reposição diária com dados sintéticos: nomes inventados, uma situação de cada (do 1059, da CAF, do Almoxarifado, parcial,
// sem saldo, sem tipo, já separado, abastecido).
const lot = (batch, expiry, quantity) => ({ batch, expiry, quantity })
const line = (source, lots, pick = null, quantity) => ({ source, quantity: quantity ?? lots.reduce((sum, l) => sum + l.quantity, 0), lots, pick })
const daily = (itemId, code, name, unit, kind, status, [usable, rate, need], lines = [], extra = {}) => ({
  itemId, code, name, unit, kind, review: false, usable, daily: rate, annual: rate, recent: rate, minimum: null, target: rate == null ? 0 : rate * 2,
  need, coverage: rate ? Math.round((usable / rate) * 10) / 10 : null, status, lines, shortfall: 0, unitMismatch: false, expiresBy: null, ...extra,
})
export const dailyPlan = {
  today: '2026-12-19', mirrorAt: '2026-12-19T12:00:00Z', coverageDays: 2,
  consumption: { from: '2025-12-01', through: '2026-11-30', months: 12, recentMonths: 3, partialMonths: 0 },
  controlled: 2, direct: 1, editable: true,
  sites: [
    { code: '997', products: [
      daily(41, '004010', 'Frasco de teste 250 mL', 'FR', 'Medication', 'NoStock', [0, 3, 6], [], { shortfall: 6 }),
      daily(42, '004020', 'Seringa de teste 10 mL', 'UN', 'Material', 'Partial', [0, 50, 100], [line('1059', [lot('SR-1', '2027-08-01', 60)])], { shortfall: 40 }),
      daily(43, '004030', 'Comprimido de teste 500 mg', 'CP', 'Medication', 'Replenish', [10, 30, 50],
        [line('1059', [lot('C-11', '2027-01-15', 20)]), line('999', [lot('C-12', '2027-03-01', 30)])]),
      daily(44, '004040', 'Luva de teste tamanho M', 'UN', 'Material', 'Replenish', [0, 40, 80], [line('996', [lot('SEM LOTE', '9999-12-31', 80)])]),
      daily(45, '004050', 'Produto de teste sem tipo', 'UN', null, 'Replenish', [0, 5, 10], [line('1059', [lot('X-1', '2027-04-30', 4)]), line(null, [], null, 6)], { review: true }),
      daily(46, '004060', 'Ampola de teste 10 mg/2 mL', 'AMP', 'Medication', 'Replenish', [4, 5, 6],
        [line('1059', [lot('L-A01', '2027-02-10', 2), lot('L-A02', '2027-05-20', 4)])], { expiresBy: '2026-12-21' }),
      daily(47, '004070', 'Solução de teste 0,9% bolsa 100 mL', 'FR', 'Solution', 'Replenish', [2, 12, 22], [line('1059', [lot('S-01', '2027-06-30', 22)])]),
      daily(48, '004080', 'Comprimido de teste 20 mg', 'CP', 'Medication', 'Separated', [0, 5, 10],
        [line('1059', [lot('B-7', '2027-09-10', 10)], { id: '00000000-0000-4000-8000-000000000048', at: '2026-12-19T12:10:00Z', actor: 'colega' })]),
      daily(49, '004090', 'Pomada de teste 30 g', 'TB', 'Medication', 'Stocked', [12, 1, 0]),
      daily(50, '004100', 'Colírio de teste 5 mL', 'FR', 'Medication', 'NoConsumption', [3, null, 0]),
    ] },
    { code: '998', products: [
      daily(46, '004060', 'Ampola de teste 10 mg/2 mL', 'AMP', 'Medication', 'Replenish', [0, 2, 4], [line('1059', [lot('L-A01', '2027-02-10', 4)])]),
      daily(51, '004110', 'Fio de sutura de teste 3-0', 'UN', 'Material', 'Replenish', [2, 7, 12], [line('996', [lot('FS-3', '2028-01-31', 12)])]),
      daily(52, '004120', 'Solução de teste 0,9% bolsa 500 mL', 'FR', 'Solution', 'Stocked', [30, 8, 0]),
    ] },
  ],
}
// Pedido do 1059 com dados sintéticos: a necessidade acompanha a cobertura pedida (`dias`), como no servidor.
const hubItem = (itemId, code, name, unit, kind, usable, rate, source, supply = [], extra = {}) => (days) => {
  const target = rate == null ? 0 : rate * days
  const need = Math.max(0, target - usable)
  let left = need
  const lots = []
  for (const [batch, expiry, available] of supply) {
    if (left <= 0) break
    const take = Math.min(left, available)
    lots.push(lot(batch, expiry, take))
    left -= take
  }
  const lines = need === 0 ? [] : source === null ? [line(null, [], null, need)] : lots.length ? [line(source, lots)] : []
  const shortfall = source === null ? 0 : left
  const status = rate == null ? 'NoConsumption' : need === 0 ? 'Stocked' : shortfall === 0 ? 'Replenish' : lots.length ? 'Partial' : 'NoStock'
  return daily(itemId, code, name, unit, kind, status, [usable, rate, need], lines, { target, shortfall, review: source === null, ...extra })
}
const hubItems = [
  hubItem(43, '004030', 'Comprimido de teste 500 mg', 'CP', 'Medication', 40, 30, '999', [['C-12', '2027-03-01', 120], ['C-13', '2027-06-15', 400]]),
  hubItem(46, '004060', 'Ampola de teste 10 mg/2 mL', 'AMP', 'Medication', 6, 7, '999', [['A-31', '2027-01-31', 25]], { expiresBy: '2026-12-22' }),
  hubItem(41, '004010', 'Frasco de teste 250 mL', 'FR', 'Medication', 0, 3, '999'),
  hubItem(47, '004070', 'Solução de teste 0,9% bolsa 100 mL', 'FR', 'Solution', 30, 14, '999', [['S-05', '2027-04-30', 600]]),
  hubItem(44, '004040', 'Luva de teste tamanho M', 'UN', 'Material', 100, 40, '996', [['SEM LOTE', '9999-12-31', 5000]]),
  hubItem(42, '004020', 'Seringa de teste 10 mL', 'UN', 'Material', 60, 50, '996', [['SR-2', '2027-10-01', 5000]]),
  hubItem(45, '004050', 'Produto de teste sem tipo', 'UN', null, 0, 5, null),
  hubItem(49, '004090', 'Pomada de teste 30 g', 'TB', 'Medication', 20, 1, '999'),
  hubItem(50, '004100', 'Colírio de teste 5 mL', 'FR', 'Medication', 3, null, '999'),
]
export const hubPlan = (days = 7) => ({
  today: '2026-12-19', mirrorAt: '2026-12-19T12:00:00Z', coverageDays: days, consumption: dailyPlan.consumption,
  controlled: 2, direct: 1, editable: true, products: hubItems.map(item => item(days)),
})

// Indicadores sintéticos: faixas por tipo nos três estoques, 14 dias de espelho (um sem espelho) e as prioridades da lista do dia.
const bands = (kind, empty, critical, attention, regular, noConsumption) => ({ kind, empty, critical, attention, regular, noConsumption })
const historyDays = Array.from({ length: 14 }, (_, i) => `2026-12-${String(6 + i).padStart(2, '0')}`)
const series = {
  '997': { products: 68, stocked: [50, 52, 49, 54, 55, null, 53, 57, 51, 56, 58, 55, 57, 56], hub: [6, 8, 5, 7, 9, 3, 7, 6, 8, 7, 5, 9, 6, 0],
    suppliers: [2, 3, 1, 2, 4, 0, 2, 3, 1, 2, 3, 2, 4, 0] },
  '998': { products: 20, stocked: [15, 16, 14, 16, 17, null, 16, 17, 15, 16, 18, 17, 16, 16], hub: [1, 2, 1, 0, 2, 0, 1, 2, 1, 1, 0, 2, 1, 0],
    suppliers: [1, 0, 1, 1, 0, 0, 1, 0, 1, 0, 1, 1, 0, 0] },
}
const rank = { NoStock: 0, Partial: 1, Replenish: 2 }
export const indicators = {
  today: '2026-12-19', mirrorAt: '2026-12-19T12:00:00Z', historyDays: 14,
  stocks: [
    { site: '997', criticalBelow: 1, regularFrom: 2, kinds: [bands('Medication', 1, 2, 3, 30, 5), bands('Solution', 0, 1, 1, 8, 0), bands('Material', 1, 1, 2, 18, 1)] },
    { site: '998', criticalBelow: 1, regularFrom: 2, kinds: [bands('Medication', 0, 1, 1, 6, 0), bands('Solution', 0, 0, 0, 4, 1), bands('Material', 0, 1, 1, 6, 0)] },
    { site: '1059', criticalBelow: 2, regularFrom: 7, kinds: [bands('Medication', 2, 3, 5, 30, 4), bands('Solution', 0, 1, 1, 9, 0),
      bands('Material', 1, 2, 3, 25, 2), bands(null, 0, 0, 1, 0, 0)] },
  ],
  history: historyDays.flatMap((day, i) => ['997', '998'].map(site => {
    const s = series[site]
    return { day, site, products: s.stocked[i] == null ? null : s.products, stocked: s.stocked[i], fromHub: s.hub[i], fromSuppliers: s.suppliers[i] }
  })),
  priorities: dailyPlan.sites.flatMap(site => site.products.filter(p => p.status in rank).map(p => ({ site: site.code, product: p })))
    .sort((a, b) => (a.product.coverage ?? Infinity) - (b.product.coverage ?? Infinity) || rank[a.product.status] - rank[b.product.status]
      || a.product.name.localeCompare(b.product.name, 'pt-BR') || a.site.localeCompare(b.site))
    .slice(0, 8)
    .map(({ site, product: p }) => ({ site, itemId: p.itemId, code: p.code, name: p.name, unit: p.unit, coverage: p.coverage, status: p.status,
      need: p.need, shortfall: p.shortfall })),
}

// Avisos sintéticos: um de cada tipo nos três estoques, na ordem do servidor (gravidade, tipo, estoque, nome).
const alertLot = (batch, expiry, quantity, left = null) => ({ batch, expiry, quantity, left })
const alert = (kind, level, site, itemId, code, name, unit, lots = [], extra = {}) => ({
  kind, level, site, itemId, code, name, unit, lots, first: null, day: null, amount: null, rate: null, checks: null, matches: null, ...extra,
})
export const alerts = {
  today: '2026-12-19', mirrorAt: '2026-12-19T12:00:00Z', usageDays: 7, mirrorDays: 7, expiryDays: 30, accuracyDays: 28, accuracyTarget: 95,
  review: 1,
  alerts: [
    alert('Expired', 'Critical', '998', 46, '004060', 'Ampola de teste 10 mg/2 mL', 'AMP', [alertLot('L-A00', '2026-12-15', 3)]),
    alert('Expired', 'Critical', '1059', 43, '004030', 'Comprimido de teste 500 mg', 'CP', [alertLot('C-09', '2026-11-30', 40), alertLot('C-10', '2026-12-10', 12)]),
    alert('FefoOrder', 'Warning', '997', 46, '004060', 'Ampola de teste 10 mg/2 mL', 'AMP', [alertLot('L-A02', '2027-05-20', 6)],
      { first: alertLot('L-A01', '2027-02-10', 4), day: '2026-12-18' }),
    alert('FefoOrder', 'Warning', '1059', 47, '004070', 'Solução de teste 0,9% bolsa 100 mL', 'FR',
      [alertLot('S-06', '2027-08-31', 20), alertLot('S-07', '2027-09-30', 10)], { first: alertLot('S-05', '2027-04-30', 120), day: '2026-12-19' }),
    alert('ExpiresUnused', 'Warning', '997', 49, '004090', 'Pomada de teste 30 g', 'TB', [alertLot('P-1', '2027-01-05', 20, 2)], { amount: 2, rate: 1 }),
    alert('ExpiresUnused', 'Warning', '1059', 46, '004060', 'Ampola de teste 10 mg/2 mL', 'AMP', [alertLot('A-29', '2027-01-10', 200, 39)], { amount: 39, rate: 7 }),
    alert('ExpiresUnused', 'Warning', '1059', 50, '004100', 'Colírio de teste 5 mL', 'FR', [alertLot('CL-2', '2027-01-12', 5, 5)], { amount: 5 }),
    alert('NegativeBalance', 'Warning', '997', 44, '004040', 'Luva de teste tamanho M', 'UN', [alertLot('SEM LOTE', null, -12)]),
    alert('LowAccuracy', 'Warning', '998', 51, '004110', 'Fio de sutura de teste 3-0', 'UN', [], { checks: 6, matches: 4 }),
    alert('ControlledInHub', 'Warning', '1059', 60, '004200', 'Controlado de teste 10 mg/mL', 'AMP', [alertLot('K-1', '2027-03-31', 30)], { amount: 30 }),
    alert('DirectInHub', 'Warning', '1059', 61, '004210', 'Insulina de teste 100 UI/mL', 'FA', [alertLot('I-4', '2027-02-28', 4)], { amount: 4 }),
    alert('UnlinkedBalance', 'Info', '997', 62, '004220', 'Gaze de teste 7,5 cm', 'PCT', [alertLot('G-8', '2028-06-30', 15)], { amount: 15 }),
    alert('UnitMismatch', 'Info', '998', 52, '004120', 'Solução de teste 0,9% bolsa 500 mL', 'FR'),
  ],
}

// Contagens sintéticas do registro de erros de estoque: as gravadas no teste entram na acurácia, como no servidor.
const countRows = {
  '997': [
    { itemId: 46, code: '004060', name: 'Ampola de teste 10 mg/2 mL', unit: 'AMP', balance: 4, checks: 2, matches: 2 },
    { itemId: 43, code: '004030', name: 'Comprimido de teste 500 mg', unit: 'CP', balance: 10, checks: 4, matches: 3 },
    { itemId: 44, code: '004040', name: 'Luva de teste tamanho M', unit: 'UN', balance: -12, checks: 0, matches: 0 },
  ],
  '998': [{ itemId: 51, code: '004110', name: 'Fio de sutura de teste 3-0', unit: 'UN', balance: 2, checks: 6, matches: 4 }],
  '1059': [],
}
function countSheet(site, saved) {
  const items = structuredClone(countRows[site] ?? [])
  for (const check of saved.filter(c => c.site === site)) {
    const row = items.find(r => r.itemId === check.itemId)
    if (!row) continue
    row.checks += 1
    if (check.expected === check.counted) row.matches += 1
  }
  return { stock: site, from: '2026-11-22', today: '2026-12-19', items }
}

/** As separações feitas na sessão do teste aplicadas aos produtos de um estoque, como o servidor devolveria. */
function applyPicks(products, destination, picks) {
  for (const product of products) {
    for (const l of product.lines) {
      const pick = [...picks.values()].find(p => p.destination === destination && p.itemId === product.itemId && p.source === l.source)
      if (!pick) continue
      l.pick = { id: pick.id, at: '2026-12-19T13:00:00Z', actor: 'teste' }
      l.lots = pick.lots.map(x => ({ batch: x.batch, expiry: l.lots.find(o => o.batch === x.batch)?.expiry ?? null, quantity: x.quantity }))
      l.quantity = pick.lots.reduce((sum, x) => sum + x.quantity, 0)
    }
    if (product.lines.length && product.shortfall === 0 && product.lines.every(l => l.pick)) product.status = 'Separated'
  }
}
function withPicks(plan, picks) {
  const copy = structuredClone(plan)
  for (const site of copy.sites) applyPicks(site.products, site.code, picks)
  return copy
}
function hubWithPicks(days, picks) {
  const plan = hubPlan(days)
  applyPicks(plan.products, '1059', picks)
  return plan
}
/** Os indicadores contam hoje os produtos marcados para o 997 e o 998, por origem. */
function indicatorsWithPicks(picks) {
  const copy = structuredClone(indicators)
  for (const day of copy.history.filter(d => d.day === copy.today)) {
    const mine = [...picks.values()].filter(p => p.destination === day.site)
    day.fromHub += new Set(mine.filter(p => p.source === '1059').map(p => p.itemId)).size
    day.fromSuppliers += new Set(mine.filter(p => p.source !== '1059').map(p => p.itemId)).size
  }
  return copy
}

/** Situação dos dados: as unidades vêm como estão gravadas; a tela decide quais ainda não têm sigla. */
export const dataHealth = {
  asOf: '2026-01-31', checks: [],
  sources: [{ key: 'espelho', name: 'Espelho de estoque (PDF)', cadence: 'Diária', status: 'EmDia', coveredThrough: '2026-01-31',
    importedAt: '2026-01-31T15:00:00Z', lagDays: 0, detail: 'Posição por lote de 31/01/2026.', impact: 'Saldo e cobertura.' }],
  units: [
    { unit: 'COMPRIMI DO', products: 1250, exampleCode: '001030', exampleName: 'Comprimido de teste 500 mg' },
    { unit: 'AMPOLA', products: 310, exampleCode: '000123', exampleName: 'Ampola de teste 10 mg/2 mL' },
    { unit: 'CX C/ 50UN', products: 2, exampleCode: '000789', exampleName: 'Luva de teste tamanho M' },
  ],
}

// Itens em estoque: 40 produtos inventados. A filtragem imita só o necessário para os testes; as regras são do servidor.
const stockItems = Array.from({ length: 40 }, (_, i) => {
  const seed = [
    { code: '000123', name: 'Ampola de teste 10 mg/2 mL (M)', unit: 'AMP', status: 'Urgente', coverage: 5.6, stock: 70, abc: 'A', xyz: 0, request: null },
    { code: '000456', name: 'Solução de teste 0,9% bolsa 500 mL', unit: 'FR', status: 'Critico', coverage: 10.6, stock: 900, abc: 'A', xyz: 1,
      request: { count: 1, number: '7001', missing: 600, expected: '2026-01-20', late: true } },
    { code: '001010', name: 'Equipo de teste para bomba', unit: 'UN', status: 'Regular', coverage: 25, stock: 12300, abc: 'B', xyz: null,
      request: { count: 2, number: '7010', missing: 1500, expected: '2026-02-12', late: false } },
    { code: '002020', name: 'Avental de teste descartável', unit: 'UN', status: 'SemConsumo', coverage: null, stock: 950, abc: null, xyz: null, request: null },
    { code: '000654', name: 'Lâmina de teste especial n.º 60', unit: 'UN', status: 'SobDemanda', coverage: 10, stock: 1, abc: 'C', xyz: null, request: null },
  ][i] ?? { code: String(5000 + i).padStart(6, '0'), name: `Material de teste ${String(i).padStart(2, '0')}`, unit: 'CX', status: 'Excesso', coverage: 100 + i * 9, stock: 200 + i, abc: 'C', xyz: 2, request: null }
  const place = i % 2 ? { code: '998', name: 'Estoque de teste 998' } : { code: '997', name: 'Farmácia de teste 997' }
  return {
    itemId: 100 + i, active: i !== 7, rupture: seed.status === 'Regular', idle: seed.status === 'SemConsumo' || (seed.coverage ?? 0) > 180, placeStock: null,
    dailyAverage: seed.coverage ? Math.round((seed.stock / seed.coverage) * 10) / 10 : 0, ruptureOn: seed.coverage && seed.coverage < 90 ? plus('2026-01-31', Math.floor(seed.coverage)) : null,
    value: i === 3 ? null : seed.stock * 1.5, partialValue: i === 3, stocks: [place, ...(i === 0 ? [{ code: '999', name: 'Estoque de teste 999' }] : [])],
    nextExpiry: i % 3 ? plus('2026-02-20', i * 11) : null, expired: i === 0 ? 3 : 0, supplier: i % 2 ? 'Fornecedor de teste A' : 'Fornecedor de teste B', match: null, ...seed,
  }
})
const situationRules = {
  Critico: (r) => ['Critico', 'Urgente'].includes(r.status), Urgente: (r) => r.status === 'Urgente', SobDemanda: (r) => r.status === 'SobDemanda', Ruptura: (r) => r.rupture, Regular: (r) => r.status === 'Regular',
  Excesso: (r) => r.status === 'Excesso', Parado: (r) => r.idle, SemConsumo: (r) => r.status === 'SemConsumo', SemMovimento: () => false, UnidadeDivergente: () => false,
}
// Classificação para o filtro geral: antibiótico e refrigerado em grupos diferentes; o que não está aqui fica sem tipo.
const classTypes = [{ id: 1, name: 'Medicamento' }, { id: 2, name: 'Soro' }, { id: 3, name: 'Material' }]
const classSpecies = [{ id: 2, name: 'Antibiótico', groupId: 2 }, { id: 3, name: 'Antifúngico', groupId: 2 }, { id: 7, name: 'Refrigerado', groupId: null }]
const classed = {
  '000321': [1, 3, 7], '000123': [1, 2, 7], '000456': [2], '000789': [3], '000654': [3], '001010': [3, 7], '001020': [3], '001030': [1, 2], '001040': [3],
  '002010': [3], '002020': [3], '002030': [2], '000901': [3, 7], '000902': [2], '000903': [3], '000904': [1, 2], '000905': [3],
  '004010': [2], '004020': [3], '004030': [1, 2], '004040': [3], '004060': [1, 7], '004070': [2], '004080': [1], '004090': [1], '004110': [3],
}
export const productClasses = { types: classTypes, species: classSpecies, groups: [{ id: 2, name: 'Classe' }],
  products: [...Object.entries(classed).map(([code, [typeId, ...species]]) => ({ code, typeId, species })), { code: '002040', typeId: null, species: [] }] }
/** A mesma regra do servidor em Itens em estoque. */
function inScope(code, query) {
  const type = query.get('tipoProduto'), species = query.getAll('especie').map(Number)
  const product = productClasses.products.find((p) => p.code === code) ?? { typeId: null, species: [] }
  const groups = Object.values(Object.groupBy(classSpecies.filter((s) => species.includes(s.id)), (s) => s.groupId ?? 0))
  return (!type || (type === 'sem' ? product.typeId == null : product.typeId === Number(type))) && (!query.get('semEspecie') || !product.species.length)
    && groups.every((g) => g.some((s) => product.species.includes(s.id)))
}
/** Nomes do tipo e das espécies, como o servidor manda em cada linha. */
function termsOf(code) {
  const product = productClasses.products.find((p) => p.code === code)
  return { type: classTypes.find((t) => t.id === product?.typeId)?.name ?? null, species: classSpecies.filter((s) => product?.species.includes(s.id)).map((s) => s.name) }
}
function stockItemsPage(query) {
  const get = (key) => query.get(key)
  const term = (get('busca') ?? '').toLowerCase()
  const scope = stockItems.filter((r) => inScope(r.code, query) && (!term || r.code.includes(term) || r.name.toLowerCase().includes(term))
    && (!get('estoque') || r.stocks.some((s) => s.code === get('estoque')))
    && (!get('abc') || (r.abc ?? 'sem') === get('abc'))
    && (!get('sc') || (get('sc') === 'sem' ? !r.request : get('sc') === 'com' ? r.request : r.request?.late))
    && (!get('fornecedor') || r.supplier.toLowerCase().includes(get('fornecedor').toLowerCase())))
  const chosen = query.getAll('situacao')
  const rows = (chosen.length ? scope.filter((r) => chosen.some((s) => situationRules[s](r))) : scope).map((r) => ({ ...r, ...termsOf(r.code) }))
  const size = Number(get('tamanho') ?? 30)
  const pages = Math.max(1, Math.ceil(rows.length / size))
  const current = Math.min(Number(get('pagina') ?? 1), pages)
  return {
    today: '2026-01-31', rows: rows.slice((current - 1) * size, current * size), page: current, pages, pageSize: size, rules: panel.rules, freshness: panel.freshness,
    summary: {
      products: rows.length, catalog: stockItems.length, value: rows.reduce((sum, r) => sum + (r.value ?? 0), 0), unpriced: rows.filter((r) => r.partialValue).length,
      criticalUncovered: scope.filter((r) => situationRules.Critico(r) && !r.request).length, late: scope.filter((r) => r.request?.late).length,
      situations: Object.entries(situationRules).map(([situation, is]) => ({ situation, products: scope.filter(is).length })),
    },
    options: {
      stocks: [{ code: '997', name: 'Farmácia de teste 997' }, { code: '998', name: 'Estoque de teste 998' }, { code: '999', name: 'Estoque de teste 999' }],
      places: [{ code: '997', name: 'Farmácia de teste 997' }, { code: '998', name: 'Estoque de teste 998' }],
      suppliers: ['Fornecedor de teste A', 'Fornecedor de teste B'],
    },
  }
}

// Atenção (Análise de estoque): produtos inventados, um com duas ocorrências.
const alertRow = (itemId, code, name, kinds, more = {}) => ({ itemId, code, name, unit: 'UN', stock: 300, dailyAverage: 10, coverage: 30, ruptureOn: '2026-03-02',
  lastConsumption: '2026-01-30', value: 900, abc: 'B', xyz: 1, kinds, delivery: null, price: null, ...more })
const attention = {
  today: '2026-01-31', limits: { coverageDays: 180, priceIncrease: 10 }, ipcaThrough: '2025-12-01', rules: panel.rules, freshness: panel.freshness,
  rows: [
    alertRow(901, '000901', 'Cateter de teste 20G', ['CriticoSemSc', 'Preco'], { stock: 50, coverage: 5, ruptureOn: '2026-02-05',
      price: { current: 1.38, currentOn: '2026-01-12', supplier: 'Fornecedor de teste A', average: 1.15, purchases: 4, increase: 0.2, previous: 1.1, previousOn: '2025-11-03', previousCorrected: 1.12 } }),
    alertRow(902, '000902', 'Soro de teste 500 mL', ['AcabaAntes'], { delivery: { solicitationId: 2, lineId: 20, number: '7002', missing: 600, expected: '2026-03-15' } }),
    alertRow(903, '000903', 'Luva de teste M', ['SemPrazo'], { delivery: { solicitationId: 3, lineId: 30, number: '7003', missing: 80, expected: null } }),
    alertRow(904, '000904', 'Gorro de teste', ['Excesso'], { stock: 9000, coverage: 900, ruptureOn: null, abc: 'C' }),
    alertRow(905, '000905', 'Touca de teste', ['Excesso'], { stock: 40, coverage: null, dailyAverage: 0, ruptureOn: null, lastConsumption: null, abc: null, xyz: null }),
  ],
}
attention.counts = ['CriticoSemSc', 'AcabaAntes', 'SemPrazo', 'Preco', 'Excesso'].map((kind) => ({ kind, products: attention.rows.filter((r) => r.kinds.includes(kind)).length }))

// Entregas das SCs: produtos, fornecedores e números inventados. A gravação muda só a cópia do teste.
const arrived = (date, invoice, supplier, quantity, confirmed) => ({ origin: 'Entrada importada do Soul MV', date, invoice, supplier, quantity, value: null, confirmed })
const deliveryRow = (lineId, number, code, description, more = {}) => ({
  solicitationId: Number(number), lineId, number, issuedOn: '2026-01-05', destination: 'Almoxarifado', code, description, unit: 'UN', requested: 100, received: 0, missing: 100,
  status: 'Pendente', marked: null, expected: null, expectedFrom: null, deadline: '2026-02-10', daysLate: 0, supplier: null, supplierFrom: null, note: null,
  changedBy: null, changedAt: null, version: 0, arrivals: [], others: [], quotations: ['1234567'], closed: false, ...more })
const deliveryRows = () => [
  deliveryRow(1, '7001', '901', 'Cateter de teste 20G', { requested: 500, received: 200, missing: 300, status: 'EntregaParcial', expected: '2026-01-20', expectedFrom: 'Cotação', daysLate: 11,
    supplier: 'Fornecedor de teste A', supplierFrom: 'Cotação', arrivals: [arrived('2026-01-18', '100234', 'Fornecedor de teste A', 200, true)],
    others: [arrived('2026-01-22', '55001', 'Fornecedor de teste C', 80, false)] }),
  deliveryRow(2, '7001', '902', 'Soro de teste 500 mL', { unit: 'FR', requested: 600, missing: 600, expected: '2026-02-08', expectedFrom: 'Cotação', supplier: 'Fornecedor de teste A', supplierFrom: 'Cotação' }),
  deliveryRow(3, '7003', '903', 'Luva de teste M', { unit: 'CX', requested: 80, missing: 80, destination: 'CAF', issuedOn: '2026-01-12' }),
  deliveryRow(4, '7003', '904', 'Ampola de teste 10 mg/2 mL', { unit: 'AMP', requested: 1200, received: 1200, missing: 0, status: 'AConfirmar', destination: 'CAF', issuedOn: '2026-01-12', quotations: [],
    arrivals: [arrived('2026-01-25', '55002', 'Fornecedor de teste B', 1200, false)] }),
  deliveryRow(5, '7004', '905', 'Touca de teste', { requested: 50, received: 50, missing: 0, status: 'Recebido', destination: 'LABORATORIO DE TESTE', expected: '2026-01-15', expectedFrom: 'Comprador',
    supplier: 'Fornecedor de teste B', supplierFrom: 'Comprador', version: 1, changedBy: 'teste', changedAt: '2026-01-10T15:00:00Z', arrivals: [arrived('2026-01-14', '55003', 'Fornecedor de teste B', 50, true)] }),
]
/** Mesma volta da API: campo vazio volta para a cotação ou para o cálculo pelas notas. */
function applyDelivery(row, input) {
  const quoted = deliveryRows().find((r) => r.lineId === row.lineId)
  const from = (value, field) => value ? [value, 'Comprador'] : quoted[field + 'From'] === 'Cotação' ? [quoted[field], 'Cotação'] : [null, null]
  const [expected, expectedFrom] = from(input.expected, 'expected'), [supplier, supplierFrom] = from(input.supplier, 'supplier')
  const status = input.status ?? quoted.status, missing = ['Cancelado', 'Recebido'].includes(status) ? 0 : row.requested - row.received
  const due = expected ?? row.deadline
  return { ...row, expected, expectedFrom, supplier, supplierFrom, status, missing, marked: input.status, note: input.note, version: input.version + 1, changedBy: 'teste', changedAt: '2026-01-31T15:00:00Z',
    daysLate: missing > 0 && due < '2026-01-31' ? Math.round((Date.parse('2026-01-31') - Date.parse(due)) / 864e5) : 0 }
}
const solicitationLine = (r) => ({ id: r.lineId, position: r.lineId, code: r.code, description: r.description, unit: r.unit, quantity: r.requested, delivered: r.received, missing: r.missing,
  pending: r.missing > 0, abc: 'A', lastSupplier: null, lastPrice: null, lastPurchaseOn: null, requestedValue: null, receivedValue: null, lastArrival: r.arrivals[0]?.date ?? null,
  daysLate: r.daysLate, lateOpen: r.daysLate > 0, arrivals: r.arrivals, state: r.status, expected: r.expected, supplier: r.supplier })
function solicitations(rows, params) {
  const numbers = [...new Set(rows.map((r) => r.number))]
  const list = numbers.map((number) => {
    const lines = rows.filter((r) => r.number === number)
    const { issuedOn, destination, deadline, quotations } = lines[0]
    const status = lines.some((r) => r.missing > 0) ? lines.some((r) => r.received > 0) ? 'Parcial' : 'Aberta' : 'Entregue'
    return { id: Number(number), number, quotation: quotations[0] ?? null, quotations, issuedOn, destination, requester: destination, reason: null, mvStatus: null, deadline, total: null,
      source: 'Arquivo', fileName: 'sc-de-teste.pdf', fileUrl: null, folderName: null, warning: null, readAt: '2026-01-31T15:00:00Z', status, closed: false, invoices: [], lines: lines.map(solicitationLine) }
  })
  return { today: '2026-01-31', from: params.get('de'), to: params.get('ate'), editable: true, total: list.length,
    solicitations: list.filter((s) => params.get('todas') || s.status !== 'Entregue'), scan: { driveReady: true, folders: 40, scanned: 40, lastScan: '2026-01-31T15:00:00Z' } }
}

// Contas de teste: `adminSession` vê tudo; as outras repetem o que a API devolve para cada situação.
const features = [
  ['OverviewView', 'Visão geral', 'Consultar'], ['StockView', 'Itens e ficha do produto', 'Consultar'], ['StockEdit', 'Itens e ficha do produto', 'Vincular famílias', 'StockView'],
  ['AnalysisView', 'Análise de estoque', 'Consultar'], ['AnalysisEdit', 'Análise de estoque', 'Retirar críticos', 'AnalysisView'],
  ['CriticalityView', 'Criticidade XYZ', 'Consultar'], ['CriticalityEdit', 'Criticidade XYZ', 'Definir', 'CriticalityView'],
  ['ReplenishmentView', 'Reposição', 'Consultar'], ['ReplenishmentEdit', 'Reposição', 'Registrar separações', 'ReplenishmentView'],
  ['CountsView', 'Contagens', 'Consultar'], ['CountsEdit', 'Contagens', 'Registrar', 'CountsView'],
  ['PurchasingView', 'Pedidos de compras', 'Consultar'], ['PurchasingEdit', 'Pedidos de compras', 'Criar e ajustar', 'PurchasingView'],
  ['PurchasingApprove', 'Pedidos de compras', 'Aprovar', 'PurchasingEdit'],
  ['SolicitationsView', 'Solicitações e entregas', 'Consultar'], ['SolicitationsEdit', 'Solicitações e entregas', 'Alterar', 'SolicitationsView'],
  ['InvoicesView', 'Notas fiscais', 'Consultar'], ['InvoicesEdit', 'Notas fiscais', 'Alterar', 'InvoicesView'],
  ['ImportsView', 'Atualização de dados', 'Consultar'], ['ImportsEdit', 'Atualização de dados', 'Importar', 'ImportsView'],
  ['CatalogView', 'Cadastros', 'Consultar'], ['CatalogEdit', 'Cadastros', 'Alterar', 'CatalogView'],
].map(([feature, area, label, requires = null]) => ({ feature, area, label, requires, description: `Descrição de teste: ${label.toLowerCase()} em ${area.toLowerCase()}.`,
  edit: requires != null, needsComplete: feature.startsWith('Purchasing') }))
export const session = (changes = {}) => ({ username: 'nutricao', name: 'Pessoa da Nutrição', admin: false, mustChangePassword: false, complete: false, features: [], seesProducts: true, stocks: ['1055'], ...changes })
export const adminSession = session({ username: 'teste', name: 'Fiora Teste', admin: true, complete: true, features: features.map((f) => f.feature), stocks: null })

const accessStocks = [['997', 'Farmácia de teste 997'], ['998', 'Estoque de teste 998'], ['1055', 'Cozinha de teste'], ['1059', 'Fracionamento de teste']]
  .map(([code, name], i) => ({ id: i + 1, code, name, active: true }))
const accessTypes = ['Medicamento', 'Solução', 'Material', 'Nutrição de teste'].map((name, i) => ({ id: i + 1, name, active: true }))
const person = (id, username, name, changes = {}) => ({ id, username, name, email: username + '@exemplo.test', active: true, admin: false, mustChangePassword: false, complete: false,
  features: [], stocks: [], types: [], version: 'v1', ...changes })

/** Cadastro de usuários em memória, com a mesma recusa do servidor para o último administrador. */
export async function mockUsers(page) {
  const users = [
    person('u1', 'teste', 'Fiora Teste', { admin: true, complete: true }),
    person('u2', 'nutricao', 'Pessoa da Nutrição', { features: ['StockView', 'AnalysisView'], stocks: [3], types: [4] }),
    person('u3', 'compras', 'Pessoa de Compras', { features: ['PurchasingView', 'PurchasingEdit'], stocks: [1, 2], types: [1, 2, 3, 4], mustChangePassword: true }),
    person('u4', 'saiu', 'Pessoa que Saiu', { active: false }),
  ]
  const audit = [
    { id: 2, at: '2026-01-31T13:00:00Z', actor: 'teste', target: 'nutricao', action: 'AccessChanged', before: { features: ['Itens e ficha do produto: Consultar'], stocks: [], types: ['Material'] },
      after: { features: ['Itens e ficha do produto: Consultar', 'Análise de estoque: Consultar'], stocks: ['1055 · Cozinha de teste'], types: ['Nutrição de teste'] } },
    { id: 1, at: '2026-01-30T12:00:00Z', actor: 'teste', target: 'nutricao', action: 'Created', before: null,
      after: { name: 'Pessoa da Nutrição', email: 'nutricao@exemplo.test', admin: false, active: true, features: [], stocks: [], types: [] } },
  ]
  const sent = []
  await page.route(/\/api\/usuarios/, (route) => {
    const url = new URL(route.request().url())
    const rest = url.pathname.split('/api/usuarios')[1]
    if (rest === '/auditoria') {
      const chosen = users.find((u) => u.id === url.searchParams.get('usuario'))
      const rows = audit.filter((a) => !chosen || a.target === chosen.username)
      return route.fulfill({ json: { rows, total: rows.length, page: 1, pages: 1 } })
    }
    if (route.request().method() === 'GET')
      return route.fulfill({ json: { users: [...users].sort((a, b) => a.name.localeCompare(b.name, 'pt-BR')), features, stocks: accessStocks, types: accessTypes, withoutType: 12, withoutStock: 3 } })
    const input = route.request().postDataJSON()
    sent.push({ path: rest, input })
    if (!rest) {
      users.push(person('u' + (users.length + 1), input.username, input.name, { ...input, mustChangePassword: true }))
      return route.fulfill({ json: { id: 'u' + users.length, password: 'Ab3d-Ef4h-Jk5m' } })
    }
    const [, id, action] = rest.split('/')
    const user = users.find((u) => u.id === id)
    if (action === 'senha') { user.mustChangePassword = true; return route.fulfill({ json: { id, password: 'Zz9y-Xx8w-Vv7u' } }) }
    if (action) { user.active = action === 'reativacao'; return route.fulfill({ status: 204, body: '' }) }
    if (user.admin && !input.admin) return route.fulfill({ status: 409, json: { title: 'Este é o único administrador ativo. Torne outra pessoa administradora antes.', status: 409 } })
    Object.assign(user, input)
    return route.fulfill({ status: 204, body: '' })
  })
  return sent
}

export async function mockServices(page) {
  const picks = new Map()
  const dismissed = new Map()
  let limits = attention.limits
  const checks = []
  let deliveries = deliveryRows()
  const catalog = catalogApi()
  let loose = looseProducts
  const changes = []
  await page.route(/\/api\//, (route) => {
    const url = new URL(route.request().url())
    const path = url.pathname
    if (!path.startsWith('/api/')) return route.continue()
    if (path === '/api/reposicao/separacoes') {
      const pick = JSON.parse(route.request().postData() ?? '{}')
      picks.set(pick.id, pick)
      return route.fulfill({ status: 204, body: '' })
    }
    if (path.startsWith('/api/reposicao/separacoes/')) {
      picks.delete(path.split('/')[4])
      return route.fulfill({ status: 204, body: '' })
    }
    if (path === '/api/reposicao/diaria') return route.fulfill({ json: withPicks(dailyPlan, picks) })
    if (path === '/api/reposicao/fracionamento') {
      const days = Number(url.searchParams.get('dias') ?? 7)
      if (!Number.isInteger(days) || days < 1 || days > 30)
        return route.fulfill({ status: 400, json: { title: 'Informe a cobertura do 1059 de 1 a 30 dias.', status: 400 } })
      return route.fulfill({ json: hubWithPicks(days, picks) })
    }
    if (path === '/api/reposicao/indicadores') return route.fulfill({ json: indicatorsWithPicks(picks) })
    if (path === '/api/reposicao/avisos') return route.fulfill({ json: alerts })
    const counting = path.match(/^\/api\/reposicao\/(997|998|1059)\/contagens$/)
    if (counting) {
      if (route.request().method() === 'POST') {
        const input = JSON.parse(route.request().postData() ?? '{}')
        if (!checks.some(c => c.id === input.id)) checks.push({ ...input, site: counting[1] })
        return route.fulfill({ status: 204, body: '' })
      }
      return route.fulfill({ json: countSheet(counting[1], checks) })
    }
    const critical = path.match(/^\/api\/estoque\/criticos\/(\d+)\/(retirada|retorno)$/)
    if (critical) {
      if (critical[2] === 'retirada') dismissed.set(Number(critical[1]), JSON.parse(route.request().postData() ?? '{}').reason ?? null)
      else dismissed.delete(Number(critical[1]))
      return route.fulfill({ status: 204, body: '' })
    }
    if (path === '/api/estoque/criticos/sem-entrada') return route.fulfill({ json: awaitingEntry })
    if (path === '/api/inicio/painel') return route.fulfill({ json: { ...panel, critical: panel.critical.filter((r) => !dismissed.has(r.itemId)),
      dismissed: panel.critical.filter((r) => dismissed.has(r.itemId)).map((product) => ({ product, reason: dismissed.get(product.itemId), by: 'teste', at: '2026-01-31T15:00:00Z', returnsOn: '2026-02-15' })) } })
    if (path === '/api/estoque/atencao') return route.fulfill({ json: { ...attention, limits } })
    if (path === '/api/estoque/atencao/limites') {
      if (route.request().method() === 'POST') limits = JSON.parse(route.request().postData() ?? '{}')
      return route.fulfill({ json: limits })
    }
    if (path === '/api/compras/entregas') {
      if (route.request().method() === 'POST') {
        const input = JSON.parse(route.request().postData() ?? '{}')
        const row = deliveries.find((r) => r.solicitationId === input.solicitationId && r.code === input.code && r.unit === input.unit)
        if (row.version !== input.version)
          return route.fulfill({ status: 409, json: { title: 'Outra pessoa acabou de alterar este item. A lista foi atualizada: confira e salve de novo.', status: 409 } })
        const saved = applyDelivery(row, input)
        changes.unshift({ code: row.code, version: saved.version, by: 'teste', at: saved.changedAt, expected: input.expected, status: input.status, supplier: input.supplier, note: input.note })
        deliveries = deliveries.map((r) => r === row ? saved : r)
        return route.fulfill({ json: saved })
      }
      return route.fulfill({ json: { today: '2026-01-31', from: url.searchParams.get('de'), to: url.searchParams.get('ate'), editable: true, rows: deliveries } })
    }
    if (path === '/api/compras/entregas/historico') return route.fulfill({ json: changes.filter((c) => c.code === url.searchParams.get('codigo')) })
    if (path === '/api/compras/solicitacoes') return route.fulfill({ json: solicitations(deliveries, url.searchParams) })
    if (path === '/api/compras/pedidos') return route.fulfill({ json: [] })
    if (path === '/api/estoque/classificacao') return route.fulfill({ json: productClasses })
    if (path === '/api/estoque/itens') return route.fulfill({ json: stockItemsPage(url.searchParams) })
    if (path === '/api/estoque/produtos') {
      const term = (url.searchParams.get('busca') ?? '').toLowerCase()
      return route.fulfill({ json: productHits.filter((h) => h.code.includes(term) || h.name.toLowerCase().includes(term)) })
    }
    if (path.startsWith('/api/estoque/produtos/')) {
      const code = decodeURIComponent(path.split('/').pop())
      if (!members.some((m) => m.code === code)) return route.fulfill({ status: 404, json: { title: 'Produto não encontrado.', status: 404 } })
      return route.fulfill({ json: productSheet(code === '000123' ? null : code) })
    }
    if (path.startsWith('/api/estoque/configuracoes/')) {
      const query = new URL(route.request().url()).searchParams
      const rest = path.slice('/api/estoque/configuracoes/'.length)
      const input = JSON.parse(route.request().postData() ?? '{}')
      if (rest === 'estoques') return route.fulfill({ json: { sites: settingsSites, editable: true } })
      const answer = catalog(rest, query, input, route.request().method())
      if (answer === null) return route.fulfill({ status: 204, body: '' })
      if (answer) return route.fulfill({ json: answer })
      if (rest.startsWith('produtos/')) return route.fulfill({ status: 404, json: { title: 'Produto não encontrado.', status: 404 } })
      if (rest === 'estoques/2/produtos/vinculos') { loose = []; return route.fulfill({ json: { linked: input.itemIds.length } }) }
      if (/^estoques\/\d+\/produtos$/.test(rest)) {
        const found = linkedProducts.filter((p) => plain(p.code + ' ' + p.name).includes(plain(query.get('busca') ?? '')))
        const chosen = settingsSites.find((s) => s.id === Number(rest.split('/')[1]))
        return route.fulfill({ json: { id: chosen.id, code: chosen.code, name: chosen.name, role: chosen.purchaseRole, linked: linkedProducts.length, sectorOrders: 1, found: found.length,
          products: found.slice(0, Number(query.get('limite'))), loose: loose.slice(0, Number(query.get('soltos'))), looseIds: loose.map((p) => p.itemId) } })
      }
      if (route.request().method() === 'POST') return route.fulfill({ status: 204, body: '' })
    }
    const data = {
      '/api/auth/csrf': { token: 'local' },
      '/api/inicio/areas': {
        today: '2026-01-31', purchases: { open: 12, items: 38, late: 5, withoutTerm: 9 }, invoices: { listed: 32, pending: 14, readAt: '2026-01-31T14:00:00Z' },
        replenishment: [{ site: '997', products: 4 }, { site: '998', products: 2 }],
      },
      '/api/acompanhamento/painel': {
        metrics: ['all', 'open', 'late', 'urgent', 'sent', 'sentValue', 'openValue', 'review', 'slip', 'contract', 'correction'].map(
          (id) => ({ id, label: id, value: 0, currency: id.endsWith('Value') }),
        ),
        rows: [], count: 0, page: 1, pages: 1, stale: 0, categories: [], priorities: [], suppliers: [], timeline: [],
        options: { critical: 3, high: 7, moderate: 15, lists: {}, revision: 1 },
      },
      '/api/auth/me': adminSession,
      '/api/estoque/indicadores': {
        month: '2026-01-01',
        today: '2026-01-31',
        updated: '2026-01-31T15:00:00Z',
        risk: 0,
        riskLots: 0,
        unpricedLots: 0,
        turnover: 1.5,
        accuracy: [{ month: '2026-01-01', percent: 98, checkedItems: 98, scope: 100, checks: 100 }],
        categories: [],
      },
      '/api/inteligencia/saude-dados': dataHealth,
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
