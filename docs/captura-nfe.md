# Captura de Notas Fiscais no Fiora

Após a consulta, o Fiora registra os dados estruturados na [central de acompanhamento](acompanhamento.md). Se a persistência falhar, a captura continua e o operador recebe orientação para importar o XML local. A configuração inicial desativa chamadas externas. Para usar, veja [ativação e passo a passo](guia.md#captura-de-notas-fiscais).

## Abrir a nota

**PDF da nota** oferece dois caminhos:

- **Gerar no Portal Danfe:** a chave é lida, digitada ou colada, e o Fiora busca o PDF e o XML.
- **Usar um arquivo PDF:** a pessoa escolhe o arquivo. O Fiora lê a chave, o fornecedor, a emissão, o total e os vencimentos do PDF, sem consultar o Portal. Num PDF digitalizado, sem texto, ele pede a chave impressa na nota. Uma chave digitada diferente da que está no PDF é recusada.

O que o PDF não traz aparece como **Não identificado** e não entra na descrição do cartão. Sem fornecedor, emissão ou total, a nota não é registrada nesse momento, mas segue pelas quatro etapas, e o cartão dela recebe os anexos e as assinaturas do mesmo jeito. A ficha nasce depois, com os dados do cartão, na primeira verificação do [acompanhamento](acompanhamento.md#verificar-assinaturas), e o XML completa o que faltar. Sem XML, a NF não é conferida com a solicitação de compra.

A pasta padrão é opcional. Sem ela, os arquivos são baixados pelo navegador. **Retomar da pasta** abre uma nota salva antes.

## Etapas

| Etapa | O que faz | O que bloqueia o botão |
| --- | --- | --- |
| 1. Nota fiscal | Confere os dados, escolhe a pasta e posiciona os atestos. Permite trocar o PDF ou gerar no Portal | Nota já enviada |
| 2. Assinatura | Envia a nota aos três responsáveis | Nota já enviada |
| 3. Cotação e entrada | Salva e envia cada documento por conta própria. O comprovante de entrada só é salvo com o código da SC ou com **Entrada sem solicitação de compras**; código da entrada, SC e usuário do Soul MV vêm preenchidos quando são lidos do PDF ([regras](solicitacoes-compra.md#sc-da-entrada-e-scs-não-importadas)) | Documento já enviado |
| 4. Cartão no Trello | Cria o cartão pelo modelo e leva os anexos | Cartão já criado ou escolhido |

As etapas ficam abertas o tempo todo, como no OPME. Só o botão que conclui uma etapa trava, e só depois que ela terminou. Uma etapa visitada continua montada: trocar de aba não perde o preenchimento nem interrompe um envio. O endereço guarda a etapa (`?etapa=`), nunca a chave da nota.

## Nota que já tem cartão

Ao abrir a nota, o Fiora procura um cartão dela. Se houver, um aviso pergunta se a pessoa deseja continuar, sem travar nada:

- **Usar este cartão** vincula o cartão encontrado e leva os anexos para ele.
- **Criar outro cartão** abre a etapa 4. No cartão novo só entram a NF, a cotação e a entrada com todas as assinaturas no Autentique. Os demais arquivos da pasta escolhida, como o boleto e o XML, também são copiados.

O servidor confere de novo na criação: sem a confirmação do aviso, uma repetição do pedido não cria um segundo cartão.

## Integração e privacidade

O navegador remove a formatação da chave. O backend valida comprimento, dígitos, mês, modelo 55, número e dígito verificador por módulo 11. Com a integração habilitada, faz um único POST JSON para `https://portaldanfe.com/api/v1/consulta`, apenas com a chave. Não há credencial paga nem retentativa automática. A [documentação do Portal Danfe](https://portaldanfe.com/api-danfe) descreve as cotas e o contrato.

O serviço confere a chave do JSON, o CNPJ, o número, a série, o identificador do XML e a chave do protocolo, quando presente. Lê o XML com DTD proibido e resolução externa desativada. Prioriza o nome fantasia do emitente e usa a razão social como alternativa. O PDF precisa ter cabeçalho, marcador de fim e páginas reconhecidas pelo PdfPig. A verificação do PDF é estrutural. O serviço não extrai a chave da imagem do DANFE. No PDF escolhido pela pessoa, a chave vem só do texto. A situação da nota vem do Portal, com sinalização adicional de códigos irregulares do protocolo.

Os documentos passam pela memória do servidor e ficam disponíveis na tela enquanto o resultado está aberto. A captura não persiste documentos no Fiora nem registra corpos ou chaves completas em logs. O controle de acesso reutiliza Identity e a política das operações de edição. A resposta usa `no-store`. A pasta local continua sujeita às permissões do computador. Em postos compartilhados, use uma pasta restrita e feche as abas de PDF ao sair.

## Gravação

O navegador solicita acesso de leitura e escrita com `showDirectoryPicker`, sugere Documentos e guarda o identificador da pasta por conta no IndexedDB. A permissão é verificada antes de consultar e antes de gravar. Selecione diretamente a pasta do ano nas configurações ou na captura. O nome normalizado usa maiúsculas, remove caracteres incompatíveis com Windows e limita o fornecedor a 60 caracteres.

Ao escolher NFs2027, a NF 1096622 da SUPERMED fica em `NFs2027/SUPERMED 1096622/`. A busca considera as subpastas diretas pelo número completo, inclusive com zeros iniciais. Se houver correspondências, o operador escolhe o destino. O nome dos arquivos independe da subpasta escolhida. Um XML de outra chave impede a substituição. O navegador memoriza o nome por um resumo da conta e da chave para abrir diretamente a subpasta em uma retomada.

A tela só informa sucesso após fechar os dois arquivos e comparar os bytes relidos. Uma nova tentativa confere o arquivo já salvo e grava o pendente sem repetir a consulta. Um arquivo existente diferente ou incompleto exige confirmação para substituição. Com acesso direto à pasta, o Fiora verifica a gravação. Sem seletor de pasta, inclusive no Firefox, a confirmação dos atestos inicia os downloads do PDF com atestos e do XML. Confira os arquivos no navegador e use **Baixar** se algum download for bloqueado. Não há compressão ZIP.

## Arquivos da implementação

| Área | Criados | Modificados |
| --- | --- | --- |
| Backend, sob `backend/` | `Api/InvoiceCaptureController.cs`, `Models/InvoiceCapture.cs`, `Services/Interfaces/IPortalDanfeService.cs`, `Services/Implementations/PortalDanfeService.cs`, `Services/Implementations/PortalDanfeLimit.cs` | `Program.cs`, `appsettings.json` |
| Cliente, sob `frontend/src/` | `api/capture.ts`, `features/capture/CapturePage.tsx`, `CaptureResult.tsx`, `CaptureSkeleton.tsx`, `destination.ts`, `documents.ts` e `storage.ts` na mesma pasta da funcionalidade | `api/client.ts`, `api/schema.d.ts`, `modules.ts`, `pages/ModulePage.tsx`, `components/layout/Sidebar.tsx`, `components/layout/module-icons.ts` |
| Frontend, sob `frontend/` | `scripts/dev-https.mjs`, `scripts/capture.test.mjs`, `PRODUCT.md`, `.impeccable/surfaces/src-features-capture-capturepage-tsx.md` | `package.json` e `package-lock.json`, com dependência direta de `fflate` para ZIP |
| Testes, sob `tests/Fiora.Consumption.Tests/` | `PortalDanfeTests.cs` | `ApiSessionTests.cs` |
| Documentação, sob `docs/` | `captura-nfe.md` | `api.md`, `arquitetura.md`, `guia.md` |

As etapas ficam em `NoteView.tsx`, `InvoiceStep.tsx`, `SigningStep.tsx`, `supporting/SupportingStep.tsx` e `CardStep.tsx`, com o estado em `useNote.ts` e `useCard.ts`. `CaptureResult.tsx`, `TrelloCardDialog.tsx` e `supporting/SupportingDialog.tsx` deixaram de existir. `frontend/tests/capture.spec.mjs` roda o fluxo no navegador com a API interceptada e pastas de teste. Com `CAPTURE_SHOTS=<pasta>`, guarda capturas de cada tela.

As validações abaixo são das versões anteriores, com editor e diálogos em sequência.

## Verificações

| Verificação | Resultado |
| --- | --- |
| Build da solução e testes no runtime .NET 8 | Compilação aprovada. 109 testes passaram, 45 de PostgreSQL ficaram desativados, nenhuma falha. O aviso preexistente CS8602 em `ExecutiveInventory.cs` permanece. |
| Integração simulada | Handler HTTP sintético, validação de chave, indisponibilidade, timeout, respostas inválidas, divergências, XML sem confiança fiscal, cancelamento, limites e preservação dos bytes. Testes de sessão com Identity em memória cobriram autorização, CSRF e cache. |
| Cliente | Tipos regenerados via OpenAPI. `npm ci`, TypeScript e build Vite concluídos em cópia isolada com as mesmas fontes e lockfile. TypeScript, build de produção e testes de permissão também passaram no diretório original. Os 9 testes de `node --test scripts/*.test.mjs` passaram. |
| Chromium em `/NotasFiscais/Captura` | Playwright com respostas sintéticas. Conferidos menu, acesso negado ao perfil Consulta, pasta sem permissão, contador, entrada formatada, Enter, ano, revisão, erro 404, nota cancelada, IndexedDB, colisão, falha parcial, nova tentativa, foco e PDF em nova aba como `application/pdf`. Os bytes dos downloads individuais e do ZIP conferem com a amostra. |
| Apresentação | Desktop 1280 × 850 e celular 320 × 740. A grade ajustada mantém datas e CNPJ legíveis. Verificação adicional de permissão em 390 × 844. As capturas locais estão em `artifacts/captura-nfe/captura-desktop.png` e `artifacts/captura-nfe/captura-celular.png`. O sistema de design atual oferece somente tema claro, inclusive sob preferência escura do navegador. |

### Acesso local por HTTPS

Com a API local em execução, use `npm --prefix frontend run dev:https` e abra [a tela em localhost](https://localhost:5174/NotasFiscais/Captura). O servidor HTTPS foi testado com validação do certificado de desenvolvimento, HTTP/1.1 e HTTP/2. A interface retornou 200, o cookie antifalsificação incluiu Secure e a rota de captura sem autenticação retornou 401. O servidor HTTP existente e as exigências de segurança do backend foram preservados.

## Limites e pendências

- A janela local permite 60 consultas por minuto por processo, com bloqueio da mesma chave por 30 segundos. O Portal limita por IP e também aplica cotas diárias de notas não encontradas. Múltiplas instâncias ou outros consumidores no mesmo IP podem receber HTTP 429. O limitador local não coordena processos distintos.
- O Portal limita o período de emissão para novas buscas. A disponibilidade de notas antigas depende do acervo do provedor. O serviço limita a resposta JSON a 20 MiB e a leitura do XML a 8.388.608 caracteres.
- A autenticação fiscal não foi implementada. Não use o indicador de situação como prova de assinatura ou autorização.
- A validação no Chromium usou armazenamento privado do navegador com seletor simulado. Ainda cabe homologar o seletor do sistema operacional, o leitor USB físico e uma nota real autorizada. O leitor PDF nativo depende das preferências de abertura de PDF do navegador.
- Durante a validação ocorreram falhas intermitentes de processos locais. A compilação do cliente foi repetida em ambiente isolado. A execução com o runtime .NET 8 do projeto resolveu a incompatibilidade dos testes Identity ao usar o runtime 10.

## Etapa seguinte

O botão **Posicionar atestos** da etapa 1 abre o [editor de atestos e recebimento](atestos.md). O editor utiliza a cópia já disponível no navegador.

## Validação da captura sem seletor de pasta

Em `/NotasFiscais/Captura`, o teste com Firefox e respostas sintéticas conferiu o clique, os bytes do PDF e do XML baixados e a geração do PDF com atestos. No Playwright, as capturas de 1360 × 790 e 390 × 844 verificaram o botão ativo, a indicação dos downloads e a largura da tela. Também foram exercitados Enter, chave incompleta, edição do fornecedor, cancelamento, retomada e gravação direta em diretório de teste. Nenhuma nota real foi enviada.

## Validação da seleção de pastas e do PDF único

No Chromium com dados sintéticos, em 1360 × 850 e 390 × 844, foram verificadas as rotas `/Configuracoes`, `/NotasFiscais/Captura` e `/NotasFiscais/Acompanhamento`. As capturas locais ficam em `artifacts/notas-navegacao/`. O teste usou uma pasta privada do navegador para simular o seletor. A referência a NFS 2026 persistiu ao trocar de tela. A NF 1234 ofereceu BEE 1234 e HOSPMED 1234 e excluiu OUTRA 12345. Na segunda pasta, os arquivos gerados foram BEE 1234.pdf e BEE 1234.xml. A retomada recuperou as três posições. Sem seletor, os dois downloads começaram após a confirmação. O teste também abriu a ficha da nota, acionou Resolver, alternou para Dados da nota, fechou com Escape e verificou o link Início do breadcrumb. Os testes não usaram serviços externos nem documentos reais.
