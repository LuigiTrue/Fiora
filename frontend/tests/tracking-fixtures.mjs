// Cartões de nota fiscal com dados inventados. O estado muda como no servidor: verificar assina, e o checklist é gravado.
export const id = (n) => String(n).padStart(24, 'a')
const signer = (person, signed, turn) => ({ id: person.toLowerCase().replace(/\W/g, ''), name: person, role: { 'Ana Teste': 'Recebimento', 'Beatriz Teste': 'Atesto', 'Caio Teste': 'Atesto do gestor' }[person], signed, turn })
const people = ['Ana Teste', 'Beatriz Teste', 'Caio Teste']
const note = (signed) => ({ kind: 'nota', status: signed === 3 ? 'assinado' : 'aguardando', title: 'NF de teste', sentAt: '2026-12-20T13:00:00Z', signers: people.map((p, i) => signer(p, i < signed, i === signed)) })
const single = (kind, person, signed) => ({ kind, status: signed ? 'assinado' : 'aguardando', title: kind, sentAt: '2026-12-20T13:00:00Z', signers: [signer(person, signed, !signed)] })
const unsent = (kind) => ({ kind, status: 'semenvio', title: null, sentAt: null, signers: [] })

export function trackingApi({ cards = 18, verifiedAt = null, failure = null } = {}) {
  const tasks = [{ id: 't1', checklist: 'DOCUMENTOS', name: 'NF assinada', complete: false }, { id: 't2', checklist: 'DOCUMENTOS', name: 'Cotação', complete: true }, { id: 't3', checklist: 'PAGAMENTO', name: 'Boleto', complete: false }]
  const make = (n, more) => ({ id: id(n), title: 'NF ' + (1000 + n), number: String(1000 + n), supplier: 'FORNECEDOR DE TESTE ' + n, quote: String(700 + n), total: 1500.5 * n, due: '2027-02-' + String(n).padStart(2, '0'),
    url: 'https://trello.exemplo.test/' + n, status: 'aguardando', documents: [note(1), single('entrada', 'Ana Teste', true), single('cotacao', 'Caio Teste', false)], tasksDone: 1, tasks: 3, checkedAt: verifiedAt, problems: [], ...more })
  const state = { verifiedAt, tasks, calls: [], cards: [
    make(1, { due: '2027-01-05' }), make(2, { due: '2026-12-28', documents: [note(2), single('entrada', 'Ana Teste', true), single('cotacao', 'Beatriz Teste', false)] }),
    make(3, { due: '2027-01-20', status: 'enviar', documents: [note(3), unsent('entrada'), unsent('cotacao')] }),
    make(4, { due: null, number: null, supplier: null, quote: null, total: null, title: 'CARTÃO SEM IDENTIFICAÇÃO DE UM FORNECEDOR COM NOME LONGO DE TESTE LTDA', status: 'verificar', documents: ['nota', 'entrada', 'cotacao'].map(unsent), problems: ['O cartão não tem o XML nem o PDF da nota.'] }),
    make(5, { due: '2027-01-02', status: 'assinado', documents: [note(3), single('entrada', 'Ana Teste', true), single('cotacao', 'Caio Teste', true)] }),
  ].concat(Array.from({ length: Math.max(0, cards - 5) }, (_, i) => make(i + 6))).slice(0, cards) }
  const page = (card) => ({ card: { ...card, tasksDone: state.tasks.filter((t) => t.complete).length }, tasks: state.tasks, labels: [], invoiceId: card.number ? 1 : null, series: '1', issued: '2026-12-18', source: card.number ? 'xml' : null, today: '2026-12-30' })
  return { state, async handle(route, path) {
    const request = route.request(), input = request.method() === 'POST' ? request.postDataJSON() : undefined
    const json = (body, status = 200) => route.fulfill({ status, json: body }).then(() => true)
    if (input) state.calls.push([path, input])
    if (path === '/api/acompanhamento/cartoes') return json({ cards: state.cards, opme: 4, others: 1, today: '2026-12-30', readAt: '2026-12-30T12:00:00Z', verifiedAt: state.verifiedAt, verifiedBy: 'teste', failure })
    if (path === '/api/acompanhamento/sincronizar') return json({ updated: state.cards.length, failed: 0, message: null })
    if (path === '/api/acompanhamento/cartoes/verificar') {
      const at = '2026-12-30T12:05:00Z', total = input.cardId ? 1 : state.cards.length
      const remaining = input.cardId || input.run ? 0 : Math.max(0, total - 10)
      for (const card of state.cards) if (!input.cardId || card.id === input.cardId) {
        card.checkedAt = at
        if (card.id === id(2)) { card.documents = [note(3), ...card.documents.slice(1)]; card.status = 'aguardando' }
      }
      if (!input.cardId && !remaining) state.verifiedAt = at
      return json({ run: at, total, remaining, attached: remaining ? 0 : 1, problems: remaining || input.cardId ? [] : ['CARTÃO SEM IDENTIFICAÇÃO: O cartão não tem o XML nem o PDF da nota.'], verifiedAt: state.verifiedAt })
    }
    if (path === '/api/acompanhamento/cartoes/links') {
      const found = new Map()
      for (const card of input.cards.map((x) => state.cards.find((c) => c.id === x))) for (const d of card.documents) {
        const turn = d.signers.find((s) => s.turn)
        if (!turn || (input.signer && input.signer !== turn.id)) continue
        if (!found.has(turn.id)) found.set(turn.id, { id: turn.id, name: turn.name, documents: [] })
        found.get(turn.id).documents.push({ title: `${card.supplier} ${card.number} · ${d.kind}`, link: `https://assina.exemplo.test/${card.number}-${d.kind}` })
      }
      return json({ signers: [...found.values()], waiting: input.signer ? 1 : 0, missing: 0 })
    }
    if (path === '/api/acompanhamento/opcoes') return request.method() === 'GET' ? json({ critical: 3, high: 7, moderate: 15, lists: { l1: 'Origem' }, revision: 1 }) : route.fulfill({ status: 204, body: '' }).then(() => true)
    if (path === '/api/acompanhamento/listas') return json([{ id: 'l1', name: 'DOCUMENTAÇÕES PENDENTES DE TESTE', closed: false }, { id: 'l2', name: 'OUTRA LISTA', closed: false }])
    if (path === '/api/acompanhamento/1/produtos') return json({ today: '2026-12-30', rows: [{ id: 1, itemId: 1, code: '000123', name: 'Ampola de teste 10 mg/2 mL', unit: 'AMP', quantity: 100, receivedOn: '2026-12-22', createdBy: 'teste', createdAt: '2026-12-22T12:00:00Z', solicitation: '4501', solicitationId: 9, solicitationSupplier: 'FORNECEDOR DE TESTE', solicitationQuantity: 200, expected: '2026-12-29' }] })
    const [, cardId, action] = /^\/api\/acompanhamento\/cartoes\/([a-z0-9]{24})(\/checklist)?$/.exec(path) ?? []
    if (!cardId) return undefined
    const card = state.cards.find((c) => c.id === cardId)
    if (!card) return json({ title: 'Este cartão não está mais na lista acompanhada. Ele pode ter sido movido, arquivado ou excluído no Trello.', status: 404 }, 404)
    if (action) state.tasks = state.tasks.map((t) => t.id === input.itemId ? { ...t, complete: input.complete } : t)
    return json(page(card))
  } }
}

/** Intercepta o Acompanhamento antes do restante da API de teste. */
export const mockTracking = (page, api) => page.route(/\/api\/acompanhamento\//, async (route) => {
  if (await api.handle(route, new URL(route.request().url()).pathname) === undefined) return route.fallback()
})
