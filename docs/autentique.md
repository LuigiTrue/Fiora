# Envio de notas para assinatura pelo Autentique

O Fiora abre **Enviar para assinatura** depois que o usuário confirma os atestos. A prévia do PDF continua disponível por botão. O envio depende de nova confirmação. Consulte o [guia do operador](guia.md#envio-para-assinatura) e os [contratos HTTP](api.md#assinaturas-no-autentique).

## Configuração do backend

| Nome | Valor e finalidade |
| --- | --- |
| `Autentique__Enabled` | `true` habilita o serviço. Use `false` para interromper a comunicação. |
| `Autentique__Sandbox` | `true` mantém o ambiente de teste. Este é o padrão inicial. |
| `Autentique__ApiToken` | Segredo exclusivo do backend. Use o cofre de variáveis da hospedagem ou User Secrets no desenvolvimento. |
| `Autentique__StoragePath` | Caminho absoluto, privado e persistente para registros e responsáveis. Obrigatório fora do ambiente Development. |

A NF vai ao Autentique com assinatura em sequência (`sortable: true`): responsável pelo recebimento, gestora e diretor. Cada pessoa só pode assinar depois da anterior. Documentos enviados antes dessa regra continuam sem ordem. Cotação e entrada têm um só signatário.

No Render, `Autentique__Enabled` e `Autentique__Sandbox` ficam com `sync: false` no `render.yaml`: o valor é definido no painel do serviço e a sincronização do Blueprint não o sobrescreve. Sem a variável, vale o padrão de `appsettings.json` (habilitado, em sandbox).

No desenvolvimento local, o projeto já possui UserSecretsId. Na raiz do repositório, o comando abaixo solicita a chave sem eco no terminal e encaminha JSON por entrada padrão. O arquivo de segredos fica fora do repositório. Restrinja as permissões à conta do serviço. Não copie o valor para appsettings, arquivos do frontend ou relatórios.

```bash
python3 -c 'import getpass,json; print(json.dumps({"Autentique:ApiToken":getpass.getpass("Token do Autentique: ")}))' | dotnet user-secrets set --project backend
```

A configuração persistente dos responsáveis é exclusiva de Admin em **Configurações → Integrações documentais**. A instalação inicia sem pessoas fictícias. Os campos Recebimento, Atesto 1 e Atesto 2 sugerem as funções de responsável pelo recebimento, gestora e diretor. Cada envio permite alterações locais. O nome serve para conferência pelo operador. O Autentique identifica cada destinatário pelo e-mail.

## Comunicação e confidencialidade

O backend valida a chave de NF-e, os três e-mails distintos, os metadados, as coordenadas e o PDF. O PdfPig verifica as dimensões reais, a rotação e a presença dos três JPEGs institucionais por hash e posição. A comparação impede enviar o DANFE sem os modelos. A validação não comprova o vínculo fiscal entre o PDF e a chave informada.

O serviço usa [GraphQL v2](https://docs.autentique.com.br/api/2) com Bearer pelo cliente tipado, sem redirecionamento, cookies, registro do cliente ou retentativas programadas. O [multipart de criação](https://docs.autentique.com.br/api/2/mutations/criando-um-documento) contém operations, map e somente o PDF processado. O título e a lista de três destinatários acompanham a operação. As três ações SIGN são simultâneas e usam e-mail. Não há uso de SMS, WhatsApp ou assinatura automática.

A resposta precisa identificar o documento e três ações SIGN com identificadores distintos, associadas por e-mail. Se faltarem links, uma única operação agrupa [createLinkToSignature](https://docs.autentique.com.br/api/2/mutations/criar-link-de-assinatura) apenas para os identificadores necessários. A indisponibilidade dos links não apaga o recibo de criação. O botão de documento usa a URL original fornecida em files.original, quando disponível e aceita. Ela pode expirar e não é uma URL construída para o painel. Os links são sensíveis. A interface só oferece cópia coletiva se todos estiverem disponíveis.

## Coordenadas

Cada signatário mantém a ação SIGN. Cada carimbo recebe dois elementos de [posicionamento](https://docs.autentique.com.br/api/2/mutations/criando-um-documento/posicionamento-de-assinatura), SIGNATURE para a assinatura e DATE para a data efetiva da assinatura logo abaixo. O Fiora envia `new_signature_style=false` para evitar o bloco expandido com dados do signatário. A escolha de como assinar continua com o responsável. A [aparência final](https://ajuda.autentique.com.br/pt-BR/articles/7424279-configuracoes-adicionais) é aplicada pelo provedor.

O [editor](atestos.md) fornece a região livre na página visível, já considerando rotação e recorte. O Fiora reserva margens de 2 pontos e separa as áreas visíveis da assinatura e da data por 1,25 ponto. O tamanho da data e o do recebimento seguem a proporção de 64 pontos úteis na escala 1. Nos dois atestos a escala da assinatura pode crescer até 30% em relação à da data, limitada pelo espaço que sobra depois de reservar a data, o intervalo e as margens. A escala fica entre 0,5 e 4, arredondada para baixo.

A documentação pública não especifica o tamanho físico nem o deslocamento do conteúdo em relação à origem enviada. A referência visual revelou a data sobre o contrato e na borda do recebimento. Para o estilo simples, o cálculo estima áreas de 144 × 39 pontos para a assinatura e 130 × 11 para a data na escala 1. O Fiora centraliza o conjunto na região útil e desconta da posição de cada centro a distância estimada até a origem do elemento. A compensação horizontal é de 64 pontos. Na vertical são 23,5 pontos para a assinatura e 15,5 para a data. X e Y seguem em percentuais da página visível. Z é a página numerada a partir de 1. Se não houver espaço para as duas áreas ou a origem sair da página sem possibilidade de ajuste, o envio é bloqueado.

As dimensões podem ser ajustadas por Autentique__Position__SignatureWidth, Autentique__Position__SignatureHeight, Autentique__Position__DateWidth e Autentique__Position__DateHeight. Confirme o resultado em PDF assinado ao alterar a calibração ou se o provedor mudar a renderização. Diferentes traços podem ocupar proporções distintas da área estimada.

As reservas novas guardam os elementos e as posições exatas para a conferência após falha. Reservas anteriores continuam usando o formato antigo na recuperação. Documentos já enviados permanecem inalterados.

## Consumo e recuperação

A referência da operação é a chave fiscal por ambiente. O nome do arquivo de controle usa SHA-256. O registro protegido contém a chave, autor Identity, hash do PDF, coordenadas, ambiente, horário, título, responsáveis e resultado, incluindo identificadores e links recebidos. O Fiora não guarda o PDF nem o XML nesse registro. Em Development o diretório padrão fica em LocalApplicationData/Fiora/Autentique.

O serviço obtém acesso exclusivo ao registro, grava uma reserva antes da mutation e substitui o arquivo atomicamente. Em caso de interrupção, falha ambígua ou resposta incompleta, a reserva permanece indeterminada. Para o mesmo arquivo, o autor recupera o registro em vez de repetir a criação. Uma versão diferente da mesma nota gera conflito. Outros usuários não podem recuperar os links do autor. O botão **Conferir envio** consulta o registro local e, se necessário, faz uma [consulta pontual](https://docs.autentique.com.br/api/2/queries/resgatando-documentos). Com ID conhecido, consulta-se o documento diretamente. Sem ID, a conferência usa até 60 documentos do ambiente, título, proximidade do horário, participantes e posições. Só uma correspondência única confirma a criação. A ausência de uma correspondência não libera outro envio. Em casos inconclusivos, cabe à administração reconciliar com o painel antes de intervir no registro. Não há consulta periódica.

A etapa concluída significa solicitações registradas. O contexto preserva arquivos, dados locais, cotação quando disponível, responsáveis e recibo para a próxima transição. Cancelar preserva o rascunho enquanto a nota continuar na tela. O envio confirmado abre a [prévia do cartão de pagamento](trello.md#cartao-de-pagamento). Antes do cartão, a etapa 4 envia a página do fornecedor no relatório da cotação e o comprovante de entrada, cada um com a assinatura só do responsável pelo recebimento ([detalhes](google-drive.md#etapa-4-da-captura-cotação-e-comprovante-de-entrada)). Não há monitoramento nem assinatura em nome de terceiros.

## Verificações

O build de produção do frontend e a checagem TypeScript passaram. Os 13 testes do frontend e os 118 testes ativos no .NET 8 passaram. Foram pulados 45 testes opcionais de PostgreSQL. O backend manteve o aviso anterior de nulabilidade em ExecutiveInventory.cs. A primeira execução com o runtime .NET 10 apresentou incompatibilidade do servidor de testes com PipeWriter. A repetição com o runtime alvo do projeto resolveu a incompatibilidade.

- Sandbox real com credencial do User Secrets, uma nota sintética de quatro páginas e três e-mails de teste. Uma chamada de criação e uma operação de links retornaram HTTP 200. Foram obtidos um ID de documento, três identificadores de signatários e três links. Não foram usados responsáveis reais.
- Na primeira versão, uma consulta ao mesmo documento confirmou o ID e os três elementos SIGNATURE. Os dois atestos ficaram na página 2 e o recebimento na 3, com deslocamento manual em relação à disposição inicial. As coordenadas X e Y coincidiram com os valores enviados, bem como as escalas de 0,814 para os atestos e 1,073 para o recebimento. Esse teste não produz uma assinatura concluída.
- Após a calibração, uma nota sintética de duas páginas foi enviada ao Sandbox. A criação retornou três ações SIGN. A consulta pelo ID confirmou `new_signature_style=false` e os seis elementos nas coordenadas solicitadas. Na primeira página os dois atestos usaram escala 0,793 para SIGNATURE e 0,610 para DATE. No recebimento da segunda página ambos mantiveram 0,805. Os testes verificam os limites visíveis estimados contra o início e o fim dos textos dos JPEGs, inclusive com rotação e redimensionamento. A simulação local em `artifacts/autentique/previa-posicionamento.pdf` usa esses dados de teste. A conferência final depende de uma assinatura feita pelo próprio signatário.
- No editor da rota /NotasFiscais/Captura em 1360 × 880 e 390 × 844, o redimensionamento abaixo do mínimo mostrou o aviso de espaço e bloqueou a geração. Restaurar a disposição e escolher **Em linha** liberou a confirmação com três campos. Capturas locais em `artifacts/autentique/assinatura-data-desktop.png` e `artifacts/autentique/assinatura-data-celular.png`.
- Chromium com Playwright MCP nas rotas /NotasFiscais/Captura e /Configuracoes, em 1360 × 880 e 390 × 844. As respostas do navegador foram simuladas, separadas da validação real do serviço. Conferidos formulário, edição para uma nota, validação de e-mail, troca de função, cancelamento, retomada, bloqueio durante envio, resultado indeterminado, conferência, conclusão e cópia. Evidências sintéticas em artifacts/autentique/.
- Testes automatizados exercitam a reserva persistente, falha de comunicação, proibição de reenvio, ordem dos signatários, PDF rotacionado com recorte, validação dos modelos e controle de acesso administrativo. Os testes de banco que exigem PostgreSQL ficaram desligados.

## Reenvio

No OPME, a pessoa que enviou a NF pode desconsiderar o envio e mandar outra versão, depois de um aviso. O recibo anterior continua no registro criptografado, em `Discarded`, e a conferência de um envio incerto ignora o documento desconsiderado. O Fiora não cancela nem exclui o documento anterior no Autentique. Detalhes em [Reenvio da nota](opme.md#reenvio-da-nota).

## Produção

Mantenha [Sandbox](https://docs.autentique.com.br/api/2/integracao/sandbox-testes) ativo durante a homologação. Valide o encaixe visual com assinaturas autorizadas antes de liberar o ambiente real. A solução usa um backend com armazenamento durável e bloqueio exclusivo de arquivos. Garanta persistência do diretório privado e do chaveiro de Data Protection, com permissões restritas, cópia de segurança e identificação estável da aplicação. Não use sistema de arquivos efêmero. Em hospedagem sem volume persistente, defina primeiro um armazenamento durável. A perda do registro compromete a prevenção de duplicidades. A solução não foi validada em múltiplas réplicas.

Somente mediante decisão explícita da instituição, configure o segredo protegido do backend, o diretório persistente, Enabled=true e Sandbox=false. Reinicie o serviço e confira a identificação de produção antes de qualquer envio. Voltar para Sandbox=true separa os registros de teste dos reais. A alteração não cancela convites já enviados.

## Arquivos

- Backend em `backend/` com `Api/AutentiqueController.cs`, `Models/Signing.cs`, `Services/Interfaces/IAutentiqueService.cs`, `Services/Implementations/AutentiqueService.cs`, `Services/Implementations/SignaturePlacement.cs` e `Infrastructure/Json/SigningStore.cs`. Ajustes em `Program.cs`, `Services/Implementations/PortalDanfeService.cs` e nos dois appsettings de base e desenvolvimento. A raiz ganhou regras no `.gitignore`.
- Frontend em `frontend/src/` com `api/autentique.ts`, `features/capture/signing/People.tsx`, `features/capture/signing/SigningDialog.tsx` e `features/settings/DocumentSettings.tsx`. Ajustes em `api/client.ts`, `api/schema.d.ts`, `pages/ModulePage.tsx`, `features/capture/CapturePage.tsx`, `Processing.tsx`, `workflow.ts`, `resume.ts` e `attestation/pdf.ts`.
- Testes em `tests/Fiora.Consumption.Tests/` com `ApiSessionTests.cs`, `AutentiqueTests.cs`, `Fixtures/Autentique/regions.json` e `Fixtures/Autentique/synthetic.pdf`. Documentação em `docs/autentique.md`, `guia.md`, `atestos.md`, `arquitetura.md` e `api.md`.
