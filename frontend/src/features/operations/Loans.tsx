import { Button } from '@/components/ui/button'

export function Loans() {
  return <div className="op-loans"><section className="stk-panel"><div className="stk-panel-title"><h2>Controle de empréstimos</h2>
    <Button disabled>Novo empréstimo</Button></div>
    <p className="op-unavailable" role="status">O Fiora ainda não tem serviço de empréstimos. Não é possível cadastrar empréstimos, registrar devoluções ou consultar saldos pendentes.</p>
  </section><aside className="stk-panel"><h2>Devedores</h2><p className="op-unavailable">Indisponível</p></aside></div>
}
