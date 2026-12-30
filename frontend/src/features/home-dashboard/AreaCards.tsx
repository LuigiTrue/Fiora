import { ClipboardList, FileWarning, PackageMinus, Truck } from 'lucide-react'
import { readAreas } from '@/api/dashboard'
import { useAccess } from '@/auth/SessionProvider'
import { StatCard } from '@/components/fiora/shared'
import { Button } from '@/components/ui/button'
import { count, stamp } from '@/lib/format'
import { useServiceRead } from '@/lib/useServiceRead'
import { deliveriesHref, trackingHref } from '@/modules'
import { CardsSkeleton } from './HomeSkeleton'
import { plural } from './parts'

const unit = (n: number, one: string, many: string) => n === 1 ? one : many

/** Compras, notas fiscais e reposição: um número por cartão, e cada cartão abre a tela dele já filtrada. */
export function AreaCards() {
  const { can } = useAccess()
  // Sem nenhuma das três áreas a API não teria o que responder.
  return can('SolicitationsView', 'InvoicesView', 'ReplenishmentView') ? <Cards /> : null
}

function Cards() {
  const { data, loading, error, retry } = useServiceRead(readAreas)
  if (loading) return <div aria-busy="true"><span className="sr-only" role="status">Buscando compras, notas e reposição…</span><CardsSkeleton /></div>
  if (error || !data) return <p className="hd-notice hd-areas-error" role="alert">
    <span>Os indicadores de compras, notas e reposição não carregaram. Confere a conexão e tenta de novo.</span>
    <Button variant="outline" size="sm" onClick={retry}>Tentar de novo</Button></p>
  const { purchases, invoices, replenishment } = data
  if (!purchases && !invoices && !replenishment?.length) return null
  const short = replenishment?.reduce((n, site) => n + site.products, 0) ?? 0
  return <nav className="stats-grid hd-kpis" aria-label="Compras, notas e reposição">
    {purchases && <><StatCard href={deliveriesHref()} icon={ClipboardList} title="SCs em aberto" value={count(purchases.open)} unit={unit(purchases.open, 'SC', 'SCs')}
      description={purchases.open ? plural(purchases.items, 'item a receber', 'itens a receber') : 'Nada a receber'} />
    <StatCard href={deliveriesHref({ prazo: 'atrasada' })} icon={Truck} title="Entregas atrasadas" value={count(purchases.late)} unit={unit(purchases.late, 'item', 'itens')}
      tone={purchases.late ? 'warning' : 'regular'}
      description={purchases.withoutTerm ? `${count(purchases.withoutTerm)} sem data prevista` : purchases.items ? 'Todos com data prevista' : 'Nada a receber'} /></>}
    {invoices && <StatCard href={trackingHref('aguardando')} icon={FileWarning} title="Notas a assinar" value={invoices.readAt ? count(invoices.pending) : '—'}
      unit={invoices.readAt ? unit(invoices.pending, 'nota', 'notas') : undefined} tone={!invoices.readAt ? undefined : invoices.pending ? 'warning' : 'regular'}
      description={!invoices.readAt ? 'Assinaturas ainda não verificadas' : `De ${count(invoices.listed)} na lista, em ${stamp(invoices.readAt)}`} />}
    {replenishment && replenishment.length > 0 && <StatCard href="/Reposicao?aba=indicadores" icon={PackageMinus} title="Faltas na reposição" value={count(short)} unit={unit(short, 'produto', 'produtos')}
      tone={short ? 'critical' : 'regular'} description={replenishment.map(site => `${site.site}: ${count(site.products)}`).join(' · ')} />}
  </nav>
}
