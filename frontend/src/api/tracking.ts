import { post, request } from './client'
import type { components } from './schema'

type Data = components['schemas']
export type Panel = Data['TrackingResult']
export type Filter = Data['TrackingFilter']
export type Detail = Data['InvoiceDetail']
export type Review = Data['ReviewInvoice']
export type List = Data['TrelloList']

export async function panel(filter: Filter, signal?: AbortSignal): Promise<Panel> {
  return (await post('/api/acompanhamento/painel',filter,signal)).json()
}
export async function detail(id: number, signal?: AbortSignal): Promise<Detail> {
  return (await request(`/api/acompanhamento/${id}`,{signal})).json()
}
export async function lists(signal: AbortSignal): Promise<List[]> {
  return (await request('/api/acompanhamento/listas',{signal})).json()
}
export async function sync(id?: number): Promise<Data['SyncResult']> {
  return (await post('/api/acompanhamento/sincronizar',{id},AbortSignal.timeout(90000))).json()
}
export async function register(data: FormData | Data['ManualInvoice']): Promise<Data['Registration']> {
  return (await post(data instanceof FormData ? '/api/acompanhamento/xml' : '/api/acompanhamento/manual',data)).json()
}
export const review = (id: number,data: Review) => post(`/api/acompanhamento/${id}/revisar`,data)
export const configure = (data: Panel['options']) => post('/api/acompanhamento/opcoes',data)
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
export type CardPayment = Data['CardPayment']
export const paymentMarkers = { start: '--- Dados para pagamento ---', end: '--- Fim dos dados para pagamento ---' }
/** Sugestão de dados bancários a partir das informações complementares da NF. Sem padrão garantido. */
export async function paymentSuggestion(text: string, signal?: AbortSignal): Promise<PaymentDetails> {
  return (await post('/api/acompanhamento/pagamento/dados',{text},signal)).json()
}
export async function invoicePayment(id: number, signal?: AbortSignal): Promise<CardPayment> {
  return (await request(`/api/acompanhamento/${id}/pagamento`,{signal})).json()
}
export async function saveInvoicePayment(id: number, block: string): Promise<CardPayment> {
  return (await post(`/api/acompanhamento/${id}/pagamento`,{block})).json()
}
/** Remove do cartão as versões sem assinatura (ou assinaturas antigas) do documento mantido. */
export async function replaceAttachments(cardId: string, key: string, name: string, signal?: AbortSignal): Promise<Data['ReplaceResult']> {
  return (await post('/api/acompanhamento/anexos/substituir',{cardId,key,name},signal)).json()
}
