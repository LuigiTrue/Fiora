# Integração do Trello

Acesse **Configurações → Trello** com perfil Admin. A tela consulta apenas o status local ao abrir. **Testar conexão** valida a conta e carrega a estrutura do quadro. As consultas de cartões e comentários ficam disponíveis nos [endpoints administrativos](api.md#descoberta-do-trello), separadas da tela e do fluxo de NF-e.

## Credenciais

Use a [administração de Power-Ups](https://trello.com/power-ups/admin) e a [autorização oficial](https://developer.atlassian.com/cloud/trello/guides/rest-api/authorization/). Gere o token para a mesma chave, com escopos `read,write` para criar cartões ou apenas `read` para descoberta. Use uma conta restrita aos quadros necessários. O segredo OAuth do Power-Up é diferente do token da conta.

| User Secrets | Variável de ambiente | Conteúdo |
| --- | --- | --- |
| `Trello:ApiKey` | `Trello__ApiKey` | Chave da API do Power-Up |
| `Trello:ApiToken` | `Trello__ApiToken` | Token de usuário gerado para a chave |
| `Trello:BoardId` | `Trello__BoardId` | ID hexadecimal de 24 caracteres ou shortLink de 8 caracteres entre `/b/` e a barra seguinte da URL |

O projeto `backend/Fiora.csproj` já tem UserSecretsId. Em Development, a partir da raiz do repositório, use um terminal Bash privado. Execute uma linha de cada vez. Cole apenas o valor solicitado e pressione Enter. Desative o rastreamento do shell antes de começar.

```bash
set +x
read -rs -p 'API Key > ' KEY && printf '%s' "$KEY" | dotnet user-secrets set Trello:ApiKey --project backend/Fiora.csproj
unset KEY
read -rs -p 'API Token > ' TOKEN && printf '%s' "$TOKEN" | dotnet user-secrets set Trello:ApiToken --project backend/Fiora.csproj
unset TOKEN
read -rs -p 'Board ID > ' BOARD && printf '%s' "$BOARD" | dotnet user-secrets set Trello:BoardId --project backend/Fiora.csproj
unset BOARD
```

Em produção, cadastre as três variáveis como segredos no serviço ASP.NET Core. Não as inclua no build do Vite. Reinicie o backend após mudanças. O ambiente tem precedência sobre User Secrets. Para identificar o quadro antes de configurá-lo, consulte `GET /api/trello/quadros` com a sessão administrativa. Se a autenticação falhar, confira a chave, o vínculo do token e a permissão de leitura.

## Operação

O cliente tipado usa [REST v1](https://developer.atlassian.com/cloud/trello/rest/) por HTTPS com autorização no cabeçalho. Não registra o cliente HTTP nem segue redirecionamentos. O [quadro](https://developer.atlassian.com/cloud/trello/rest/api-group-boards/) pode ser localizado pelo [shortLink](https://developer.atlassian.com/cloud/trello/guides/rest-api/object-definitions/). As demais consultas usam o ID completo resolvido pelo servidor. O navegador não escolhe um quadro arbitrário.

O serviço lê [recursos aninhados](https://developer.atlassian.com/cloud/trello/guides/rest-api/nested-resources/) para evitar uma chamada por cartão. Os cartões incluem o estado `archived` a partir de `closed`. Os anexos expõem metadados, sem URLs ou arquivos. Os comentários usam ações `commentCard`. A [paginação](https://developer.atlassian.com/cloud/trello/guides/rest-api/api-introduction/) usa lotes de até 100 registros sob demanda.

O cache em memória guarda a conta, a lista de quadros, a estrutura e o resultado do teste por cinco minutos. Testes manuais renovam os dados, agrupando chamadas em até cinco segundos. Cartões e comentários não entram no cache. O acompanhamento tem uma rotina periódica de leitura configurável, sem webhooks. O cliente tem timeout de 12 segundos e limite de resposta de 8 MiB por requisição.

Os [limites da Atlassian](https://developer.atlassian.com/cloud/trello/guides/rest-api/rate-limits/) são aplicados por processo. Com um token e uma chave, o limite de 100 chamadas em 10 segundos também mantém a aplicação abaixo de 300 chamadas por chave nesse intervalo. O grupo `members/` tem teto adicional de 100 chamadas em 900 segundos. O serviço respeita o bloqueio após 429, sem repetição automática. Se a credencial for compartilhada com outros processos, o consumo global pode exceder o limite local.

<a id="cartao-de-pagamento"></a>
## Cartão de pagamento

O teste de conexão é somente leitura. A criação exige permissão de escrita no quadro. O cliente usa a [API de cartões da Atlassian](https://developer.atlassian.com/cloud/trello/rest/api-group-cards/). Na criação do cartão, o operador escolhe entre os modelos ativos do quadro (até 20). O modelo com “APROVAÇÃO DE PAGAMENTO” no título, com ou sem acentos, aparece primeiro como sugestão. Modelos sem checklist válido ficam fora da lista. A busca examina até mil cartões. O título usa segmentos separados por hífen com espaços. Os campos são NF, FORNECEDOR, COTAÇÃO (substituída só pelo número) e VENCIMENTO ou VALIDADE (o texto depois da palavra, como “01/2027”, vira a data do boleto). O vencimento é gravado às 23h59 de Brasília (UTC−03). O modelo deve ter pelo menos um item e nomes distintos por checklist.

A prévia preenche a lista de origem, permite escolher a cotação de sete dígitos e sugere o vencimento pelo XML. Quando as informações complementares trazem dados bancários, a descrição recebe um bloco entre `--- Dados para pagamento ---` e `--- Fim dos dados para pagamento ---` para revisão. A sincronização anexa as versões assinadas e remove do cartão as versões sem assinatura; sem permissão de exclusão no token, os anexos antigos ficam e o resumo avisa ([detalhes](google-drive.md#anexos-do-cartão-e-substituição)). A criação exige confirmação. O servidor usa `idCardSource` e `keepFromSource=checklists`. Mantenha os itens do modelo desmarcados. Os usuários fazem a conferência no cartão.

O cartão não depende do envio ao Autentique: a etapa pode vir antes da assinatura. Se a nota já tem cartão ou registro, o Fiora avisa e pede confirmação, em vez de bloquear ([regras](captura-nfe.md#nota-que-já-tem-cartão)).

Uma reserva por NF e ambiente do Autentique usa os mesmos arquivos privados e chaves de Data Protection do recibo. Preserve o diretório e as chaves nos reinícios. Um identificador opaco na descrição permite reencontrar o cartão entre os mil mais recentes se a resposta se perder. Sem essa confirmação, a tela pede para conferir o quadro, e criar outro cartão exige confirmar o aviso. A reserva guarda a chave da NF, cifrada, para ligar o cartão à nota que não tem ficha.

## Validação local

Na raiz do repositório, execute `dotnet test Fiora.sln --filter FullyQualifiedName~Trello` para verificar o transporte simulado, permissões, paginação, cache e limites. Os testes não dependem de credenciais reais. O cenário administrativo usa Identity em memória.

A validação com Playwright em `/Configuracoes` usou respostas fictícias em 1360 × 880 e 390 × 844. Foram conferidos carregamento, configuração ausente, falha de autenticação, nova tentativa, cópia de ID, lista arquivada e acesso pelo perfil Consulta. Capturas locais em `artifacts/trello/` com os nomes `wide.png`, `phone.png`, `pending.png` e `error.png`.

A prévia em `/NotasFiscais/Captura` foi conferida com Playwright MCP em 1360 × 880 e 390 × 844. As capturas locais ficam em `artifacts/trello/preview.png` e `artifacts/trello/mobile.png`. Foram usados dados sintéticos para geração, envio, detecção dos dois documentos, edição da cotação, cancelamento, retomada e falha parcial. A consulta real verificou somente leitura do quadro e do modelo.

A retomada de uma NF enviada foi validada com dados fictícios pela chave em 1360 × 880 e pela pasta em 390 × 844. As capturas estão em `artifacts/trello/reopen.png` e `artifacts/trello/reopen-mobile.png`. Com os originais disponíveis, ambos os caminhos abriram a prévia sem nova captura ou solicitação de assinatura. A reserva incerta aguardou conferência e a nota sem envio abriu o editor.

## Acompanhamento das notas

A [central de acompanhamento](acompanhamento.md) consulta o quadro, metadados de anexos e [ações de mudança de lista](https://developer.atlassian.com/cloud/trello/guides/rest-api/action-types/) com GET. O administrador escolhe uma única lista de origem na central. O grid lê a lista e o checklist. Marcar um item na página do cartão marca o mesmo item no Trello. A verificação de assinaturas baixa o XML ou o PDF anexado e troca a versão assinada, sem criar cartões. O fluxo preexistente de criação confirmada compartilha o ID retornado com a central.

## Pasta padrão e anexos

Com acesso direto ao diretório, a captura cria a pasta FORNECEDOR NUMERO diretamente no destino autorizado. O nome também deve constar no cartão. A lista acompanhada delimita o envio. O cartão precisa ter sido criado ou escolhido na Captura, ou estar vinculado à nota no acompanhamento. A criação, a escolha de um cartão existente e o botão **Sincronizar anexos** da etapa 4 copiam os arquivos. O servidor sozinho nunca acessa pastas locais.

O navegador abre diretamente a pasta correspondente. Guarde nela apenas os documentos que o quadro pode receber. São aceitos PDF, XML da própria NF, JPEG, PNG, TXT, DOC, DOCX, XLS, XLSX, ODT e ODS. Limite de 20 MiB por arquivo e 8 MiB para o XML. O envio não percorre subpastas. Um XML incompatível impede o envio do conjunto. A comparação usa nome e tamanho. Em caso de tamanhos divergentes, revise o anexo e use outro nome para uma versão nova.

A versão do Autentique só é usada com todas as assinaturas. A cópia local recebe o sufixo ASSINADA e um resumo do conteúdo. Apenas a versão corrente do lote de PDFs gerados entra na sincronização, preservando versões anteriores. Nenhuma assinatura é inferida pelo nome do arquivo.

No Firefox, ao criar o cartão, o navegador usa os arquivos disponíveis na captura em memória e a versão disponível do Autentique. Para um cartão existente, selecione **Sincronizar anexos** na etapa 4. Arquivos adicionais, como boletos, precisam ser anexados diretamente no Trello quando o navegador não permite ler a pasta local.
