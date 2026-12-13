import { useEffect, useState } from 'react'
import { FolderOpen } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { Card, CardContent } from '@/components/ui/card'
import { canChoose, chooseDirectory, destination, permitted } from '../capture/destination'

export default function FolderSettings({ username }: { username: string }) {
  const [folder, setFolder] = useState('')
  const [message, setMessage] = useState('')
  useEffect(() => {
    if (canChoose) void destination(username).then(dir => setFolder(dir?.name ?? ''))
      .catch(() => setMessage('Não foi possível recuperar a pasta neste navegador.'))
  }, [username])

  async function choose() {
    try {
      const dir = await chooseDirectory()
      if (!await permitted(dir)) return setMessage('Autorize leitura e gravação para usar a pasta.')
      await destination(username, dir)
      setFolder(dir.name)
      setMessage('Pasta padrão salva para sua conta neste navegador.')
    } catch (e) {
      if (!(e instanceof DOMException && e.name === 'AbortError')) setMessage('Não foi possível salvar a pasta. Verifique as permissões.')
    }
  }

  return <Card><CardContent className="grid gap-3">
    <h3>Pasta padrão das notas fiscais</h3>
    <p className="m-0 text-muted-foreground">Selecione o diretório que contém as pastas das notas fiscais, por exemplo, NFS 2026. Na captura, escolha uma subpasta com o número da nota ou crie uma por fornecedor e número.</p>
    {canChoose ? <Button className="max-w-full justify-self-start" variant="outline" onClick={choose}>
      <FolderOpen /><span className="truncate">{folder || 'Selecionar diretório padrão'}</span>{folder && ' · Alterar'}
    </Button> : <span>Use o Chrome ou Edge em HTTPS para permitir o acesso às pastas locais.</span>}
    <span className="text-sm">Ao criar um cartão ou sincronizar, os documentos da subpasta correspondente serão enviados ao Trello. Guarde nela apenas arquivos que podem ser compartilhados com o quadro.</span>
    {message && <span role="status">{message}</span>}
  </CardContent></Card>
}
