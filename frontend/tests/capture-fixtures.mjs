import { keyOf, mockOpme, pdf } from './opme-fixtures.mjs'

// Captura com dados sintéticos: fornecedor, chave, cotação e valores inventados.
export const supplier = 'FORNECEDOR DE TESTE'
const cnpj = '11222333000181'
export const number = 13001, key = keyOf(number), name = supplier + ' ' + number
export const xmlOf = (key, number) => Buffer.from(`<?xml version="1.0"?><nfeProc xmlns="http://www.portalfiscal.inf.br/nfe"><NFe><infNFe Id="NFe${key}"><ide><serie>1</serie><nNF>${number}</nNF><dhEmi>2026-12-18T10:00:00-03:00</dhEmi></ide>
<emit><CNPJ>${cnpj}</CNPJ><xNome>${supplier}</xNome></emit><total><ICMSTot><vNF>1500.00</vNF></ICMSTot></total><cobr><dup><nDup>001</nDup><dVenc>2027-01-15</dVenc><vDup>1500.00</vDup></dup></cobr>
<infAdic><infCpl>COTACAO 1234567</infCpl></infAdic></infNFe></NFe></nfeProc>`)
const people = ['RECEBIMENTO', 'ATESTO_1', 'ATESTO_2'].map((field, i) => ({ field, name: ['Ana Teste', 'Beatriz Teste', 'Caio Teste'][i], email: ['ana', 'beatriz', 'caio'][i] + '@exemplo.test', role: 'Responsável' }))
export const receipt = { title: name, sandbox: true, status: 'sent', sentAt: '2026-12-20T13:00:00Z', documentId: 'doc-1', documentUrl: 'https://autentique.exemplo.test/doc',
  signers: people.map((person) => ({ person, link: 'https://autentique.exemplo.test/' + person.field })) }
const template = { id: 'm1', name: 'PREPARAÇÃO PARA APROVAÇÃO DE PAGAMENTO - NF - FORNECEDOR - COTAÇÃO - VENCIMENTO 01/2027', description: 'Almoxarifado de teste', labelIds: ['e1'],
  tasks: ['NF ASSINADA', 'BOLETO'].map((name, i) => ({ id: 't' + i, checklist: 'DOCUMENTOS', name, complete: false })) }

