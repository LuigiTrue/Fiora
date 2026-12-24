import type { components } from './schema'

/** Base do tipo na Reposição: medicamento e soro vêm da CAF; material, do Almoxarifado. Os tipos em si são cadastrados em Configurações. */
export type ProductKind = components['schemas']['ProductKind']
export const kindPlurals: Record<ProductKind, string> = { Medication: 'Medicamentos', Solution: 'Soros', Material: 'Materiais' }
