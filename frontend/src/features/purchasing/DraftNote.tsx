/** Aviso de formulário que voltou de um rascunho guardado neste navegador (ver `useDraft`). */
export function DraftNote({ discard }: { discard: () => void }) {
  return <p className="po-draft" role="status"><span>Rascunho recuperado: voltou o que você digitou e ainda não confirmou.</span>
    <button type="button" className="po-draft-discard" onClick={discard}>Descartar rascunho</button></p>
}