/** `card`: ready, existing ou registered. `signed`: documentos com todas as assinaturas. `read`: o que o PDF escolhido traz. */
export function captureApi({ card = 'ready', portal = true, sent = false, signed = false, read, fail, receiptRead } = {}) {
  const state = { calls: [], receipt: sent ? receipt : null, attachments: [], card: null, entry: null }
  const old = { id: 'a'.repeat(24), url: 'https://trello.exemplo.test/antigo' }, fresh = { id: 'b'.repeat(24), url: 'https://trello.exemplo.test/novo' }
  const plan = (status, more = {}) => ({ status, boardName: 'Quadro de teste', lists: [], labels: [], templates: null, ...more })
  return { state, handle(route, path) {
    const request = route.request(), body = request.postDataBuffer() ?? Buffer.alloc(0)
    const json = (data, status = 200) => route.fulfill({ status, json: data }).then(() => true)
    const none = () => route.fulfill({ status: 204, body: '' }).then(() => true)
    const multipart = (request.headers()['content-type'] ?? '').startsWith('multipart')
    const input = !multipart && body.length ? JSON.parse(body.toString('utf8')) : {}
    const field = (wanted) => new RegExp('name="?' + wanted + '"?\\r\\n\\r\\n([^\\r]*)').exec(body.toString('utf8'))?.[1]
    const file = () => { const found = /filename="?([^"\r\n;]+)/.exec(body.toString('utf8')); return found?.[1] }
    if (request.method() === 'POST' && path !== '/api/auth/csrf') state.calls.push({ path, input: multipart ? { file: file(), chave: field('Chave') } : input })
    switch (path) {
      case '/api/notas-fiscais/captura': return portal ? pdf(['DANFE DE TESTE']).then((data) => json({ fornecedor: supplier, numero: number, serie: 1, cnpj, emissao: '2026-12-18', valorTotal: 1500, situacao: 'Autorizada', irregular: false,
        originalFiscalVerificado: false, tracked: true, pdf: data.toString('base64'), xml: xmlOf(key, number).toString('base64') })) : json({ title: 'O Portal Danfe não respondeu.', status: 502 }, 502)
      case '/api/notas-fiscais/arquivo': return json({ chave: field('Chave') ?? null, fornecedor: supplier, cnpj, numero: number, serie: 1, emissao: null, valorTotal: null, vencimentos: ['2027-01-20'], informacoes: null, tracked: false, ...read })
      case '/api/autentique/configuracao': return json({ enabled: true, configured: true, sandbox: true, signers: people })
      case '/api/autentique/registro': return state.receipt ? json(state.receipt) : none()
      case '/api/autentique/envios': return json(state.receipt = receipt)
      case '/api/autentique/versao': return signed ? pdf(['VERSÃO ASSINADA DE TESTE']).then((data) => route.fulfill({ body: data, contentType: 'application/pdf' })).then(() => true) : none()
      case '/api/documentos-apoio/entrada/analise': return json({ pages: 1, number: String(number), numberMatches: true, supplier, cnpj, cnpjMatches: true, total: '1.500,00', placement: null, warning: null,
        entryCode: null, solicitations: [], registeredBy: null, ...receiptRead })
      case '/api/documentos-apoio/entrada/consulta': return state.entry ? json(state.entry) : none()
      case '/api/documentos-apoio/entrada': return json(state.entry = { invoiceNumber: String(number), solicitations: input.solicitations, withoutSolicitation: input.withoutSolicitation, entryCode: input.entryCode, registeredBy: input.registeredBy })
      case '/api/documentos-apoio/registro': case '/api/documentos-apoio/versao': return none()
      case '/api/google-drive/status': return json({ clientConfigured: false, rootConfigured: false, connected: false, redirectUri: '', index: { folders: 0, building: false } })
      case '/api/trello/notas/preparar': return fail === 'trello' ? json({ title: 'O Trello não respondeu. Tente de novo em alguns segundos.', status: 503 }, 503)
        : json(plan(card, { lists: [{ id: 'l1', name: 'DOCUMENTAÇÕES PENDENTES DE TESTE', closed: false }], labels: [{ id: 'e1', name: 'ALMOXARIFADO', color: 'orange' }], template, templates: [template],
          card: card === 'existing' ? old : null, notice: card === 'ready' ? null : card === 'existing' ? 'Já existe um cartão cadastrado para esta nota no Trello.' : 'O cartão criado pela Captura foi arquivado ou excluído no Trello.' }))
      case '/api/trello/notas/cartao': return card !== 'ready' && !input.confirmed ? json(plan(card, { card: old, notice: 'Já existe um cartão.' }), 202) : json(plan('created', { card: state.card = fresh }))
      case '/api/trello/notas/cartao/existente': return json(plan('created', { card: state.card = old }))
      case '/api/acompanhamento/cartoes/verificar': return json({ run: '2026-12-29T17:30:00Z', total: 1, remaining: 0, attached: 0, problems: [], verifiedAt: '2026-12-29T17:30:00Z' })
      case '/api/acompanhamento/pastas': return json([{ cardId: input.cardId, key, supplier, number: String(number), attachments: state.attachments, canReadSigned: true }])
      case '/api/acompanhamento/anexo': state.attachments.push({ id: 'x' + state.attachments.length, name: file(), bytes: 1, isUpload: true, mimeType: null }); return json(true)
      case '/api/acompanhamento/referencia': return none()
      case '/api/acompanhamento/xml': return json({ id: 1, created: false })
      case '/api/acompanhamento/pagamento/dados': return json({ lines: [], block: '' })
      case '/api/compras/solicitacoes/conferencia': return json({ message: 'A NF confere com a SC 4501.', block: 'SC 4501: tudo confere.' })
      default: return undefined
    }
  } }
}

/** `trees` põe arquivos em NOTAS, a pasta padrão das notas neste navegador de teste. */
export const mockCapture = (page, api, trees = { 'NOTAS/OUTRO FORNECEDOR 900/leia.txt': Buffer.from('teste') }) => mockOpme(page, api, trees)
