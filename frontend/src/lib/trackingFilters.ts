/** Filtro de pendência do Acompanhamento de NFs no endereço (`?pendencia=`) e o indicador da API que ele escolhe. */
export const pendencies = {
  pendentes: 'open', vencidas: 'late', vencendo: 'urgent', conferir: 'review', encaminhadas: 'sent',
  'valor-encaminhado': 'sentValue', 'valor-pendente': 'openValue',
  'carta-de-correcao': 'correction', 'nf-assinada': 'signed', boleto: 'slip', cotacao: 'quote', 'numero-da-cotacao': 'number',
  'sem-contrato': 'contract', 'contrato-errado': 'divergent', pagamento: 'payment', checklist: 'checklist',
} as const
export type Pendency = keyof typeof pendencies

/** Endereço editado à mão ou valor desconhecido: mostra a lista inteira. */
export function readPendency(params: URLSearchParams) {
  const asked = params.get('pendencia') ?? ''
  return Object.hasOwn(pendencies, asked) ? pendencies[asked as Pendency] : null
}

/** O mesmo endereço com outro indicador; "all" ou vazio tira o filtro. */
export function withPendency(params: URLSearchParams, metric?: string | null) {
  const next = new URLSearchParams(params)
  const slug = Object.entries(pendencies).find(([, id]) => id === metric)?.[0]
  if (slug) next.set('pendencia', slug)
  else next.delete('pendencia')
  return next
}
