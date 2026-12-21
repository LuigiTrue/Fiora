# Google Drive: cotações e documentos de apoio

O Fiora lê a pasta de cotações do Google Drive para localizar os documentos de cada cotação. Os documentos seguem para a pasta local da NF e para o cartão do Trello. A página do fornecedor no relatório da cotação e o comprovante de entrada do Soul MV vão ao Autentique com uma só assinatura: a do responsável pelo recebimento. O Fiora nunca altera, move ou apaga arquivos no Drive.

## Por que OAuth e não conta de serviço

A pasta raiz é uma pasta comum, compartilhada com a conta de compras ("Compartilhados comigo"). Não é um drive compartilhado, e essa conta não pode adicionar membros. Uma conta de serviço só vê o que for compartilhado com o e-mail dela, por isso não serve aqui. O Fiora usa OAuth 2.0 com a própria conta de compras e o escopo `drive.readonly`. A autorização é feita uma vez pelo Admin. O servidor guarda o refresh token e renova o acesso sozinho. Os usuários não precisam autorizar nada em cada sessão.

## Configuração no Google Cloud

1. Crie ou escolha um projeto no Google Cloud com a conta de compras e ative a **Google Drive API**.
2. Em **Plataforma de autenticação do Google → Público-alvo**, use o tipo **Externo**. Contas @gmail não têm a opção Interno. Enquanto o app estiver em **Testando**, adicione a conta de compras em **Usuários de teste**.
3. Em **Acesso a dados**, adicione o escopo `https://www.googleapis.com/auth/drive.readonly`.
4. Em **Clientes**, crie um cliente OAuth do tipo **Aplicativo da Web**. Não use "App para computador". Em **URIs de redirecionamento autorizados**, cole o endereço exibido em **Configurações → Google Drive** no Fiora. Em produção, é `https://<domínio do Fiora>/api/google-drive/retorno`.
5. No Render (ou em User Secrets no desenvolvimento), defina:
   - `GoogleDrive__ClientId` e `GoogleDrive__ClientSecret`, do cliente criado no passo 4;
   - `GoogleDrive__RootFolderId`, o ID da pasta raiz das cotações (o trecho depois de `/folders/` no endereço da pasta).
   - Opcionais: `GoogleDrive__RedirectUri`, quando o endereço público for diferente do que o servidor enxerga atrás do proxy; `GoogleDrive__IndexMinutes` (padrão 30, mínimo 10); `GoogleDrive__RefreshToken`, se preferir fornecer o token por variável em vez de conectar pela tela.
6. Entre no Fiora como Admin, abra **Configurações → Google Drive** e clique em **Conectar ao Google Drive**. Escolha a conta de compras, aceite a leitura do Drive e aguarde o retorno à tela. Use **Testar conexão** e **Atualizar índice**.

Segredos nunca entram no repositório nem no chat. O refresh token fica criptografado pelo DataProtection no armazenamento do Autentique (`Autentique__StoragePath`), no item `google-drive-token`.

### Modo de teste e publicação

No modo **Testando**, o Google expira o refresh token em 7 dias. Quando isso acontecer, a tela mostra o Drive desconectado e o Admin clica em **Reconectar**. Para tokens sem prazo, publique o app em **Público-alvo → Publicar app**. A publicação pede página inicial e política de privacidade públicas: use `https://<domínio do Fiora>/sobre` e `https://<domínio do Fiora>/privacidade`. Como o escopo `drive.readonly` é restrito, o Google pode pedir verificação. Enquanto ela não sai, o app publicado mostra o aviso de app não verificado na tela de consentimento, o que não impede a conexão da conta de compras.

## Índice e vínculo da cotação

- `DriveIndexWorker` começa 45 s depois da inicialização e repete a cada `IndexMinutes`. Ele percorre a pasta raiz inteira (até 12 níveis e 25 mil pastas) e guarda em memória os nomes das pastas. Nenhum caminho de subpasta é fixo no código.
- Uma pasta é da cotação quando o nome traz os 7 dígitos depois de "ID", como `ID 1234567 - PEDIDO 0012026 - ...`. Esse é um vínculo forte. Sete dígitos soltos no nome contam como candidato fraco. O número do pedido (`PEDIDO 0012026`) é ignorado.
- Depois de cada índice, `QuotationLocator` olha até 60 cotações de notas pendentes. Se houver uma única pasta forte com relatório de produtos confirmados, grava o vínculo em `quotation_drive_links` (origem Automático), marca a situação da cotação como **Localizada** e registra o evento na ficha da nota.
- Na captura, a escolha da pasta grava o vínculo com origem Manual.
- O índice fica só na memória. Depois de um deploy, a primeira busca espera o próximo índice ou o botão **Atualizar índice** (limite de uma reconstrução manual por minuto).

## Solicitações de compra

Depois de cada índice, o Fiora lê aos poucos a solicitação de compra (`R_SOL_COM`) guardada em cada pasta de cotação e a armazena para conferir as NFs. Na criação do cartão, a conferência entra na descrição. Detalhes em [solicitações de compra](solicitacoes-compra.md).

