import type { ReactNode } from 'react'
import {
  doneLabel, siteLabel, statusLabels, statusTone, type DailyPlan, type DailyProduct, type PickView, type ReplenishmentLine,
  type ReplenishmentLot, type ReplenishmentStatus,
} from '@/api/replenishmentPlan'
import { kindPlurals, type ProductKind } from '@/api/productTypes'
import { days, quantity } from '@/lib/format'
import { date, noExpiry } from '@/features/stock/presentation'

export const failure = (error: unknown, fallback: string) => error instanceof Error ? error.message : fallback
export const plural = (count: number, one: string, many: string) => `${count.toLocaleString('pt-BR')} ${count === 1 ? one : many}`
export const lineKey = (site: string, itemId: number, source: string | null) => `${site}:${itemId}:${source ?? ''}`
const time = (iso: string) => new Date(iso).toLocaleTimeString('pt-BR', { hour: '2-digit', minute: '2-digit', timeZone: 'America/Sao_Paulo' })
export const moment = (iso: string) => new Date(iso).toLocaleString('pt-BR', {
  day: '2-digit', month: '2-digit', hour: '2-digit', minute: '2-digit', timeZone: 'America/Sao_Paulo',
})

/** Grupos por tipo, na ordem da solicitação no Soul MV; sem tipo por último. */
export const kindOrder: (ProductKind | null)[] = ['Medication', 'Solution', 'Material', null]
export const kindTitle = (kind: ProductKind | null) => kind ? kindPlurals[kind] : 'Sem tipo'

export function expiryText(iso: string | null) {
  if (iso == null) return 'Validade não informada'
  return noExpiry(iso) ? 'Sem validade' : 'Vence ' + date(iso)
}

/** Cobertura em dias do estoque que recebe; abaixo de um dia, diz isso em vez de "0 dias". */
export function coverageText(value: number | null) {
  if (value == null) return 'Sem consumo'
  if (value === 0) return 'Zerado'
  return value < 1 ? 'Menos de 1 dia' : days(value)
}

export function pickedText(line: ReplenishmentLine, pick: PickView, me: string) {
  return `${doneLabel(line.source)} por ${pick.actor === me ? 'você' : pick.actor || 'alguém da equipe'} às ${time(pick.at)}`
}

/** De onde vem cada parte: "6 AMP do Fracionamento (1059) + 14 AMP da CAF (999)". */
export function sourcesText(product: DailyProduct) {
  return product.lines.filter(l => l.source).map(l => `${quantity(l.quantity, product.unit)} ${l.source === '999' ? 'da' : 'do'} ${siteLabel(l.source!)}`).join(' + ')
}

/** Falta sem origem: estado que afeta o paciente, dito sem rodeio. O 1059 só pede à CAF ou ao Almoxarifado. */
export function shortfallText(product: DailyProduct, site = '') {
  const supplier = product.kind === 'Material' ? 'no Almoxarifado' : 'na CAF'
  const where = site === '1059' ? supplier : product.kind ? `no 1059 nem ${supplier}` : 'no 1059'
  return `Faltam ${quantity(product.shortfall, product.unit)}: sem saldo ${where}.`
}

/** Marca a parte de uma origem como separada, sem esperar o novo cálculo. */
export function applyPick(product: DailyProduct, source: string, pick: PickView, lots: ReplenishmentLot[]): DailyProduct {
  const lines = product.lines.map(l => l.source !== source ? l : { ...l, pick, lots, quantity: lots.reduce((sum, lot) => sum + lot.quantity, 0) })
  const finished = product.shortfall === 0 && lines.every(l => l.pick)
  return { ...product, lines, status: finished ? 'Separated' : product.status }
}

export function StatusTag({ status }: { status: ReplenishmentStatus }) {
  return <span className="rp-status" data-tone={statusTone[status]}><i aria-hidden="true" />{statusLabels[status]}</span>
}

export function Lots({ lots, unit, className = '' }: { lots: ReplenishmentLot[]; unit: string; className?: string }) {
  return <ul className={'rp-lots ' + className}>{lots.map(lot => <li key={lot.batch}>
    <span className="rp-lot-batch">Lote {lot.batch}</span>
    <span className="rp-lot-qty">{quantity(lot.quantity, unit)}</span>
    <small>{expiryText(lot.expiry)}</small>
  </li>)}</ul>
}

export function Note({ tone = 'info', children }: { tone?: 'info' | 'warning' | 'critical'; children: ReactNode }) {
  return <p className="rp-note" data-tone={tone}>{children}</p>
}

/** Produtos do estoque com algo a fazer hoje (repor, parcial, sem saldo ou já separado). */
export function workload(plan: DailyPlan, site: string) {
  return tally(plan.sites.find(s => s.code === site)?.products ?? [])
}

/** Contagens de uma lista de produtos da reposição. */
export function tally(products: DailyProduct[]) {
  const open = products.filter(p => p.status === 'Replenish' || p.status === 'Partial' || p.status === 'NoStock')
  const separated = products.filter(p => p.status === 'Separated')
  return {
    products,
    open: open.length,
    shortage: products.filter(p => p.status === 'Partial' || p.status === 'NoStock').length,
    separated: separated.length,
    review: products.filter(p => p.review && (p.lines.length > 0 || p.shortfall > 0)).length,
  }
}
