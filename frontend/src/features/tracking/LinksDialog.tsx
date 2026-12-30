import { useState } from 'react'
import { Copy } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { Modal } from './shared'

/** Saída para o navegador que não deixou copiar direto: o texto aparece selecionável. */
export function LinksDialog({ text, close }: { text: string; close: () => void }) {
  const [feedback, setFeedback] = useState('')
  async function copy() {
    try { await navigator.clipboard.writeText(text); setFeedback('Copiado.') }
    catch { setFeedback('O navegador bloqueou a cópia. Selecione o texto e copie manualmente.') }
  }
  return <Modal title="Links de assinatura pendentes" description="O navegador não copiou direto. Copie o texto abaixo." close={close}>
    <textarea aria-label="Links de assinatura pendentes" readOnly rows={14} value={text} onFocus={e => e.currentTarget.select()} />
    <div className="flex flex-wrap items-center justify-end gap-3"><span role="status">{feedback}</span>
      <Button onClick={() => void copy()}><Copy aria-hidden="true" />Copiar texto</Button></div>
  </Modal>
}
