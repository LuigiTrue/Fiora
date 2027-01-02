import type { ReactNode } from 'react'
import { Link } from 'react-router-dom'
import { Brand } from '@/brand/Brand'
import { Breadcrumb, type Crumb } from '@/components/layout/Breadcrumb'
import { homePage, homeTitle } from '@/modules'

const home: Crumb = { href: homePage.path, name: homeTitle }
const about: Crumb = { href: '/sobre', name: 'Sobre o Fiora' }
const privacy: Crumb = { href: '/privacidade', name: 'Política de privacidade' }

// Páginas abertas, sem sessão: o Google exige página inicial e política de privacidade públicas para publicar o app.
// Sem sessão não há caminho guardado: ele é sempre o da estrutura.
function PublicLayout({ crumbs, children }: { crumbs: Crumb[]; children: ReactNode }) {
  return <main className="mx-auto grid w-full max-w-3xl min-w-0 content-start gap-6 px-5 py-10 leading-relaxed">
    <header className="grid gap-3 border-b border-border pb-5">
      <Breadcrumb crumbs={crumbs} />
      <Link to="/sobre" className="justify-self-start"><Brand /></Link>
      <h1 className="m-0">{crumbs[crumbs.length - 1].name}</h1>
    </header>
    {children}
    <footer className="flex flex-wrap gap-4 border-t border-border pt-5 text-sm">
      <Link to="/sobre">Sobre o Fiora</Link>
      <Link to="/privacidade">Privacidade</Link>
      <Link to="/Login">Entrar</Link>
    </footer>
  </main>
}

export function AboutPage() {
  return <PublicLayout crumbs={[home, about]}>
    <p className="m-0">O Fiora é o sistema interno da equipe de suprimentos de uma unidade hospitalar: estoque, consumo, compras e acompanhamento de notas fiscais. O acesso é restrito a contas criadas pela administração da unidade.</p>
    <section className="grid gap-2">
      <h2 className="m-0">Integração com o Google Drive</h2>
      <p className="m-0">A equipe de compras guarda as cotações em uma pasta do Google Drive. Com autorização de leitura, o Fiora localiza a pasta de cada cotação pelo número, lista os documentos e, quando o operador pede, copia esses arquivos para a pasta da nota fiscal e para o cartão de pagamento no Trello. O Fiora nunca altera, move ou apaga arquivos no Drive.</p>
    </section>
    <p className="m-0">Leia a <Link to="/privacidade">política de privacidade</Link> para saber quais dados são usados e como revogar o acesso.</p>
  </PublicLayout>
}

export function PrivacyPage() {
  return <PublicLayout crumbs={[home, about, privacy]}>
    <p className="m-0 text-muted-foreground">Vigente desde dezembro de 2026.</p>
    <section className="grid gap-2">
      <h2 className="m-0">Quem usa o Fiora</h2>
      <p className="m-0">O Fiora é usado apenas pela equipe interna de suprimentos da unidade hospitalar que o mantém. Não há cadastro público, publicidade nem venda de dados.</p>
    </section>
    <section className="grid gap-2">
      <h2 className="m-0">Dados do Google que o Fiora acessa</h2>
      <ul className="m-0 grid gap-1 ps-5">
        <li>Permissão somente de leitura do Google Drive (<code>drive.readonly</code>), concedida por uma conta da equipe de compras.</li>
        <li>Nome, identificador, pasta e data de modificação de pastas e arquivos dentro da pasta raiz de cotações configurada pela administração.</li>
        <li>Conteúdo dos arquivos de uma pasta de cotação, baixado somente quando um operador abre ou salva esses documentos.</li>
        <li>O endereço de e-mail da conta conectada, para mostrar à administração qual conta autorizou o acesso.</li>
      </ul>
    </section>
    <section className="grid gap-2">
      <h2 className="m-0">Como os dados são usados</h2>
      <ul className="m-0 grid gap-1 ps-5">
        <li>O índice de nomes de pastas fica na memória do servidor e é refeito periodicamente. Ele serve para encontrar a pasta de cada cotação.</li>
        <li>O banco de dados guarda o vínculo entre a cotação e a pasta: identificador, nome e caminho da pasta e, quando houver, do relatório da cotação.</li>
        <li>Os arquivos baixados seguem para a pasta da nota fiscal no computador do operador e para o cartão da nota no Trello. A página do fornecedor no relatório da cotação vai ao Autentique para a assinatura do responsável pelo recebimento.</li>
        <li>O token de acesso do Google fica criptografado no servidor do Fiora e não é exibido a nenhum usuário.</li>
        <li>Os dados do Google não são vendidos, não são usados em publicidade e não treinam modelos de inteligência artificial. O uso segue a Política de Dados do Usuário dos Serviços de API do Google, incluindo os requisitos de Uso Limitado.</li>
      </ul>
    </section>
    <section className="grid gap-2">
      <h2 className="m-0">Retenção e revogação</h2>
      <p className="m-0">O vínculo da cotação permanece enquanto existir o registro da nota fiscal. O token permanece até a desconexão. A administração pode desconectar o Drive em Configurações → Google Drive, o que revoga o token no Google. A conta que autorizou também pode remover o acesso a qualquer momento em <a href="https://myaccount.google.com/permissions" target="_blank" rel="noopener noreferrer">myaccount.google.com/permissions</a>.</p>
    </section>
    <section className="grid gap-2">
      <h2 className="m-0">Contato</h2>
      <p className="m-0">Dúvidas e pedidos sobre estes dados devem ser enviados à administração do Fiora na unidade hospitalar.</p>
    </section>
  </PublicLayout>
}
