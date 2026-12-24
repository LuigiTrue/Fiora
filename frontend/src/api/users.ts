import { post, request } from './client'
import type { components } from './schema'

type Schema = components['schemas']
export type UserRow = Schema['UserRow']
// O OpenAPI perde o nulo de enum e de registro opcionais.
export type AccessFeature = Omit<Schema['AccessFeature'], 'requires'> & { requires?: Schema['Feature'] | null }
export type AccessStock = Schema['AccessStock']
export type AccessType = Schema['AccessType']
export type UserDirectory = Omit<Schema['UserDirectory'], 'features'> & { features: AccessFeature[] }
export type UserInput = Schema['UserInput']
export type NewUserInput = Schema['NewUserInput']
export type TemporaryPassword = Schema['TemporaryPassword']
export type AuditValues = Schema['AuditValues']
export type AuditRow = Omit<Schema['AuditRow'], 'before' | 'after'> & { before?: AuditValues | null; after?: AuditValues | null }
export type AuditPage = Omit<Schema['AuditPage'], 'rows'> & { rows: AuditRow[] }

const base = '/api/usuarios'

export const readUsers = async (signal?: AbortSignal): Promise<UserDirectory> => (await request(base, { signal })).json()
/** Devolve a senha provisória, que o servidor não mostra de novo. */
export const createUser = async (input: NewUserInput): Promise<TemporaryPassword> => (await post(base, input)).json()
export const saveUser = (id: string, input: UserInput) => post(`${base}/${id}`, input)
export const setUserActive = (id: string, active: boolean) => post(`${base}/${id}/${active ? 'reativacao' : 'desativacao'}`)
export const resetPassword = async (id: string): Promise<TemporaryPassword> => (await post(`${base}/${id}/senha`)).json()
export const readAudit = async (user: string | null, page: number, signal?: AbortSignal): Promise<AuditPage> =>
  (await request(`${base}/auditoria?${new URLSearchParams({ ...(user && { usuario: user }), pagina: String(page) })}`, { signal })).json()

/** Troca a própria senha; as outras sessões do usuário caem. */
export const changePassword = (current: string, password: string) => post('/api/auth/senha', { current, password })
