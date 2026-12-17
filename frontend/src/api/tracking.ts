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
export type OrderOption = Data['OrderOption']
/** Registro de Produtos do card: o que chegou nesta NF, com a OC quando houver. */
export async function invoiceProducts(id: number, signal?: AbortSignal): Promise<InvoiceProducts> {
  return (await request(`/api/acompanhamento/${id}/produtos`,{signal})).json()
}
export async function addInvoiceProduct(id: number, data: Data['InvoiceProductInput']): Promise<InvoiceProducts> {
  return (await post(`/api/acompanhamento/${id}/produtos`,data)).json()
}
export async function removeInvoiceProduct(id: number, productId: number): Promise<InvoiceProducts> {
  return (await post(`/api/acompanhamento/${id}/produtos/${productId}/exclusao`)).json()
}
/** OCs registradas do produto, com o que as NFs já registraram contra cada uma. */
export async function productOrders(itemId: number, signal?: AbortSignal): Promise<OrderOption[]> {
  return (await request(`/api/acompanhamento/ocs/${itemId}`,{signal})).json()
}
