import { useMemo, useState } from 'react'
import { ArrowRight, Info, PackageCheck } from 'lucide-react'
import { AccessLink } from '@/components/shared/AccessLink'
import { Quantity } from '@/components/shared/Quantity'
import type { HomePanel } from '@/api/dashboard'
import { SectionPanel } from '@/components/fiora/shared'
import { ItemName, Table } from '@/features/stock/presentation'
import { StockSelect } from '@/features/stock/StockSelect'
import { unitLabel } from '@/lib/units'
import { useProductScope } from '@/lib/useProductScope'
import { reference } from './CriticalBlock'
import { Empty, ExportButtons, matches, plural, ScopedEmpty, SearchField, TableFooter, usePaged } from './parts'

export function TransferBlock({ panel }: { panel: HomePanel }) {
  const { transfers, freshness, today } = panel
  const scope = useProductScope()
  const [search, setSearch] = useState('')
  const [asked, setRule] = useState('')
  const reasons = useMemo(() => [...new Set(transfers.map(t => t.rule))], [transfers])
  // O motivo escolhido pode sair da lista com o filtro geral: aí valem todos.
  const rule = reasons.includes(asked) ? asked : ''
  // A ordem vem do servidor: controlados, abastecimento direto, consumo concentrado e tipo do produto.
  const rows = useMemo(() => transfers.filter(t => (!rule || t.rule === rule) && matches(t, search)), [transfers, rule, search])
  const paged = usePaged(rows)
  const products = new Set(transfers.map(t => t.itemId)).size
  const title = 'O que está guardado no lugar errado?'
  return <SectionPanel id="transferencias" className="hd-block" title={title}
    action={transfers.length > 0 && <span className="hd-summary">{plural(transfers.length, 'sugestão', 'sugestões')}<small>{plural(products, 'produto')}</small></span>}>
    {!freshness.sectorTo && <p className="hd-notice"><Info size={16} aria-hidden="true" />
      <span>A regra de consumo concentrado precisa do consumo por setor. Importe o relatório financeiro em <AccessLink to="/DataUpdates">Atualização de dados</AccessLink> para ela entrar na conta.</span></p>}
    {transfers.length ? <>
      <div className="hd-tools">
        <SearchField label="Buscar código ou produto" value={search} onChange={v => { setSearch(v); paged.reset() }} />
        <StockSelect label="Filtrar motivo" value={rule} onChange={v => { setRule(v); paged.reset() }}
          options={[{ value: '', label: 'Todos os motivos' }, ...reasons.map(value => ({ value, label: value }))]} />
      </div>
      <Table title="Sugestões de transferência" numeric={[2]} columns={['Produto', 'Onde está', 'Quantidade', 'Destino sugerido', 'Motivo']}>
        {paged.rows.map(t => <tr key={t.itemId + '-' + t.fromCode}>
          <th scope="row"><ItemName name={t.name} code={t.code} /></th>
          <td data-label="Onde está"><span className="hd-cell">{t.fromName}<small>{t.fromCode}</small></span></td>
          <td className="numeric" data-label="Quantidade"><Quantity value={t.quantity} unit={t.unit} /></td>
          <td data-label="Destino sugerido"><span className="hd-destination"><ArrowRight size={14} aria-hidden="true" />
            <span className="hd-cell">{t.toName}<small>{t.toCode}</small></span></span></td>
          <td data-label="Motivo"><span className="hd-cell"><span className="stk-tag">{t.rule}</span><small>{t.reason}</small></span></td>
        </tr>)}
      </Table>
      {!rows.length && <p className="hd-filtered" role="status">Nenhuma sugestão com esses filtros. Tira algum e tenta de novo.</p>}
      <TableFooter total={rows.length} noun={['sugestão', 'sugestões']} paged={paged}>
        <ExportButtons disabled={!rows.length} build={() => ({
          filename: 'transferencias-' + today, title, sheet: 'Transferências', reference: reference(panel, scope.label),
          columns: [
            { header: 'Código', width: 12 }, { header: 'Produto', width: 48 }, { header: 'Unidade', width: 10 },
            { header: 'Estoque atual', width: 12 }, { header: 'Nome do estoque atual', width: 32 }, { header: 'Quantidade', width: 14 },
            { header: 'Destino', width: 12 }, { header: 'Nome do destino', width: 32 }, { header: 'Regra', width: 28 }, { header: 'Motivo', width: 60 },
          ],
          rows: rows.map(t => [t.code, t.name, unitLabel(t.unit), t.fromCode, t.fromName, t.quantity, t.toCode, t.toName, t.rule, t.reason]),
        })} />
      </TableFooter>
    </> : scope.active ? <ScopedEmpty /> : <Empty icon={PackageCheck} title="Tudo guardado no lugar certo">Sem novidade por aqui: nenhum saldo fora do estoque indicado.</Empty>}
  </SectionPanel>
}
