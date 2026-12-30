import { PDFDocument, StandardFonts } from 'pdf-lib'

// OPME com dados sintéticos: pacientes, fornecedor, chaves e valores inventados. As pastas ficam no armazenamento privado do
// navegador de teste (OPFS), que usa a mesma API das pastas do computador.
export const supplier = 'FORNECEDOR DE TESTE'
const cnpj = '11222333000181'
/** Chave com 44 números e as posições que a tela lê (CNPJ, série e número). */
export const keyOf = (number) => '352610' + cnpj + '55001' + String(number).padStart(9, '0') + '1' + '12345678' + '0'

export async function pdf(lines, pages = 1) {
  const doc = await PDFDocument.create()
  const font = await doc.embedFont(StandardFonts.Helvetica)
  for (let n = 1; n <= pages; n++) {
    const page = doc.addPage([595, 842])
    lines.forEach((line, i) => page.drawText(pages > 1 ? line + ' ' + n : line, { x: 48, y: 780 - i * 24, size: 14, font }))
  }
  return Buffer.from(await doc.save())
}

export const invoiceOf = (number, patient, surgery, total = 1500, due = '2026-11-20') => ({
  file: number + '.pdf', key: keyOf(number), number: String(number), series: '1', supplier: 'FORNECEDOR DE TESTE LTDA', cnpj, issued: '2026-10-20', total,
  parts: [{ due, amount: total }], patient, surgery, notice: '900' + number, attendance: '800' + number, lots: ['LOTE' + number], payment: null, pages: 1, warning: null,
})
const kinds = ['nota', 'entrada', 'saida', 'checklist', 'boleto']
const receiptOf = (title, fields) => ({ title, sandbox: true, status: 'sent', sentAt: '2026-10-28T15:00:00Z', documentId: 'doc-' + fields.length, documentUrl: 'https://autentique.exemplo.test/doc',
  signers: fields.map((field) => ({ person: { field, name: 'Pessoa ' + field, email: field.toLowerCase() + '@exemplo.test', role: 'Responsável' }, link: 'https://autentique.exemplo.test/' + field })) })

