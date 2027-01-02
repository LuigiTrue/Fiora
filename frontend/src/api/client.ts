import type { components, paths } from './schema'

export type Session = components['schemas']['SessionResponse']
export type Feature = components['schemas']['Feature']
export type LoginInput = components['schemas']['LoginRequest']
export type CsvKind = 'Consumo' | 'Financeiro' | 'Entradas'
export type SupplySite = '997' | '998' | '1059'
type ApiPath = keyof paths | `/api/acompanhamento/cartoes/${string}` | `/api/opme/processos?ano=${number}` | '/api/inicio/areas' | `/api/usuarios/${string}` | `/api/acompanhamento/${number}` | `/api/acompanhamento/${number}/revisar` | `/api/acompanhamento/${number}/pagamento` | `/api/acompanhamento/${number}/produtos` | `/api/acompanhamento/${number}/produtos/${number}/exclusao` | `/api/acompanhamento/solicitacoes/${number}` | `/api/estoque/indicadores?${string}` | `/api/reposicao/${SupplySite}/contagens` | `/api/reposicao/separacoes/${string}/exclusao` | `/api/reposicao/fracionamento?dias=${number}` | '/api/estoque/configuracoes/estoques' | `/api/estoque/configuracoes/produtos${'?' | '/'}${string}` | `/api/estoque/configuracoes/estoques/${number}/${'pedido' | 'nome'}` | `/api/estoque/configuracoes/estoques/${number}/produtos?${string}` | `/api/estoque/configuracoes/estoques/${number}/produtos/${number}` | `/api/estoque/configuracoes/estoques/${number}/produtos/vinculos` | `/api/estoque/configuracoes/${'tipos' | 'especies' | 'grupos'}${'' | `/${number}` | `/${number}/exclusao`}` | '/api/estoque/configuracoes/carrinhos' | `/api/estoque/configuracoes/carrinhos/${number}` | `/api/estoque/configuracoes/carrinhos/${number}/exclusao` | `/api/estoque/itens?${string}` | '/api/estoque/atencao' | '/api/estoque/atencao/limites' | '/api/estoque/criticos/sem-entrada' | `/api/estoque/criticos/${number}/${'retirada' | 'retorno'}` | `/api/importacoes/${CsvKind}/${'previa' | 'confirmacao' | 'descarte'}` | `/api/importacoes/historico?pagina=${number}` | `/api/compras/pedidos${string}` | '/api/importacoes/posicao' | `/api/inteligencia/abc-xyz?${string}` | '/api/inteligencia/acuracia' | `/api/inteligencia/criticidade/${number}` | `/api/inteligencia/criticidade/${number}/historico` | `/api/estoque/produtos?${string}` | `/api/estoque/produtos/${string}` | `/api/compras/solicitacoes?${string}` | '/api/compras/entregas' | `/api/compras/entregas?${string}` | `/api/compras/entregas/historico?${string}` | `/api/compras/solicitacoes/${'drive' | 'drive/periodo' | 'arquivo' | 'conferencia'}` | `/api/compras/solicitacoes/produtos?${string}` | `/api/compras/solicitacoes/${number}/${'encerramento' | 'reabertura'}`
type Csrf = components['schemas']['CsrfResponse']

export const sessionRecheck = 'fv-session-recheck'

export class ApiError extends Error {
  constructor(readonly status: number, message: string, readonly issues: components['schemas']['ConsumptionImportIssueDto'][] = []) { super(message) }
}

export async function request(path: ApiPath, options?: RequestInit) {
  const response = await fetch(path, { credentials: 'same-origin', cache: 'no-store', ...options })
  if (!response.ok) {
    if ((response.status === 401 || response.status === 403) && !path.startsWith('/api/auth/')) {
      window.dispatchEvent(new Event(sessionRecheck))
    }
    const problem = await response.json().catch(() => null)
    const fallback = response.status === 403 ? 'Seu perfil não tem permissão para esta operação.' : response.status === 401 ? 'Sua sessão expirou.' : 'O servidor não concluiu essa operação. Confere a conexão e tenta de novo em alguns segundos.'
    const fields = problem?.errors && Object.values(problem.errors).flat().join(' ')
    throw new ApiError(response.status, fields || problem?.detail || problem?.title || fallback, problem?.issues ?? [])
  }
  return response
}

type TrackingInput = components['schemas']['TrackingFilter' | 'ReviewInvoice' | 'TrackingOptions' | 'ManualInvoice' | 'FolderQuery' | 'SyncTarget' | 'InvoiceReference' | 'ReplaceInput' | 'PaymentText' | 'PaymentBlock' | 'CardCheckInput' | 'CardTaskInput' | 'CardLinksInput']
type DocumentInput = components['schemas']['DriveSearch' | 'DriveFolderQuery' | 'DriveFileQuery' | 'QuotationLinkInput' | 'SupportingKey' | 'SupportingLookup' | 'InvoiceEntryInput' | 'InvoiceEntryKey']
type OpmeInput = components['schemas']['OpmeKeyInput' | 'OpmeSave' | 'OpmeCardInput' | 'OpmeLinkInput' | 'OpmeSupplierInput']
export async function post(path: ApiPath, data?: OpmeInput | components['schemas']['NewUserInput' | 'UserInput' | 'PasswordInput'] | TrackingInput | DocumentInput | components['schemas']['InvoiceCardRequest' | 'InvoiceCardUse'] | components['schemas']['SigningDefaults'] | components['schemas']['SigningLookup'] | components['schemas']['PhysicalCheck'] | LoginInput | FormData | { ticket: string } | components['schemas']['InvoiceCaptureRequest'] | components['schemas']['InvoiceProductInput'] | components['schemas']['UpdateItemCriticalityDto'] | components['schemas']['PurchaseRoleInput' | 'StockNameInput' | 'StockProductInput' | 'StockLinksInput' | 'CatalogProductInput' | 'BulkInput' | 'BulkUndo' | 'TypeInput' | 'SpeciesInput' | 'GroupInput' | 'GroupOrderInput' | 'PickInput' | 'KitTypeInput' | 'DeliveryInput' | 'FamilyLinkInput' | 'SolicitationCheckInput' | 'SolicitationPeriodInput'] | components['schemas']['CreateOrderInput' | 'VersionInput' | 'StageInput' | 'ReviewInput' | 'AdjustInput' | 'ClassifyInput' | 'VerifyInput' | 'AlertLimits' | 'DismissalInput'], signal?: AbortSignal, keepalive = false) {
  // keepalive deixa a gravação terminar mesmo se a aba for fechada logo depois (salvamento ao sair da tela).
  const csrf: Csrf = await (await request('/api/auth/csrf', { signal, keepalive })).json()
  const multipart = data instanceof FormData
  return request(path, {
    method: 'POST', signal, keepalive,
    headers: { 'X-CSRF-TOKEN': csrf.token, ...(multipart ? {} : { 'Content-Type': 'application/json' }) },
    body: multipart ? data : data && JSON.stringify(data),
  })
}

export async function session(): Promise<Session | null> {
  try { return await (await request('/api/auth/me')).json() }
  catch (error) {
    if (error instanceof ApiError && error.status === 401) return null
    throw error
  }
}

export const login = (input: LoginInput) => post('/api/auth/login', input)
export const logout = () => post('/api/auth/logout')
