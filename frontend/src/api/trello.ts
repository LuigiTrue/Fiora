import { post, request } from './client'
import type { components } from './schema'

export type TrelloStatus = components['schemas']['TrelloStatus']
export type TrelloConnection = components['schemas']['TrelloConnection']

export async function trelloStatus(signal: AbortSignal): Promise<TrelloStatus> {
  return (await request('/api/trello/status', { signal })).json()
}

export async function testTrello(signal: AbortSignal): Promise<TrelloConnection> {
  return (await request('/api/trello/conexao', { signal })).json()
}

export type CardPlan = components['schemas']['InvoiceCardPlan']
export type CardLink = components['schemas']['TrelloCardLink']
export type CardDraft = Omit<components['schemas']['InvoiceCardRequest'], 'key' | 'sandbox' | 'confirmed'>

export async function prepareCard(key: string, sandbox: boolean, signal: AbortSignal): Promise<CardPlan> {
  return (await post('/api/trello/notas/preparar', { key, sandbox }, signal)).json()
}

/** `confirmed` cria outro cartão mesmo com um registro anterior desta nota, depois que a pessoa responde ao aviso. */
export async function createCard(key: string, sandbox: boolean, draft: CardDraft, confirmed: boolean, signal: AbortSignal): Promise<CardPlan> {
  const { listId, labelIds, title, description, due, templateId, taskIds, checkedIds, quotation } = draft
  return (await post('/api/trello/notas/cartao', {
    key, sandbox, listId, labelIds, title, description, due, templateId, taskIds, checkedIds, quotation, confirmed,
  }, signal)).json()
}

export async function completeChecklist(key: string, sandbox: boolean, signal: AbortSignal): Promise<CardPlan> {
  return (await post('/api/trello/notas/checklist', { key, sandbox }, signal)).json()
}

/** Continua com o cartão que a nota já tem, sem criar outro. */
export async function continueWithCard(key: string, sandbox: boolean, cardId: string, signal: AbortSignal): Promise<CardPlan> {
  return (await post('/api/trello/notas/cartao/existente', { key, sandbox, cardId }, signal)).json()
}
