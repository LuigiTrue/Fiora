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
    <h3>Pasta padrão das notas fiscais</h3>
    <p className="m-0 text-muted-foreground">Selecione o diretório que contém as pastas das notas fiscais, por exemplo, NFS 2026. Na captura, escolha uma subpasta com o número da nota ou crie uma por fornecedor e número.</p>
    {canChoose ? <Button className="max-w-full justify-self-start" variant="outline" onClick={() => void choose('direta')}>
      <FolderOpen /><span className="truncate">{folder || 'Selecionar diretório padrão'}</span>{folder && ' · Alterar'}
    </Button> : <span>Use o Chrome ou Edge em HTTPS para permitir o acesso às pastas locais.</span>}
    <span className="text-sm">Ao criar um cartão ou sincronizar, os documentos da subpasta correspondente serão enviados ao Trello. Guarde nela apenas arquivos que podem ser compartilhados com o quadro.</span>
    {message && <span role="status">{message}</span>}
  </CardContent></Card>
  <Card><CardContent className="grid gap-3">
    <h3>Pasta dos comprovantes de entrada</h3>
    <p className="m-0 text-muted-foreground">Selecione a pasta onde o navegador salva os PDFs de entrada do Soul MV, como R_ENTRADA_PRODUTO_123456.pdf.
      Na etapa Cotação e entrada, o Fiora procura nela o comprovante da nota e copia o arquivo para a pasta da NF.</p>
    {canChoose ? <Button className="max-w-full justify-self-start" variant="outline" onClick={() => void choose('entradas')}>
      <FolderOpen /><span className="truncate">{entries || 'Selecionar pasta das entradas'}</span>{entries && ' · Alterar'}
    </Button> : <span>Use o Chrome ou Edge em HTTPS para permitir o acesso às pastas locais.</span>}
    <span className="text-sm">No Cent Browser, abra Configurações → Privacidade e segurança → Configurações do site → Configurações de conteúdo adicionais → Documentos PDF
      e marque Fazer download de PDFs. Depois, em Configurações → Downloads, escolha esta pasta como local dos downloads.</span>
    {entriesMessage && <span role="status">{entriesMessage}</span>}
  </CardContent></Card></div>
}
