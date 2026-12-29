import { useEffect, useState, type ReactNode } from 'react'
import { FolderOpen } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { Card, CardContent } from '@/components/ui/card'
import { canChoose, chooseDirectory, destination, permitted, type FolderKind } from '../capture/destination'

const folders: { kind: FolderKind; title: string; text: string; saved: string; note: ReactNode }[] = [
  { kind: 'direta', title: 'Pasta das notas fiscais', text: 'Onde ficam as subpastas das notas, como NFS 2026.', saved: 'Pasta padrão salva para sua conta neste navegador.',
    note: 'Tudo na subpasta da nota vai para o Trello: guarde nela só o que pode ser compartilhado.' },
  { kind: 'entradas', title: 'Pasta dos comprovantes de entrada', text: 'Onde o navegador salva os PDFs de entrada do Soul MV. O Fiora copia o comprovante para a pasta da nota.',
    saved: 'Pasta das entradas salva para sua conta neste navegador.',
    note: <>No Cent Browser, ative <strong>Fazer download de PDFs</strong> (Configurações do site → Documentos PDF) e baixe nesta pasta.</> },
  { kind: 'opme', title: 'Pasta do OPME', text: 'Onde ficam as pastas de ano, mês e paciente. Escolha a que contém os anos.', saved: 'Pasta do OPME salva para sua conta neste navegador.',
    note: 'O Fiora cria o mês e o paciente que faltarem, no padrão das pastas que já existem.' },
  { kind: 'opme-relatorios', title: 'Relatórios do OPME no Soul MV', text: 'Onde você salva os relatórios de entrada e de saída para o setor.', saved: 'Pasta dos relatórios salva para sua conta neste navegador.',
    note: 'Pode ser a mesma pasta dos comprovantes de entrada. O Fiora só lê os PDFs dela e grava a cópia na pasta do paciente.' },
]

export default function FolderSettings({ username }: { username: string }) {
  return <div className="grid gap-5">{folders.map(folder => <FolderCard key={folder.kind} username={username} {...folder} />)}</div>
}

function FolderCard({ username, kind, title, text, saved, note }: { username: string } & typeof folders[number]) {
  const [name, setName] = useState('')
  const [message, setMessage] = useState('')
  useEffect(() => {
    if (!canChoose) return
    let active = true
    destination(username, undefined, kind).then(dir => { if (active) setName(dir?.name ?? '') })
      .catch(() => { if (active) setMessage('Não foi possível recuperar a pasta neste navegador.') })
    return () => { active = false }
  }, [username, kind])

  async function choose() {
    try {
      const dir = await chooseDirectory()
      if (!await permitted(dir)) return setMessage('Autorize leitura e gravação para usar a pasta.')
      await destination(username, dir, kind)
      setName(dir.name)
      setMessage(saved)
    } catch (e) {
      if (!(e instanceof DOMException && e.name === 'AbortError')) setMessage('Não foi possível salvar a pasta. Verifique as permissões.')
    }
  }

  return <Card><CardContent className="grid gap-3">
    <h2 className="text-base">{title}</h2>
    <p className="m-0 text-muted-foreground">{text}</p>
    {canChoose ? <Button className="max-w-full justify-self-start" variant="outline" onClick={() => void choose()} aria-label={title + ': ' + (name ? name + ', alterar' : 'selecionar pasta')}>
      <FolderOpen /><span className="truncate">{name || 'Selecionar pasta'}</span>{name && ' · Alterar'}
    </Button> : <span>Para escolher pastas, abra o Fiora no Chrome ou Edge, em HTTPS.</span>}
    <span className="text-sm">{note}</span>
    {message && <span role="status">{message}</span>}
  </CardContent></Card>
}
