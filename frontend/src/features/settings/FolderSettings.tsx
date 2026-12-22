import { useEffect, useState } from 'react'
import { FolderOpen } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { Card, CardContent } from '@/components/ui/card'
import { canChoose, chooseDirectory, destination, permitted } from '../capture/destination'

export default function FolderSettings({ username }: { username: string }) {
  const [folder, setFolder] = useState('')
  const [entries, setEntries] = useState('')
  const [message, setMessage] = useState('')
  const [entriesMessage, setEntriesMessage] = useState('')
  useEffect(() => {
    if (!canChoose) return
    void destination(username).then(dir => setFolder(dir?.name ?? ''))
      .catch(() => setMessage('Não foi possível recuperar a pasta neste navegador.'))
    void destination(username, undefined, 'entradas').then(dir => setEntries(dir?.name ?? ''))
      .catch(() => setEntriesMessage('Não foi possível recuperar a pasta neste navegador.'))
  }, [username])

  async function choose(kind: 'direta' | 'entradas') {
    const report = kind === 'direta' ? setMessage : setEntriesMessage
    try {
      const dir = await chooseDirectory()
      if (!await permitted(dir)) return report('Autorize leitura e gravação para usar a pasta.')
      await destination(username, dir, kind)
      if (kind === 'direta') setFolder(dir.name)
      else setEntries(dir.name)
      report(kind === 'direta' ? 'Pasta padrão salva para sua conta neste navegador.' : 'Pasta das entradas salva para sua conta neste navegador.')
    } catch (e) {
      if (!(e instanceof DOMException && e.name === 'AbortError')) report('Não foi possível salvar a pasta. Verifique as permissões.')
    }
  }

  return <div className="grid gap-5"><Card><CardContent className="grid gap-3">
    <h2 className="text-base">Pasta das notas fiscais</h2>
    <p className="m-0 text-muted-foreground">Onde ficam as subpastas das notas, como NFS 2026.</p>
    {canChoose ? <Button className="max-w-full justify-self-start" variant="outline" onClick={() => void choose('direta')}>
      <FolderOpen /><span className="truncate">{folder || 'Selecionar pasta'}</span>{folder && ' · Alterar'}
    </Button> : <span>Para escolher pastas, abra o Fiora no Chrome ou Edge, em HTTPS.</span>}
    <span className="text-sm">Tudo na subpasta da nota vai para o Trello: guarde nela só o que pode ser compartilhado.</span>
    {message && <span role="status">{message}</span>}
  </CardContent></Card>
  <Card><CardContent className="grid gap-3">
    <h2 className="text-base">Pasta dos comprovantes de entrada</h2>
    <p className="m-0 text-muted-foreground">Onde o navegador salva os PDFs de entrada do Soul MV. O Fiora copia o comprovante para a pasta da nota.</p>
    {canChoose ? <Button className="max-w-full justify-self-start" variant="outline" onClick={() => void choose('entradas')}>
      <FolderOpen /><span className="truncate">{entries || 'Selecionar pasta'}</span>{entries && ' · Alterar'}
    </Button> : <span>Para escolher pastas, abra o Fiora no Chrome ou Edge, em HTTPS.</span>}
    <span className="text-sm">No Cent Browser, ative <strong>Fazer download de PDFs</strong> (Configurações do site → Documentos PDF) e baixe nesta pasta.</span>
    {entriesMessage && <span role="status">{entriesMessage}</span>}
  </CardContent></Card></div>
}
