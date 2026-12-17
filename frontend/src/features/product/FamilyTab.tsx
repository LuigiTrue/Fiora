import { useState } from 'react'
import { Link } from 'react-router-dom'
import { Link2, Link2Off, Lock, Sparkles } from 'lucide-react'
import { confirmLink, rejectLink, type ProductHit, type ProductSheet, type SheetMember } from '@/api/products'
import { SectionPanel } from '@/components/fiora/shared'
import { Button } from '@/components/ui/button'
import { Dialog, DialogClose, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle, DialogTrigger } from '@/components/ui/dialog'
import { Empty, plural } from '@/features/home-dashboard/parts'
import { Table } from '@/features/stock/presentation'
import { money, percent, quantity } from '@/lib/format'
import { productHref } from '@/modules'
import { ProductSearch } from './ProductSearch'

type Change = (run: () => Promise<unknown>, done: string) => Promise<boolean>

/** Executa a mudança de vínculo, avisa o resultado e recarrega a ficha. O erro do servidor (409) já vem em português. */
function useChange(reload: () => void) {
  const [busy, setBusy] = useState(false)
  const [message, setMessage] = useState<{ text: string; error: boolean }>()
  const change: Change = async (run, done) => {
    setBusy(true)
    setMessage(undefined)
    try {
      await run()
      setMessage({ text: done, error: false })
      reload()
      return true
    } catch (error) {
      setMessage({ text: error instanceof Error ? error.message : 'O vínculo não foi salvo. Tenta de novo em alguns segundos.', error: true })
      return false
    } finally {
      setBusy(false)
    }
  }
  return { busy, message, change }
}

function Unlink({ member, master, busy, change }: { member: SheetMember; master: SheetMember; busy: boolean; change: Change }) {
  const [open, setOpen] = useState(false)
  return <Dialog open={open} onOpenChange={setOpen}>
    <DialogTrigger asChild><Button variant="outline" size="sm" disabled={busy} aria-label={`Desvincular ${member.name} do mestre`}><Link2Off aria-hidden="true" />Desvincular</Button></DialogTrigger>
    <DialogContent>
      <DialogHeader>
        <DialogTitle>Desvincular {member.code} do mestre {master.code}?</DialogTitle>
        <DialogDescription>
          {member.name} deixa de somar em {master.name}: estoque, consumo, cobertura e pedido de compras passam a tratar os dois separados em todas as telas.
          O par não volta a ser sugerido, mas dá para vincular de novo pela busca desta aba.
        </DialogDescription>
      </DialogHeader>
      <DialogFooter>
        <DialogClose asChild><Button variant="outline">Manter vínculo</Button></DialogClose>
        <Button disabled={busy} onClick={async () => {
          if (await change(() => rejectLink(member.itemId, master.itemId), `${member.code} saiu da família de ${master.code}.`)) setOpen(false)
        }}>Desvincular produto</Button>
      </DialogFooter>
    </DialogContent>
  </Dialog>
}

