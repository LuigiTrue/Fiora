import { useMemo, useState } from 'react'
import { Link } from 'react-router-dom'
import { ArrowRight, Info, PackageCheck } from 'lucide-react'
import type { HomePanel } from '@/api/dashboard'
import { SectionPanel } from '@/components/fiora/shared'
import { ItemName, Table } from '@/features/stock/presentation'
import { StockSelect } from '@/features/stock/StockSelect'
import { percent, quantity } from '@/lib/format'
import { reference } from './CriticalBlock'
import { Empty, ExportButtons, matches, plural, SearchField, TableFooter, usePaged } from './parts'

export function TransferBlock({ panel }: { panel: HomePanel }) {
  const { transfers, rules, freshness, today } = panel
  const [search, setSearch] = useState('')
  const [rule, setRule] = useState('')
  const reasons = useMemo(() => [...new Set(transfers.map(t => t.rule))], [transfers])
  // A ordem vem do servidor: controlados, abastecimento direto, consumo concentrado e tipo do produto.
  const rows = useMemo(() => transfers.filter(t => (!rule || t.rule === rule) && matches(t, search)), [transfers, rule, search])
  const paged = usePaged(rows)
  const products = new Set(transfers.map(t => t.itemId)).size
  const title = 'O que está guardado no lugar errado?'
  const share = percent(rules.concentration, { fraction: true })
  return <SectionPanel id="transferencias" className="hd-block" title={title}
    description={`Controlados e itens de abastecimento direto vão para o 997; insumos de hemodiálise, CME e nutrição enteral, para o estoque do setor; e o que um setor consome sozinho (${share} ou mais em 6 meses), para o estoque dele.`}
    action={transfers.length > 0 && <span className="hd-summary">{plural(transfers.length, 'sugestão', 'sugestões')}<small>{plural(products, 'produto')}</small></span>}>
    {!freshness.sectorTo && <p className="hd-notice"><Info size={16} aria-hidden="true" />
      <span>A regra de consumo concentrado precisa do consumo por setor. Importe o relatório financeiro em <Link to="/DataUpdates">Atualização de dados</Link> para ela entrar na conta.</span></p>}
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
          <td className="numeric" data-label="Quantidade">{quantity(t.quantity, t.unit)}</td>
          <td data-label="Destino sugerido"><span className="hd-destination"><ArrowRight size={14} aria-hidden="true" />
            <span className="hd-cell">{t.toName}<small>{t.toCode}</small></span></span></td>
          <td data-label="Motivo"><span className="hd-cell"><span className="stk-tag">{t.rule}</span><small>{t.reason}</small></span></td>
        </tr>)}
      </Table>
      {!rows.length && <p className="hd-filtered" role="status">Nenhuma sugestão com esses filtros. Tira algum e tenta de novo.</p>}
      <TableFooter total={rows.length} noun={['sugestão', 'sugestões']} paged={paged}>
        <ExportButtons disabled={!rows.length} build={() => ({
          filename: 'transferencias-' + today, title, sheet: 'Transferências', reference: reference(panel),
          columns: [
            { header: 'Código', width: 12 }, { header: 'Produto', width: 48 }, { header: 'Unidade', width: 10 },
            { header: 'Estoque atual', width: 12 }, { header: 'Nome do estoque atual', width: 32 }, { header: 'Quantidade', width: 14 },
            { header: 'Destino', width: 12 }, { header: 'Nome do destino', width: 32 }, { header: 'Regra', width: 28 }, { header: 'Motivo', width: 60 },
          ],
          rows: rows.map(t => [t.code, t.name, t.unit, t.fromCode, t.fromName, t.quantity, t.toCode, t.toName, t.rule, t.reason]),
        })} />
      </TableFooter>
    </> : <Empty icon={PackageCheck} title="Tudo guardado no lugar certo">Sem novidade por aqui: nenhum saldo fora do estoque indicado.</Empty>}
  </SectionPanel>
}
