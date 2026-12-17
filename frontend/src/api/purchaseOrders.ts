import { post, request } from './client'
import type { components } from './schema'

type Schema = components['schemas']
export type PurchaseOrder = Schema['PurchaseOrderView']
export type PurchaseOrderStatus = Schema['PurchaseOrderStatus']
export type SupplierLead = Schema['SupplierLead']
export type ApprovedWithoutOrder = Schema['ApprovedWithoutOrder']
export type OrdersOverview = Schema['OrdersOverview']
export type PurchaseOrderInput = Schema['PurchaseOrderInput']

const base = '/api/compras/ocs'
// OCs do Soul MV registradas no Fiora, entregas conciliadas com as entradas e prazo real por fornecedor.
export const readPurchaseOrders = async (signal?: AbortSignal): Promise<OrdersOverview> => (await request(base, { signal })).json()
export const registerPurchaseOrder = (input: PurchaseOrderInput) => post(base, input)
export const cancelPurchaseOrder = (id: number) => post(`${base}/${id}/cancelamento`)

/** Número da OC com o prefixo "OC" uma vez só: o Soul MV às vezes já traz "OC-123". */
export const ocLabel = (number: string) => /^oc[^a-z]/i.test(number) ? number : 'OC ' + number
export const ocsLabel = (numbers: string[]) => numbers.length === 1 ? ocLabel(numbers[0])
  : numbers.every(n => /^oc[^a-z]/i.test(n)) ? numbers.join(', ') : 'OCs ' + numbers.join(', ')