## Etapa 4 da captura: cotação e comprovante de entrada

Depois do envio da NF ao Autentique, a captura abre **Cotação e comprovante de entrada** (Etapa 4 de 5). A etapa pode ser pulada e retomada pelo botão **Cotação e entrada** no resultado da captura.

**Cotação**

1. O número vem das informações complementares da NF, quando há um só. Confira ou digite os 7 dígitos e use **Buscar no Drive**.
2. Com vínculo salvo ou uma só pasta forte, a pasta abre sozinha. Havendo várias, escolha a pasta certa. Todos os documentos da pasta vêm marcados: Diário Oficial, pedido de compras, ata, banco de preços e relatório de produtos confirmados. XML fica de fora para não confundir a conferência da pasta da NF.
3. O Fiora baixa o relatório e procura a página do fornecedor pelo CNPJ da NF e, sem CNPJ, pelo nome. A página sugerida aparece com a área da assinatura abaixo do último subtotal. Marque ou desmarque páginas, troque a página da assinatura e arraste a área (ou use as setas, com Shift para passos maiores).
4. **Salvar e enviar para assinatura** copia os documentos marcados para a pasta da NF, grava só as páginas escolhidas como `<fornecedor> <NF> - COTAÇÃO.pdf`, vincula a pasta à cotação e envia o PDF ao Autentique para o responsável pelo recebimento. **Só salvar na pasta** faz tudo menos o envio.

Sem Drive conectado, **Usar PDF do computador** lê o relatório de um arquivo local.

**Comprovante de entrada**

1. Em **Configurações → Integrações documentais**, cada usuário escolhe a pasta onde o navegador salva os PDFs do Soul MV. No Cent Browser, ative **Fazer download de PDFs** em Configurações → Privacidade e segurança → Configurações do site → Configurações de conteúdo adicionais → Documentos PDF, e aponte os downloads para essa pasta.
2. Na etapa 4, o Fiora procura primeiro os PDFs com o número da NF no nome e depois os mais recentes (até 12, últimos 90 dias). Cada um é lido no servidor até achar o comprovante com o número e o CNPJ da NF.
3. A assinatura vai na última página, acima de "Responsável pela entrada". Confira a área na prévia e corrija, se preciso.
4. **Salvar e enviar para assinatura** grava `<fornecedor> <NF> - ENTRADA.pdf` na pasta da NF e envia ao Autentique.

Os recibos ficam no `SigningStore` com IDs `cotacao-…` e `entrada-…`, separados do envio da NF. Um documento já enviado aparece com o recibo e o link do responsável, sem novo envio.

## Anexos do cartão e substituição

- Ao criar o cartão ou sincronizar, o Fiora anexa os arquivos da pasta da NF. Para a NF, a cotação e a entrada, a versão assinada disponível no Autentique é salva como `<base> - ASSINADA <hash>.pdf`.
- Com a versão assinada anexada, `/api/acompanhamento/anexos/substituir` remove do cartão o PDF sem assinatura e as assinaturas anteriores do mesmo documento. Se o token do Trello não puder excluir anexos, os antigos ficam e o resumo avisa. Os sufixos de assinatura continuam identificando cada versão.
- Na pasta local, as versões substituídas vão para a subpasta `Substituídos`. Nada é apagado. **Retomar da pasta** encontra o PDF da NF nessa subpasta.
- A versão sem assinatura não sobe para o cartão quando a assinada já existe.

## Dados para pagamento

As informações complementares da NF às vezes trazem banco, agência, conta, operação, favorecido ou Pix, sem padrão. `PaymentDetails.Parse` reconhece esses campos e devolve um bloco de texto. Na prévia do cartão, o bloco entra no fim da descrição entre `--- Dados para pagamento ---` e `--- Fim dos dados para pagamento ---`. O operador revisa antes de criar o cartão. Na Central, a aba **Dados do XML** da ficha permite revisar e gravar o bloco na descrição de um cartão já criado, sem mexer no restante. O texto é pista, não ordem de pagamento.

## Limitações

- Arquivos acima de 20 MiB não são baixados. Documentos do Google (Docs, Planilhas, Apresentações) são exportados em PDF.
- O índice só enxerga pastas dentro da raiz configurada e visíveis para a conta conectada.
- Sem a API de acesso a arquivos do navegador (Firefox, HTTP), os documentos são baixados pelo navegador e a sincronização com o cartão não os inclui.
- Se o nome do fornecedor nos arquivos da NF foi editado na captura, a substituição no cartão só reconhece o PDF sem assinatura com o nome padrão do cartão.
- A leitura do relatório depende do layout atual ("DADOS DO FORNECEDOR", "Subtotal"). Mudanças no relatório podem exigir a escolha manual de páginas.

## Testes

Os testes usam PDFs sintéticos gerados em memória e respostas simuladas do Google, do Autentique e do Trello. Nenhum documento real do hospital entra no repositório.
