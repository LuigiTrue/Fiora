import type { CardCheck, CardDocument, InvoiceCard, PendingLinks } from '@/api/tracking'
import { rangeProblem } from '@/lib/period'

/** Situação do cartão, na ordem do filtro. A mesma palavra vai no endereço (`?situacao=`) e vem da API. */
export const cardStatuses = ['aguardando', 'enviar', 'verificar', 'assinado'] as const
export type CardStatus = typeof cardStatuses[number]
export type CardFilter = { term: string; signer: string; status: CardStatus | ''; from: string; to: string }

/** Filtros do Acompanhamento no endereço. Valor desconhecido ou período invertido é ignorado, para um link editado à mão não esconder notas. */
export function readCardFilter(params: URLSearchParams): CardFilter {
  const from = params.get('de') ?? '', to = params.get('ate') ?? ''
  const valid = !rangeProblem({ from, to })
  return { term: params.get('busca') ?? '', signer: params.get('signatario') ?? '', status: cardStatuses.find(s => s === params.get('situacao')) ?? '',
    from: valid ? from : '', to: valid ? to : '' }
}

const names = { term: 'busca', signer: 'signatario', status: 'situacao', from: 'de', to: 'ate' } as const

/** O mesmo endereço com os filtros alterados; o vazio sai do endereço. */
export function writeCardFilter(params: URLSearchParams, patch: Partial<CardFilter>) {
  const next = new URLSearchParams(params)
  for (const [key, value] of Object.entries(patch)) {
    const name = names[key as keyof CardFilter]
    if (value) next.set(name, value)
    else next.delete(name)
  }
  return next
}

const plain = (text: string) => text.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLocaleUpperCase('pt-BR')

/** Documentos do cartão que ainda esperam a assinatura desta pessoa, mesmo que antes dela falte outra. */
export const pendingFor = (card: InvoiceCard, signer: string) => card.documents.filter(d => d.signers.some(s => s.id === signer && !s.signed))

/** Cartões que passam por todos os filtros, do vencimento mais próximo para o mais distante. Sem vencimento, ficam no fim. */
export function filterCards(cards: InvoiceCard[], filter: CardFilter) {
  const term = plain(filter.term.trim())
  return cards.filter(c => (!filter.status || c.status === filter.status) && (!filter.signer || pendingFor(c, filter.signer).length > 0) &&
    // Com período escolhido, o cartão sem vencimento fica de fora: não dá para dizer que ele vence nesses dias.
    (!filter.from || (!!c.due && c.due >= filter.from)) && (!filter.to || (!!c.due && c.due <= filter.to)) &&
    (!term || [c.number, c.supplier, c.quote, c.title].some(text => text && plain(text).includes(term))))
    .sort((a, b) => (a.due ?? '9').localeCompare(b.due ?? '9') || (a.supplier ?? a.title).localeCompare(b.supplier ?? b.title, 'pt-BR') || Number(a.number ?? 0) - Number(b.number ?? 0))
}

/** Quem ainda tem o que assinar na lista, em ordem alfabética, com o número de cartões de cada um. */
export function pendingSigners(cards: InvoiceCard[]) {
  const people = new Map<string, { id: string; name: string; cards: number }>()
  for (const card of cards)
    for (const [id, name] of new Map(card.documents.flatMap(d => d.signers).filter(s => !s.signed).map(s => [s.id, s.name] as const)))
      people.set(id, { id, name, cards: (people.get(id)?.cards ?? 0) + 1 })
  return [...people.values()].sort((a, b) => a.name.localeCompare(b.name, 'pt-BR'))
}

export const documentNames: Record<string, string> = { nota: 'NF', entrada: 'Entrada', cotacao: 'Cotação' }
const joined = (items: string[]) => items.length < 2 ? items.join('') : items.slice(0, -1).join(', ') + ' e ' + items.at(-1)
const missing = (document: CardDocument) => document.signers.filter(s => !s.signed).map(s => s.name)

/** O que falta no cartão, em uma linha: quem não assinou cada documento e o que não foi enviado. */
export function pendingText(card: InvoiceCard, signer?: string) {
  if (card.status === 'verificar') return card.problems[0] ?? 'Verifique as assinaturas para identificar a nota.'
  if (signer) return 'Falta em ' + joined(pendingFor(card, signer).map(d => documentNames[d.kind] ?? d.kind))
  return [...card.documents.filter(d => d.status === 'aguardando').map(d => (documentNames[d.kind] ?? d.kind) + ': falta ' + (joined(missing(d)) || 'assinatura')),
    ...card.documents.filter(d => d.status === 'conferir').map(d => (documentNames[d.kind] ?? d.kind) + ': envio sem confirmação'),
    card.status === 'enviar' && 'Sem envio: ' + joined(card.documents.filter(d => d.status === 'semenvio').map(d => documentNames[d.kind] ?? d.kind))].filter(Boolean).join(' · ')
}

/**
 * Texto dos links pendentes para colar em uma mensagem: nome do documento e o link logo abaixo. `grouped` põe o nome de cada
 * signatário antes dos documentos dele; com o filtro por signatário, a lista já é de uma pessoa só.
 */
export function linksText(links: PendingLinks, grouped: boolean) {
  return links.signers.map(signer => [...(grouped ? [signer.name + ':'] : []), ...signer.documents.map(d => d.title + '\n' + d.link)].join('\n\n')).join(grouped ? '\n\n\n' : '\n\n')
}

export type CheckReport = { total: number; attached: number; problems: string[]; verifiedAt?: string | null }

/**
 * Repete a verificação até acabar a lista: o servidor confere poucos cartões por pedido. No limite do Trello ou do Autentique (429),
 * espera e continua de onde parou.
 */
export async function verifyAll(ask: (run?: string) => Promise<CardCheck>, progress: (done: number, total: number) => void, wait: (seconds: number) => Promise<void>): Promise<CheckReport> {
  const problems = new Set<string>()
  let attached = 0, run: string | undefined, pauses = 0
  for (;;) {
    let step: CardCheck
    try { step = await ask(run) }
    catch (error) {
      if ((error as { status?: number }).status !== 429 || ++pauses > 6) throw error
      await wait(15)
      continue
    }
    run = step.run
    attached += step.attached
    step.problems.forEach(text => problems.add(text))
    progress(step.total - step.remaining, step.total)
    if (step.remaining <= 0) return { total: step.total, attached, problems: [...problems], verifiedAt: step.verifiedAt }
  }
}
