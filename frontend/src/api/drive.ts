import { post, request } from './client'
import type { components } from './schema'

export type DriveStatus = components['schemas']['DriveStatus']
export type DriveConnection = components['schemas']['DriveConnection']
export type DriveIndexStatus = components['schemas']['DriveIndexStatus']
export type DriveFolder = components['schemas']['DriveFolderMatch']
export type DriveFile = components['schemas']['DriveFileView']
export type QuotationLink = components['schemas']['QuotationLinkView']
export type DriveQuotation = components['schemas']['DriveQuotationResult']

export async function driveStatus(signal?: AbortSignal): Promise<DriveStatus> {
  return (await request('/api/google-drive/status', { signal })).json()
}

// O consentimento do Google exige navegação de página inteira. O retorno volta para Configurações.
export function connectDrive() {
  window.location.assign('/api/google-drive/conectar')
}

export async function testDrive(signal?: AbortSignal): Promise<DriveConnection> {
  return (await post('/api/google-drive/teste', undefined, signal)).json()
}

export async function disconnectDrive(signal?: AbortSignal) {
  await post('/api/google-drive/desconectar', undefined, signal)
}

export async function rebuildDriveIndex(signal?: AbortSignal): Promise<DriveIndexStatus> {
  return (await post('/api/google-drive/indice', undefined, signal)).json()
}

export async function findQuotation(quotation: string, signal?: AbortSignal): Promise<DriveQuotation> {
  return (await post('/api/google-drive/cotacoes/busca', { quotation }, signal)).json()
}

export async function quotationFiles(folderId: string, quotation: string | undefined, signal?: AbortSignal): Promise<DriveFile[]> {
  return (await post('/api/google-drive/cotacoes/arquivos', { folderId, quotation: quotation || null }, signal)).json()
}

export async function linkQuotation(quotation: string, folderId: string, signal?: AbortSignal): Promise<QuotationLink> {
  return (await post('/api/google-drive/cotacoes/vinculo', { quotation, folderId }, signal)).json()
}

// O nome vem do servidor: documentos do Google exportados para PDF ganham a extensão .pdf.
export async function driveFile(fileId: string, signal?: AbortSignal) {
  const response = await post('/api/google-drive/arquivo', { fileId }, signal)
  const header = response.headers.get('X-Drive-Name')
  let name = ''
  try { name = header ? decodeURIComponent(header) : '' } catch { name = '' }
  return { name, data: new Uint8Array(await response.arrayBuffer()) }
}
