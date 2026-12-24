import type { ReactNode } from 'react'
import { LockKeyhole } from 'lucide-react'
import './access.css'

/** Aviso de acesso, sem humor: o que falta e quem resolve. */
export function AccessNotice({ title, children }: { title: string; children: ReactNode }) {
  return <div className="acc-notice" role="note"><LockKeyhole size={18} aria-hidden="true" /><div><strong>{title}</strong><p>{children}</p></div></div>
}

/** Funcionalidade liberada sem estoque ou sem tipo de produto: as telas abrem, mas vazias. */
export const NoProducts = () => <AccessNotice title="Nenhum produto liberado para você">
  Falta liberar pelo menos um estoque e um tipo de produto. Procure quem administra o Fiora.</AccessNotice>
