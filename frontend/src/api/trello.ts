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
export type CardDraft = Omit<components['schemas']['InvoiceCardRequest'], 'key' | 'sandbox'>

export async function prepareCard(key: string, sandbox: boolean, signal: AbortSignal): Promise<CardPlan> {
  return (await post('/api/trello/notas/preparar', { key, sandbox }, signal)).json()
}

export async function createCard(key: string, sandbox: boolean, draft: CardDraft, signal: AbortSignal): Promise<CardPlan> {
  const { listId, labelIds, title, description, due, templateId, taskIds, checkedIds, quotation } = draft
  return (await post('/api/trello/notas/cartao', {
    key, sandbox, listId, labelIds, title, description, due, templateId, taskIds, checkedIds, quotation,
  }, signal)).json()
}

export async function completeChecklist(key: string, sandbox: boolean, signal: AbortSignal): Promise<CardPlan> {
  return (await post('/api/trello/notas/checklist', { key, sandbox }, signal)).json()
}
