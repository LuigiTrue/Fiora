import { post, request } from './client'
import type { components } from './schema'

type Data = components['schemas']
export type List = Data['TrelloList']
export type Options = Data['TrackingOptions']
export type CardPanel = Data['CardPanel']
export type InvoiceCard = Data['InvoiceCard']
export type CardDocument = Data['CardDocument']
export type InvoiceCardPage = Data['InvoiceCardPage']
export type CardCheck = Data['CardCheck']
export type PendingLinks = Data['PendingLinks']

/** Cartões de nota fiscal da lista do Trello, com as assinaturas da última verificação. Não consulta o Autentique. */
export async function cards(signal?: AbortSignal): Promise<CardPanel> {
  return (await request('/api/acompanhamento/cartoes',{signal})).json()
}
export async function card(cardId: string, signal?: AbortSignal): Promise<InvoiceCardPage> {
  return (await request(`/api/acompanhamento/cartoes/${encodeURIComponent(cardId)}`,{signal})).json()
}
/** Marca ou desmarca um item do checklist no cartão do Trello. */
export async function checkTask(cardId: string, itemId: string, complete: boolean, signal?: AbortSignal): Promise<InvoiceCardPage> {
  return (await post(`/api/acompanhamento/cartoes/${encodeURIComponent(cardId)}/checklist`,{itemId,complete},signal)).json()
}
/** Um lote da verificação de assinaturas. Repita com `run` enquanto `remaining` for maior que zero. */
export async function verifyCards(input: Data['CardCheckInput'], signal?: AbortSignal): Promise<CardCheck> {
  return (await post('/api/acompanhamento/cartoes/verificar',input,signal)).json()
}
export async function pendingLinks(ids: string[], signer?: string, signal?: AbortSignal): Promise<PendingLinks> {
  return (await post('/api/acompanhamento/cartoes/links',{cards:ids,signer:signer || null},signal)).json()
}

export async function lists(signal: AbortSignal): Promise<List[]> {
  return (await request('/api/acompanhamento/listas',{signal})).json()
}
export async function options(signal?: AbortSignal): Promise<Options> {
  return (await request('/api/acompanhamento/opcoes',{signal})).json()
}
export const configure = (data: Options) => post('/api/acompanhamento/opcoes',data)
/** Atualiza as fichas das notas pela lista do Trello, inclusive as de cartões novos. */
export async function sync(id?: number, signal?: AbortSignal): Promise<Data['SyncResult']> {
  const limit = AbortSignal.timeout(90000)
  return (await post('/api/acompanhamento/sincronizar',{id},signal ? AbortSignal.any([signal,limit]) : limit)).json()
}
export async function register(data: FormData): Promise<Data['Registration']> {
  return (await post('/api/acompanhamento/xml',data)).json()
}
export const saveReference = (key: string,pdf: string) => post('/api/acompanhamento/referencia',{key,pdf})

export type InvoiceProducts = Data['InvoiceProductList']
export type InvoiceProduct = Data['InvoiceProductView']
export type SolicitationOption = Data['SolicitationOption']
/** Registro de Produtos do card: o que chegou nesta NF, com a SC quando houver. */
export async function invoiceProducts(id: number, signal?: AbortSignal): Promise<InvoiceProducts> {
  return (await request(`/api/acompanhamento/${id}/produtos`,{signal})).json()
}
export async function addInvoiceProduct(id: number, data: Data['InvoiceProductInput']): Promise<InvoiceProducts> {
  return (await post(`/api/acompanhamento/${id}/produtos`,data)).json()
}
export async function removeInvoiceProduct(id: number, productId: number): Promise<InvoiceProducts> {
  return (await post(`/api/acompanhamento/${id}/produtos/${productId}/exclusao`)).json()
}
/** SCs abertas do produto, com o que ainda falta chegar de cada uma. */
export async function productSolicitations(itemId: number, signal?: AbortSignal): Promise<SolicitationOption[]> {
  return (await request(`/api/acompanhamento/solicitacoes/${itemId}`,{signal})).json()
}

export type PaymentDetails = Data['PaymentDetailsView']
export const paymentMarkers = { start: '--- Dados para pagamento ---', end: '--- Fim dos dados para pagamento ---' }
/** Sugestão de dados bancários a partir das informações complementares da NF. Sem padrão garantido. */
export async function paymentSuggestion(text: string, signal?: AbortSignal): Promise<PaymentDetails> {
  return (await post('/api/acompanhamento/pagamento/dados',{text},signal)).json()
}
/** Remove do cartão as versões sem assinatura (ou assinaturas antigas) do documento mantido. */
export async function replaceAttachments(cardId: string, key: string, name: string, signal?: AbortSignal): Promise<Data['ReplaceResult']> {
  return (await post('/api/acompanhamento/anexos/substituir',{cardId,key,name},signal)).json()
}
