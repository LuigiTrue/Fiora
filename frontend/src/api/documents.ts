import { post } from './client'
import type { components } from './schema'

export type CardFolder = components['schemas']['CardFolder']

export async function folders(target: components['schemas']['FolderQuery'], signal: AbortSignal): Promise<CardFolder[]> {
  return (await post('/api/acompanhamento/pastas', target, signal)).json()
}

export async function signedVersion(chave: string, signal: AbortSignal) {
  const response = await post('/api/autentique/versao', { chave }, signal)
  if (response.status !== 204) return new Uint8Array(await response.arrayBuffer())
}

export async function attach(card: CardFolder, file: File, signal: AbortSignal): Promise<boolean> {
  const form = new FormData()
  form.set('CardId', card.cardId)
  form.set('Key', card.key)
  form.set('File', file)
  return (await post('/api/acompanhamento/anexo', form, signal)).json()
}