/** Guarda o estado como o servidor: registro por nota, cartão, anexos e recibos. `options` prepara cada cenário. */
export function opmeApi({ invoices, slips = {}, reports = {}, existing, card = 'pronto', portal = true, saved = [], noModel = false }) {
  const state = { records: new Map(saved.map((p) => [p.key, p])), receipts: {}, suppliers: [], calls: [] }
  const view = (p) => {
    const documents = p.documents.map((d) => ({ ...d, sent: !!state.receipts[p.key + d.kind] || d.sent, signers: d.signers || (state.receipts[p.key + d.kind]?.signers.length ?? 0) }))
    const missing = kinds.filter((k) => !documents.some((d) => d.kind === k && d.attached) && !(k === 'boleto' && p.payment))
    const both = (test) => ['nota', 'entrada'].every((k) => documents.some((d) => d.kind === k && test(d)))
    const signed = both((d) => d.signers > 0 && d.signed >= d.signers)
    return { ...p, documents, missing, status: !p.card || missing.length || (!both((d) => d.sent) && !signed) ? 'andamento' : signed ? 'finalizado' : 'aguardando' }
  }
  const files = (body) => [...body.toString('latin1').matchAll(/name="?Pdfs?"?; filename="?([^"\r\n;]+)/g)].map((m) => Buffer.from(m[1], 'latin1').toString('utf8'))
  const field = (body, name) => new RegExp('name="?' + name + '"?\\r\\n\\r\\n([^\\r]*)').exec(body.toString('utf8'))?.[1]
  const template = { id: 'm1', name: 'PREPARAÇÃO PARA APROVAÇÃO DE PAGAMENTO OPME - NF - FORNECEDOR - VENCIMENTO /12/2026', description: '', labelIds: ['e1'],
    tasks: ['NF CONFERIDA E ATESTADA', 'BOLETO', 'CHECK-LIST UTILIZAÇÃO DE OPME'].map((name, i) => ({ id: 't' + i, name, complete: false })) }
  return { state, view, handle(route, path) {
    const request = route.request(), body = request.postDataBuffer() ?? Buffer.alloc(0)
    const json = (data, status = 200) => route.fulfill({ status, json: data })
    const multipart = (request.headers()['content-type'] ?? '').startsWith('multipart')
    const input = !multipart && body.length ? JSON.parse(body.toString('utf8')) : {}
    if (request.method() === 'POST' && path !== '/api/auth/csrf') state.calls.push({ path, input })
    const record = state.records.get(input.key)
    switch (path) {
      case '/api/opme/notas': return json(files(body).map((name) => invoices[name] ? { ...invoices[name], file: name } : Object.values(invoices).find((i) => name.includes(i.number)) ??
        { ...invoiceOf(1, null, null), key: null, number: null, file: name, warning: 'O PDF não tem texto legível.' }))
      case '/api/opme/boletos': return json(files(body).map((name) => ({ file: name, document: null, origin: null, number: null, amount: null, due: null, issued: null, cnpjs: [], beneficiary: null, pages: 1, warning: null, ...slips[name] })))
      case '/api/opme/vinculos': {
        const used = new Set()
        return json(input.slips.flatMap((slip, i) => {
          const same = input.invoices.map((n, j) => [n, j]).filter(([n, j]) => !used.has(j) && n.total === slip.amount)
          if (!same.length) return []
          used.add(same[0][1])
          return [{ slip: i, invoice: same[0][1], level: same.length > 1 ? 'ordem' : 'unico' }]
        }))
      }
      case '/api/opme/relatorios': { const { kind } = JSON.parse(field(body, 'Metadata')); return json(files(body).map((name) => ({ file: name, kind: 'outro', pages: 1, evidence: [], number: null, supplier: null, total: null, placement: null, warning: null, ...reports[name], matches: !!reports[name]?.matches && reports[name].kind === kind }))) }
      case '/api/opme/processos': {
        if (request.method() === 'GET') return json([...state.records.values()].map(view))
        const old = record ?? { key: input.key, number: String(Number(input.key.slice(25, 34))), series: '1', cnpj, documents: [], card: null, payment: null, entryBox: null }
        const documents = [...old.documents]
        for (const file of input.files ?? []) {
          const i = documents.findIndex((d) => d.kind === file.kind)
          const next = { kind: file.kind, name: file.name, attached: false, sent: false, signed: 0, signers: 0 }
          if (i < 0) documents.push(next)
          else if (documents[i].name !== file.name) documents[i] = next
        }
        const next = { ...old, ...Object.fromEntries(Object.entries(input).filter(([k, v]) => v != null && k !== 'files')), documents, updated: '2026-10-28T15:00:00Z',
          payment: input.payment === '' ? null : input.payment ?? old.payment }
        state.records.set(input.key, next)
        return json(view(next))
      }
      case '/api/opme/registro': return json({ process: record ? view(record) : null, notices: record ? [] : existing ?? [] })
      case '/api/opme/reenvio': {
        const id = input.key + 'nota', receipt = state.receipts[id]
        if (receipt && receipt.documentId !== input.documentId) return json({ title: 'O envio desta nota mudou. Atualize a tela e confira antes de reenviar.', status: 409 }, 409)
        delete state.receipts[id]
        if (record) record.documents = record.documents.map((d) => d.kind !== 'nota' ? d : { ...d, sent: false, signed: 0, signers: 0, attached: d.attached && !/ASSINADA/.test(d.name), name: d.name.replace(/ - ASSINADA [0-9a-f]{16}/, '') })
        return json({ process: record ? view(record) : null, warning: null })
      }
      case '/api/opme/cartao/preparar': return json(record.card ? { status: 'criado', boardName: 'Quadro de teste', lists: [], labels: [], templates: [], card: record.card, process: view(record) }
        : { status: card, boardName: 'Quadro de teste', lists: [{ id: 'l1', name: 'DOCUMENTAÇÕES PENDENTES DE TESTE', closed: false }, { id: 'l2', name: 'OUTRA LISTA DE TESTE', closed: false }], listId: 'l1',
          labels: [{ id: 'e1', name: 'OPME', color: 'orange' }], templates: [...(noModel ? [] : [template]), { ...template, id: 'm2', name: 'OUTRO MODELO - NF - FORNECEDOR' }],
          card: card === 'encontrado' ? { id: 'c0', url: 'https://trello.exemplo.test/c0' } : null, notice: card === 'pronto' ? null : card === 'encontrado' ? 'Já existe um cartão aberto desta nota no Trello.' : 'O cartão deste processo foi arquivado ou excluído no Trello.',
          process: view(record) })
      case '/api/opme/cartao': {
        if (card !== 'pronto' && !input.confirmed && !input.useCard) return json({ status: card, boardName: 'Quadro de teste', lists: [], labels: [], templates: [], notice: 'Já há registro.', process: view(record) }, 202)
        record.card = { id: input.useCard ?? 'c1', url: 'https://trello.exemplo.test/' + (input.useCard ?? 'c1') }
        record.due = input.due ?? record.due
        return json({ status: 'criado', boardName: 'Quadro de teste', lists: [], labels: [], templates: [], card: record.card, process: view(record) })
      }
      case '/api/opme/anexos': {
        const target = state.records.get(field(body, 'Key')), kind = field(body, 'Kind')
        target.documents = target.documents.map((d) => d.kind === kind ? { ...d, attached: true } : d)
        return json(view(target))
      }
      case '/api/opme/sincronizar': {
        const done = []
        record.documents = record.documents.map((d) => {
          const receipt = state.receipts[record.key + d.kind]
          if (!receipt && !d.sent) return d
          const base = d.name.replace(/( - ASSINADA [0-9a-f]{16})?\.pdf$/, '')
          const next = { ...d, name: base + ' - ASSINADA 0123456789abcdef.pdf', signed: d.signers || receipt.signers.length, signers: d.signers || receipt.signers.length, sent: true, attached: true }
          done.push({ kind: d.kind, name: next.name, base, signed: next.signed, signers: next.signers })
          return next
        })
        return json({ process: view(record), files: done, attached: done.length, problems: [] })
      }
      case '/api/opme/fornecedores':
        if (request.method() === 'POST') state.suppliers = [...state.suppliers.filter((s) => s.cnpj !== input.cnpj), input]
        return json(request.method() === 'POST' ? input : state.suppliers)
      case '/api/notas-fiscais/captura': return portal ? pdf(['DANFE NOVA DE TESTE']).then((file) => json({ fornecedor: supplier, numero: 1, serie: 1, cnpj, emissao: '2026-10-20', valorTotal: 1500, situacao: 'Autorizada',
        irregular: false, originalFiscalVerificado: true, pdf: file.toString('base64'), xml: Buffer.from('<nfe/>').toString('base64') })) : json({ title: 'O Portal Danfe não encontrou a nota.', status: 502 }, 502)
      case '/api/autentique/configuracao': return json({ enabled: true, configured: true, sandbox: true, signers: receiptOf('', ['RECEBIMENTO', 'ATESTO_1', 'ATESTO_2']).signers.map((s) => s.person) })
      case '/api/autentique/registro': return state.receipts[input.chave + 'nota'] ? json(state.receipts[input.chave + 'nota']) : route.fulfill({ status: 204, body: '' })
      case '/api/documentos-apoio/registro': return state.receipts[input.key + 'entrada'] ? json(state.receipts[input.key + 'entrada']) : route.fulfill({ status: 204, body: '' })
      case '/api/autentique/envios': { const data = JSON.parse(field(body, 'metadata')); return json(state.receipts[data.key + 'nota'] = receiptOf(data.title, ['RECEBIMENTO', 'ATESTO_1', 'ATESTO_2'])) }
      case '/api/documentos-apoio/envios': { const data = JSON.parse(field(body, 'metadata')); return json(state.receipts[data.key + 'entrada'] = receiptOf(data.title, ['RECEBIMENTO'])) }
      case '/api/autentique/versao': case '/api/documentos-apoio/versao': return pdf(['VERSÃO ASSINADA DE TESTE']).then((file) => route.fulfill({ body: file, contentType: 'application/pdf' }))
      default: return undefined
    }
  } }
}

