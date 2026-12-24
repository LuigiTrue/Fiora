import type { ReactNode } from 'react'
import { CircleCheck, Info, OctagonAlert, TriangleAlert } from 'lucide-react'
import type { AlertLevel, ProductSheet, SheetAlert } from '@/api/products'
import { Button } from '@/components/ui/button'
import { day, frequency, plural } from '@/features/home-dashboard/parts'
import { period } from '@/features/stock/presentation'
import { days, money, quantity } from '@/lib/format'

const levels: Record<AlertLevel, { label: string; icon: typeof Info }> = {
  Critico: { label: 'Crítico', icon: OctagonAlert },
  Atencao: { label: 'Atenção', icon: TriangleAlert },
  Informativo: { label: 'Dado', icon: Info },
}

type Text = { title: string; detail?: string }

/**
 * Frase de cada alerta a partir dos campos estruturados do servidor. Estoque, validade, dinheiro e dado divergente
 * ficam sem humor (microcopy do Fiora): o que é, quanto, quando e o que fazer.
 */
export function alertText(alert: SheetAlert, sheet: ProductSheet): Text {
  const unit = sheet.product.unit
  const q = (value: number | null) => quantity(value, unit)
  const { criticalDays, horizonDays } = sheet.thresholds
  switch (alert.kind) {
    case 'Cobertura': return {
      title: `Estoque para ${days(alert.quantity)}, abaixo do limite de ${criticalDays}.`,
      detail: alert.date ? `Mesmo com as SCs no prazo, acaba em ${day(alert.date)}. Faça o pedido de reposição.`
        : 'As SCs no prazo chegam antes de acabar. Confirme as entregas com o fornecedor.',
    }
    case 'Essencial': return {
      title: alert.quantity != null ? `Abaixo do mínimo de ${q(alert.quantity)}${alert.reference ? ` no ${alert.reference}` : ''}.` : 'Sem estoque, e este produto não pode faltar.',
      detail: alert.quantity != null && alert.reference ? 'Traga de outro estoque ou faça o pedido de reposição.' : 'Faça o pedido de reposição.',
    }
    case 'SobDemanda': return {
      title: `Uso esporádico: ${frequency(alert.count ?? 0, sheet.kpis.periods, sheet.kpis.monthlyBasis)}.`,
      detail: 'Por isso o estoque baixo não conta como crítico. Se não pode faltar, defina a criticidade Z ou um mínimo no cadastro.',
    }
    case 'Ruptura': return {
      title: `Pode faltar em ${day(alert.date)}, daqui a ${plural(alert.count ?? 0, 'dia')}.`,
      detail: `A projeção de ${horizonDays} dias já conta as SCs no prazo. Programe a próxima compra.`,
    }
    case 'EntregaVencida': return {
      title: `${plural(alert.count ?? 0, 'SC', 'SCs')} com entrega vencida desde ${day(alert.date)}: ${alert.reference}.`,
      detail: `Faltam ${q(alert.quantity)}, que ficam fora da projeção. Confirme a nova data com o fornecedor.`,
    }
    case 'UnidadeConsumo': return {
      title: `O relatório de consumo vem em ${alert.reference}, mas o cadastro usa ${alert.detail}.`,
      detail: 'Cobertura e projeção ficam de fora até a unidade bater. Confira a unidade na Atualização de dados.',
    }
    case 'Transferencia': return {
      title: `${q(alert.quantity)} fora do estoque indicado (${alert.reference}). Transfira para o ${alert.target}.`,
      detail: alert.detail ?? undefined,
    }
    case 'BaixoGiro': return {
      title: alert.quantity != null ? `Estoque parado: cobre ${days(alert.quantity)} de consumo.` : 'Estoque parado: sem consumo nos últimos meses.',
      detail: [alert.value != null ? `${money(alert.value)} imobilizados.` : null,
        alert.date ? `Último consumo em ${day(alert.date)}.` : 'Sem consumo registrado.',
        'Avalie remanejar ou segurar a próxima compra.'].filter(Boolean).join(' '),
    }
    case 'Validade': return {
      title: `${q(alert.quantity)} em ${plural(alert.count ?? 0, 'lote')} podem vencer antes do uso.`,
      detail: `O primeiro vence em ${day(alert.date)}${alert.value != null ? ` · ${money(alert.value)} em risco` : ''}. Use esses lotes primeiro ou remaneje.`,
    }
    case 'LoteVencido': return {
      title: `${plural(alert.count ?? 0, 'lote vencido', 'lotes vencidos')} ainda no saldo: ${q(alert.quantity)}.`,
      detail: 'Retire do estoque e registre a baixa.',
    }
    case 'SaldoNegativo': return {
      title: `${plural(alert.count ?? 0, 'lote')} com saldo negativo: ${q(alert.quantity)}.`,
      detail: 'Confira as movimentações desse lote no espelho de estoque.',
    }
    case 'ValidadeImplausivel': return {
      title: `${plural(alert.count ?? 0, 'lote')} com validade improvável (antes de 2000 ou distante demais).`,
      detail: 'Confira a validade cadastrada no lote.',
    }
    case 'UnidadeEntrada': return {
      title: `Entradas recentes em ${alert.reference}, mas o cadastro usa ${alert.detail}.`,
      detail: `A última foi em ${day(alert.date)}. Essas notas ficam fora do preço médio.`,
    }
    case 'PrecoAusente': return {
      title: `Sem preço em ${alert.date ? period(alert.date) : 'último mês fechado'} para ${alert.reference}.`,
      detail: 'O valor do consumo desse mês fica incompleto. Importe o relatório financeiro do mês.',
    }
    case 'ValorParcial': return { title: 'Há lote sem preço: o valor em estoque está incompleto.' }
    case 'CategoriaPendente': return {
      title: 'Natureza de uso a confirmar no cadastro.',
      detail: 'Defina a categoria para o produto entrar nas regras certas de transferência e compra.',
    }
    case 'MediaMensal': return {
      title: `Menos de 30 dias de consumo diário nos últimos ${sheet.thresholds.windowDays}.`,
      detail: 'A média usa os 3 últimos meses fechados.',
    }
    case 'Sugestoes': return {
      title: `${plural(alert.count ?? 0, 'sugestão', 'sugestões')} de vínculo na família esperando decisão.`,
    }
    case 'SaldoParcial': return {
      title: 'Este produto também está em estoque que você não vê.',
      detail: 'O saldo mostrado é só dos seus estoques, e o consumo é do hospital inteiro. Cobertura, ruptura e projeção ficam indisponíveis.',
    }
  }
}

/** Alertas por gravidade, cada um com ícone e rótulo do nível (nunca só cor). */
export function AlertList({ sheet, onFamily }: { sheet: ProductSheet; onFamily: () => void }) {
  if (!sheet.alerts.length) return <p className="pd-calm" role="status"><CircleCheck size={16} aria-hidden="true" />Sem novidade: nada pede atenção neste produto agora.</p>
  return <ul className="pd-alerts">{sheet.alerts.map((alert, i) => {
    const { label, icon: Icon } = levels[alert.level]
    const text = alertText(alert, sheet)
    let action: ReactNode = null
    if (alert.kind === 'Sugestoes') action = <Button variant="outline" size="sm" onClick={onFamily}>Ver sugestões</Button>
    return <li key={alert.kind + i} data-level={alert.level}>
      <span className="pd-level" data-level={alert.level}><Icon size={14} aria-hidden="true" />{label}</span>
      <div><p>{text.title}</p>{text.detail && <small>{text.detail}</small>}</div>
      {action}
    </li>
  })}</ul>
}
