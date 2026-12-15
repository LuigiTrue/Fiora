import { Button } from '@/components/ui/button'

export function Loans() {
  return <div className="op-loans"><section className="stk-panel"><div className="stk-panel-title"><h2>Controle de empréstimos</h2>
    <Button disabled>Novo empréstimo</Button></div>
    <p className="op-unavailable" role="status">Empréstimo ainda vive no caderninho. Por enquanto o Fiora não cadastra empréstimo, não registra devolução e não mostra saldo pendente.</p>
  </section><aside className="stk-panel"><h2>Devedores</h2><p className="op-unavailable">Indisponível</p></aside></div>
}