/** Intercepta o OPME antes do restante da API de teste e põe as pastas no lugar do seletor do navegador. */
export async function mockOpme(page, api, trees = {}) {
  await page.route(/\/api\//, async (route) => {
    const path = new URL(route.request().url()).pathname
    if (await api.handle(route, path) === undefined && !/^\/api\/(opme|autentique|documentos-apoio|notas-fiscais)\//.test(path)) return route.fallback()
  })
  await page.addInitScript(() => {
    window.pickNext = 'OPME'
    window.showDirectoryPicker = async () => (await navigator.storage.getDirectory()).getDirectoryHandle(window.pickNext, { create: true })
  })
  await page.goto('/Sobre')
  const encoded = Object.entries(trees).map(([path, data]) => [path, data ? data.toString('base64') : null])
  await page.evaluate(async ({ files, username }) => {
    const root = await navigator.storage.getDirectory()
    for (const [path, data] of files) {
      const parts = path.split('/'), name = data === null ? null : parts.pop()
      let dir = root
      for (const part of parts) dir = await dir.getDirectoryHandle(part, { create: true })
      if (!name) continue
      const stream = await (await dir.getFileHandle(name, { create: true })).createWritable()
      await stream.write(Uint8Array.from(atob(data), (c) => c.charCodeAt(0)))
      await stream.close()
    }
    const db = await new Promise((resolve, reject) => {
      const open = indexedDB.open('fiora-captura', 1)
      open.onupgradeneeded = () => open.result.createObjectStore('pastas')
      open.onsuccess = () => resolve(open.result)
      open.onerror = reject
    })
    for (const [kind, folder] of [['opme', 'OPME'], ['opme-relatorios', 'RELATORIOS']]) {
      if (!files.some(([path]) => path.split('/')[0] === folder)) continue
      const handle = await root.getDirectoryHandle(folder)
      await new Promise((resolve) => { const tx = db.transaction('pastas', 'readwrite'); tx.objectStore('pastas').put(handle, kind + ':' + username); tx.oncomplete = resolve })
    }
    db.close()
  }, { files: encoded, username: 'teste' })
}

/** Nomes de tudo o que está em uma pasta de teste, em ordem. */
export const tree = (page, path) => page.evaluate(async (from) => {
  const found = []
  async function walk(dir, prefix) {
    for await (const entry of dir.values()) if (entry.kind === 'file') found.push(prefix + entry.name); else await walk(entry, prefix + entry.name + '/')
  }
  let dir = await navigator.storage.getDirectory()
  for (const part of from.split('/')) dir = await dir.getDirectoryHandle(part)
  await walk(dir, '')
  return found.sort()
}, path)