/** Produtos da família (o mestre soma os filhos), sugestões do vinculador e vínculo manual para quem edita. */
export function FamilyTab({ sheet, reload }: { sheet: ProductSheet; reload: () => void }) {
  const { family, product, highlight, editable } = sheet
  const { busy, message, change } = useChange(reload)
  const [pick, setPick] = useState<ProductHit | null>(null)
  const master = family.members.find(m => m.isMaster) ?? family.members[0]
  const children = family.members.filter(m => !m.isMaster)
  const basis = family.shareMonthly ? 'consumo dos 6 meses fechados' : `consumo de ${family.shareDays} dias`
  return <div className="pd-stack">
    {message && <p className={message.error ? 'pd-message pd-message-error' : 'pd-message'} role={message.error ? 'alert' : 'status'}>{message.text}</p>}
    <SectionPanel className="hd-block" title="Produtos da família"
      description={children.length
        ? `O mestre soma os filhos: estoque, consumo, cobertura e compras desta ficha são da família inteira. Participação pelo ${basis}.`
        : 'Este produto não tem filhos vinculados. Lote, validade e reposição continuam no código de cada produto.'}
      action={<span className="hd-summary">{children.length ? plural(children.length, 'filho') : 'Sem filhos'}<small>vinculados ao mestre</small></span>}>
      <Table title="Produtos da família" columns={['Produto', 'Estoque', 'Utilizável', family.shareMonthly ? 'Consumo em 6 meses' : `Consumo em ${family.shareDays} dias`, 'Participação', 'Último preço',
        ...(editable && children.length ? [<span className="sr-only" key="acao">Vínculo</span>] : [])]} numeric={[1, 2, 3, 4, 5]}>
        {family.members.map(m => <tr key={m.itemId} data-highlight={m.code === highlight || undefined}>
          <th scope="row"><span className="hd-cell">
            {m.code === product.code ? <strong>{m.name}</strong> : <Link className="item-link" to={productHref(m.code)}><strong>{m.name}</strong></Link>}
            <small>{m.code} · {m.unit}</small>
            <span className="pd-tags">
              {m.isMaster && <span className="stk-tag">Mestre</span>}
              {m.code === highlight && <span className="stk-tag pd-opened">Código aberto</span>}
              {!m.active && <span className="stk-tag">Inativo</span>}
            </span>
          </span></th>
          <td data-label="Estoque" className="numeric">{quantity(m.stock, m.unit)}</td>
          <td data-label="Utilizável" className="numeric">{quantity(m.usable, m.unit)}</td>
          <td data-label={family.shareMonthly ? 'Consumo em 6 meses' : `Consumo em ${family.shareDays} dias`} className="numeric">{quantity(m.consumption, m.unit)}</td>
          <td data-label="Participação" className="numeric">{m.share == null ? <span className="hd-muted">Sem consumo</span>
            : <span className="pd-share"><i aria-hidden="true" style={{ width: `calc(3.5rem * ${m.share.toFixed(3)})` }} />{percent(m.share, { fraction: true })}</span>}</td>
          <td data-label="Último preço" className="numeric">{m.lastPurchase
            ? <span className="hd-cell"><span>{money(m.lastPurchase.unitPrice)}</span><small>{m.lastPurchase.supplier}</small></span>
            : <span className="hd-muted">Sem compra</span>}</td>
          {editable && children.length > 0 && <td data-label="Vínculo">{!m.isMaster && master && <Unlink member={m} master={master} busy={busy} change={change} />}</td>}
        </tr>)}
      </Table>
    </SectionPanel>
    <SectionPanel className="hd-block" title="Sugestões de vínculo"
      description="O vinculador compara descrição sem acento, princípio, dose, forma e unidade. Só o vínculo confirmado entra nos cálculos.">
      {family.suggestions.length
        ? <ul className="pd-suggestions">{family.suggestions.map(s => <li key={s.itemId + '-' + s.masterItemId}>
          <div>
            <p><strong>{s.name}</strong> <span className="hd-muted">({s.code} · {s.unit})</span></p>
            <p>Filho de <strong>{s.masterName}</strong> <span className="hd-muted">({s.masterCode})</span></p>
            <small><span className="stk-tag">{s.high ? 'Alta semelhança' : 'Revisar'}</span> {s.evidence}</small>
          </div>
          {editable && <div className="pd-actions">
            <Button size="sm" disabled={busy} onClick={() => change(() => confirmLink(s.itemId, s.masterItemId), `${s.code} agora soma em ${s.masterCode}.`)}>
              <Link2 aria-hidden="true" />Confirmar vínculo</Button>
            <Button size="sm" variant="outline" disabled={busy} onClick={() => change(() => rejectLink(s.itemId, s.masterItemId), `Sugestão de ${s.code} recusada. O par não volta a ser sugerido.`)}>
              Recusar sugestão</Button>
          </div>}
        </li>)}</ul>
        : <Empty icon={Sparkles} title="Sem sugestão pendente">Sem novidade: o vinculador não achou outro produto para esta família.</Empty>}
    </SectionPanel>
    {editable
      ? <SectionPanel className="hd-block" title="Vincular outro produto"
        description={`Escolha o produto que deve somar em ${product.code} · ${product.name}. A unidade precisa ser a mesma; filho não tem filhos.`}>
        <div className="pd-link">
          <ProductSearch label="Buscar produto para vincular" exclude={family.members.map(m => m.code)} onPick={setPick} />
          {pick && <div className="pd-pick" role="group" aria-label="Produto escolhido">
            <p>Vincular <strong>{pick.name}</strong> ({pick.code} · {pick.unit}) como filho de <strong>{product.code}</strong>?
              {pick.masterCode && <small>Hoje ele é filho de {pick.masterCode} · {pick.masterName}.</small>}</p>
            <div className="pd-actions">
              <Button size="sm" disabled={busy} onClick={async () => {
                if (await change(() => confirmLink(pick.itemId, product.itemId), `${pick.code} agora soma em ${product.code}.`)) setPick(null)
              }}><Link2 aria-hidden="true" />Vincular como filho</Button>
              <Button size="sm" variant="outline" disabled={busy} onClick={() => setPick(null)}>Cancelar</Button>
            </div>
          </div>}
        </div>
      </SectionPanel>
      : <p className="pd-readonly"><Lock size={15} aria-hidden="true" />Seu perfil consulta a família. Confirmar, recusar e vincular ficam com Farmácia, Almoxarifado e a administração.</p>}
  </div>
}
