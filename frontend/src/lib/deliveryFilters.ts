import type { DeliveryRow, DeliveryStatus } from '@/api/deliveries'

// Filtros do Acompanhamento de Entregas. O endereço guarda a escolha; a conta é feita aqui, sobre o período já lido.
export const deliveryStatus: Record<DeliveryStatus, string> = {
  Pendente: 'Pendente', EntregaParcial: 'Entrega parcial', AConfirmar: 'A confirmar', Recebido: 'Recebido', Cancelado: 'Cancelado',
}
export const terms = { sem: 'Sem prazo', atrasada: 'Atrasadas' }
export type Term = keyof typeof terms
/** Destinos que sempre aparecem no filtro; os demais entram quando o período tem SC deles. */
export const mainDestinations = ['Almoxarifado', 'CAF']

export type DeliveryFilters = { destination: string; product: string; number: string; status: DeliveryStatus | ''; term: Term | '' }
export const filterKeys = ['destino', 'produto', 'sc', 'situacao', 'prazo'] as const

const known = <K extends string>(map: Record<K, string>, value: string | null): K | '' => value != null && Object.hasOwn(map, value) ? value as K : ''
export const readDeliveryFilters = (params: URLSearchParams): DeliveryFilters => ({
  destination: params.get('destino') ?? '', product: params.get('produto') ?? '', number: params.get('sc') ?? '',
  status: known(deliveryStatus, params.get('situacao')), term: known(terms, params.get('prazo')),
})

/** Ainda falta chegar e ninguém informou a data: nem a cotação, nem o comprador. */
export const withoutTerm = (r: Pick<DeliveryRow, 'missing' | 'expected'>) => r.missing > 0 && !r.expected

const plain = (text: string) => text.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLocaleLowerCase('pt-BR')
/** O código da SC vem sem os zeros da esquerda do cadastro: a busca aceita das duas formas. */
const code = (text: string) => text.replace(/^0+(?=\d)/, '')

export function matchesDelivery(r: DeliveryRow, f: DeliveryFilters) {
  const product = plain(f.product.trim()), number = f.number.trim()
  return (!f.destination || r.destination === f.destination)
    && (!product || plain(r.description).includes(product) || code(r.code).includes(code(product)))
    && (!number || r.number.includes(code(number)))
    && (!f.status || r.status === f.status)
    && (!f.term || (f.term === 'sem' ? withoutTerm(r) : r.daysLate > 0))
}
