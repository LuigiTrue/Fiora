import { request } from './client'
import type { components } from './schema'

/** Tipo e espécies em vigor de cada produto que o usuário vê, com só os tipos, as espécies e os grupos em uso. */
export type ProductClasses = components['schemas']['ProductClasses']

export async function readProductClasses(signal?: AbortSignal): Promise<ProductClasses> {
  return (await request('/api/estoque/classificacao', { signal })).json()
}
