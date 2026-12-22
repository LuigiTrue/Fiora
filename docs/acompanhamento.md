# Acompanhamento de Notas Fiscais

## Uso diário

Abra **Operações → Acompanhamento de Notas Fiscais** em `/NotasFiscais/Acompanhamento`. A tela indica problemas; a correção acontece no Trello. A primeira aba mostra a fila por vencimento, com as vencidas primeiro. Cada linha traz só a NF, o fornecedor, o vencimento, o valor, **O que falta** em etiquetas curtas (vermelho quando falta, amarelo quando o Fiora não conseguiu conferir) e o botão **Cartão**, que abre o cartão no Trello. Os quatro indicadores (Na lista, Faltando algo, Vencidas, Vencendo) e as etiquetas de **O que mais falta** filtram a tabela. O filtro escolhido fica no endereço (`?pendencia=pendentes`, `?pendencia=carta-de-correcao`…), e o cartão **Notas com pendência** da Visão geral abre a tela com ele aplicado. Os totais financeiros ficam em **Análises**, com as séries temporais, categorias, prioridades e fornecedores. No celular, as notas viram uma lista empilhada.

1. A captura pelo Portal Danfe registra a nota. Para notas anteriores ou para recuperar um registro que falhou, use **Registrar nota → Importar XML**. Os arquivos permanecem no computador. A central não varre pastas locais.
2. Sem chave, escolha **Cadastrar sem chave**. Confira as possíveis duplicidades pesquisando o número.
3. Abra **O que falta** na ficha da nota e use **Abrir no Trello** para corrigir. Quando a correção não muda o XML, registre **Já resolvido** ou, para contrato e número da cotação, **Carta de correção**, com a justificativa ou a referência.
4. **Registro de Produtos** guarda o que chegou na nota: produto (busca por código ou nome), quantidade recebida, data do recebimento e número da SC do Soul MV, se houver. Um registro por produto e SC. As SCs do produto aparecem com o que falta e a entrega prevista; um clique preenche o número. A remoção pede confirmação. É uma das fontes do [Acompanhamento de Entregas](acompanhamento-entregas.md).
5. **Dados do XML** mostra só o que veio da nota: número, CNPJ, emissão, valor, contrato, cotação, pagamento, dados bancários lidos, chave, parcelas e informações complementares. Campos vazios ficam ocultos. Use **Ler de novo** em O que falta para consultar o cartão.
6. O painel é uma cópia da lista de origem do Trello (decisão de 19/12/2026). Na sincronização, a nota cujo cartão não está mais na lista, seja porque foi movido para outra lista, arquivado ou excluído, sai do painel com **Pago por inferência do Trello** e a data da detecção. Use o filtro **Situação → Pago por inferência do Trello** para rever as baixas. A volta do mesmo cartão à origem reabre a nota como **Devolvida**. Se a NF tiver outro cartão na lista de origem, sem outra ficha (cartão recriado), o Fiora refaz o vínculo com o evento **Vínculo refeito** em vez de dar baixa. Se a lista vier vazia na leitura, nenhuma baixa é feita e o aviso fica em cada nota.
7. Selecione o período e demais filtros antes de abrir **Lista do que falta**. O texto cobre todas as páginas da seleção e omite chaves, dados bancários, links e observações livres. Confira os destinatários antes de copiar e compartilhar por conta própria.

## Arquitetura e fontes

O controlador `backend/Api/InvoiceTrackingController.cs` usa os serviços de `backend/Services/Tracking/`. `TrackingBridge` observa a captura, o envio ao Autentique e a criação confirmada de cartão sem repetir essas operações se a central estiver indisponível. `InvoiceXml` extrai os dados, `InvoiceRegister` grava e audita, `InvoiceRules` classifica, `InvoiceSync` lê integrações e `TrackingDashboard` agrega os dados locais. A interface fica em `frontend/src/features/tracking/`, usa o cliente tipado `frontend/src/api/tracking.ts` e o padrão de abas do Fiora. Consulte os [contratos HTTP](api.md#acompanhamento-de-notas-fiscais).

| Origem | Dados e limitações |
| --- | --- |
| Portal Danfe e XML local | A integração de captura encontrada no projeto é o Portal Danfe. Usa emitente, chave, série, número, emissão, total e situação informada. O XML fornece informações complementares, cobrança, número da fatura, meios de pagamento, datas e valores de duplicatas. Validação estrutural e da chave sem atestar autenticidade fiscal. |
| Operador | Entrada, correções, cotações, conferência de documentos, referências de cartas e associação inicial de cartão. Guarda usuário, data, origem e justificativa. |
| Navegador | Após gravar localmente, informa o nome do PDF. O nome não garante que o arquivo ainda exista. O registro fiscal pode existir antes da gravação local. |
| Autentique | Recupera o identificador e o ambiente do recibo local do envio confirmado. Quando disponível, o link do documento é restrito ao titular do recibo. Não consulta assinaturas nem presume conclusão. |
| Trello | ID da lista de origem, cartão, etiquetas, movimentos, checklist, anexos, data de vencimento e dados da descrição estruturada do Fiora quando disponíveis. O navegador também sincroniza documentos da pasta autorizada. |
| Cotações | Várias notas podem compartilhar uma cotação. A situação do documento é conferida por nota. Quando a pasta da cotação é encontrada no Google Drive (vínculo automático ou escolhido na captura), a situação passa a Localizada e a ficha mostra o link da pasta. Veja [Google Drive](google-drive.md). |

### Banco e privacidade

A migration `20261212211916_TrackInvoiceProcessing` estende `danfes` com identificação fiscal, referência local, informações protegidas, vínculos, datas, estado operacional, revisão e controle de sincronização. A relação com `quotations` passa a aceitar ausência de cotação. Reutiliza `suppliers` por CNPJ e `quotations` por número. Adiciona quatro tabelas.

| Tabela | Finalidade |
| --- | --- |
| `invoice_parts` | Vencimento, valor, origem e quitação de cada parcela. |
| `invoice_issues` | Uma ocorrência atual por categoria e nota, com estado, evidência, observações, datas e responsável. |
| `invoice_events` | Histórico de avaliações, conferências, correções, pagamentos, devoluções e reenvios. O ID externo da movimentação é único por nota. |
| `invoice_settings` | Limites de prioridade, associações de listas e resultado das sincronizações. |
| `invoice_products` | Registro de Produtos (migration `RegisterInvoiceProducts`, 17/12/2026): nota, produto, quantidade (`numeric(18,3)`, maior que zero), data do recebimento, número da SC opcional (coluna `OrderNumber`; registros antigos podem ter o número de uma OC), autor e hora. Apagar a nota apaga os registros; o produto não pode ser apagado com registro. A SC se liga a `purchase_solicitations` pelo número e pelo produto na leitura, sem chave estrangeira, porque pode ainda não ter sido lida do Drive. |

A chave de acesso e o ID do cartão possuem índices únicos. O PostgreSQL serializa verificações concorrentes por CNPJ, série e número. Sem chave, uma coincidência suspeita gera conflito para conferência. A revisão da nota e das configurações impede sobrescritas silenciosas. Dados antigos sem avaliação aparecem para conferência. O protótipo de navegador com exemplos locais não é importado.

Acesso HTTPS e Identity para Admin, Farmacia e Almoxarifado. Os perfis da central podem conferir documentos. A API rejeita alterações manuais de pagamento, pagamento de parcela, encaminhamento e devolução para todos os perfis. Consulta não tem acesso à central. Configurações globais exigem Admin. O Fiora usa CSRF, respostas HTTP sem cache e Data Protection para dados complementares e bancários. A chave de acesso indexada, totais, observações e histórico exigem proteção de acesso ao banco. Não inclua dados bancários ou credenciais nos campos livres. Os arquivos integrais não são persistidos pela central.

## Regras e leitura dos indicadores

- Pendências podem ser confirmadas, possíveis, não verificadas ou resolvidas. As três primeiras entram na fila de trabalho. O indicador de conferência inclui casos possíveis, não verificados e registros anteriores sem avaliação. As categorias podem se sobrepor. Os totais consolidados contam uma nota e seu valor integral uma vez. Os valores não são saldo em aberto.
- A validação do contrato de gestão procura 45/2022 no texto normalizado (`InvoiceRules.Extract`). Depois de CONTRATO, CONTR, CONT, CTO, CG ou C.G., com ou sem "de gestão" e "nº", lê o número como o fornecedor escreveu: com barra, hífen, ponto, espaço ou "de" (45/2022, 45-2022, 45 2022, 45 de 2022, 45/22), tudo junto (452022, 0452022, CONTRATODEGESTAO452022) ou com ano curto colado (4522, aceito só para anos de 15 a 35). Zeros à esquerda caem. Sem palavra-chave, só a grafia 45/2022 ou 45/22 isolada conta, para não confundir com datas e valores. Diferencia ausência, divergência e múltiplos candidatos. O contrato escrito tudo junto não vira candidato a cotação. Na tela, a pendência aparece como **Sem contrato 45/2022**, **Contrato 44/2022, não 45/2022** ou **Mais de um contrato** (`InvoiceRules.Label`); a descrição gravada no histórico não muda. Para cotação, procura sequências de exatamente sete dígitos em infCpl. A prévia permite escolher entre candidatos distintos ou editar o número.
- O número da cotação e a disponibilidade do documento são independentes. Documento desconhecido fica não verificado até conferência. A indicação manual de não localização abre pendência confirmada. Documento localizado deixa a fila correspondente.
- A modalidade parte dos [códigos de pagamento da NF-e](https://www.nfe.fazenda.gov.br/portal/exibirArquivo.aspx?AspxAutoDetectCookieSupport=1&conteudo=+97zJVvurKU%3D#page=3) e de expressões do texto complementar quando aplicável. Pix exige indício de chave. Transferência exige banco, agência e conta. Nenhuma das duas exige boleto. Dados extraídos são indícios e precisam de validação independente.
- Para boleto, a central procura upload com tamanho positivo, indicação de PDF e nome compatível. Exclui nomes de comprovantes, cancelamentos, exemplos e modelos. Ausência de correspondência gera suspeita, sem leitura de conteúdo. Se o quadro não pôde ser consultado, o sistema preserva a evidência anterior e indica a falha. Sem evidência anterior o estado fica não verificado.
- A prioridade usa dias corridos até a parcela aberta mais próxima com data disponível, com suporte ao vencimento legado. Antes de hoje é vencida, de hoje a três dias é crítica, de quatro a sete é alta, de oito a quinze é moderada e depois é normal. Sem vencimento conhecido a prioridade é indeterminada. Notas pagas saem da fila de vencidas e críticas.
- As etiquetas **SEM COTAÇÃO** e **SEM CONTRATO DE GESTÃO** do cartão geram uma única pendência, **Carta de correção**, que diz o que corrigir. Enquanto a etiqueta está no cartão, essa pendência substitui a do XML sobre o mesmo assunto (número da cotação ou contrato). Quando a etiqueta sai do cartão, a próxima sincronização encerra a carta de correção e a pendência do XML que ela cobria, com registro no histórico. Uma resolução manual do operador prevalece sobre a etiqueta. A comparação do nome ignora acentos e maiúsculas (`InvoiceRules.Evaluate`).
- A fila considera as notas com passagem registrada pela lista de origem. Apenas os cartões presentes nessa lista têm pendências avaliadas no painel. O checklist do cartão define as pendências: NF assinada, Cotação e Boleto têm pendência própria (o boleto é dispensado para Pix e transferência), e qualquer outro item desmarcado aparece como **Falta no checklist** com o nome do item. Ao marcar um item no Trello, a próxima sincronização retira a respectiva pendência da ficha. Dizeres obrigatórios do XML são avaliados separadamente. O filtro de encaminhamento aceita qualquer remessa do período, a tabela mostra a última e o total conta cada nota uma vez.
- A baixa presumida indica a data em que o Fiora notou o cartão fora da lista de origem. Não comprova liquidação bancária. A baixa sai da seleção padrão. O histórico mantém os movimentos e a reabertura após retorno.
- Os gráficos mostram os últimos 12 dias, semanas iniciadas na segunda ou meses até o fim do filtro ou hoje. Contam notas distintas por intervalo de encaminhamento e eventos de abertura e resolução. Uma nota reenviada em dois intervalos pode aparecer nos dois. O ranking apresenta até seis fornecedores por quantidade de ocorrências abertas.

## Sincronização e implantação

A abertura do painel lê uma projeção de dados persistidos. O cache em memória expira em 30 segundos e é invalidado por gravações da central no processo. A agregação e a paginação usam a projeção no servidor. O painel não lê PDFs nem chama APIs externas.

**Ler de novo**, na ficha, consulta o vínculo individual. **Sincronizar** lê a lista de origem paginada, descarta modelos e processa lotes de até 40 notas. Cartões anteriores à central podem ser recuperados pelo recibo local protegido do Fiora quando o ID, o quadro, o ambiente, a chave, o documento e os dados estruturados conferem. Sem recibo válido ou uma NF associável, importe o XML e confira o vínculo. Notas fora da origem não entram na fila por terem sido cadastradas.

### Cartões sem nota no Fiora

A sincronização completa cria uma ficha com origem **Cartão do Trello** para cada cartão ativo da lista de origem que não tem nota vinculada. Assim, os cartões já existentes no quadro aparecem na fila. A ficha usa os dados do próprio cartão (`backend/Services/Tracking/CardAdoption.cs`):

- O número vem de `NF 123`, `NF-e 123` ou da chave de 44 dígitos. O cartão precisa ter um único número.
- O fornecedor vem da linha `Fornecedor:` da descrição ou do primeiro segmento do título que não seja NF, cotação, vencimento ou validade, como em `NF 123 - FORNECEDOR - 1234567 - VENCIMENTO 10/01/2027`. Um fornecedor de mesmo nome é reaproveitado. Sem correspondência, o fornecedor é cadastrado sem CNPJ.
- A cotação vem de um único número de sete dígitos. Uma cotação atende vários fornecedores: cartões com o mesmo número apontam para o mesmo registro de `quotations`. Série, emissão e total vêm da descrição estruturada do Fiora quando existirem. O vencimento vem da data do cartão.
- Sem total, o valor aparece como **A conferir** e soma zero nos indicadores financeiros. A pendência **Identificação** pede a importação do XML.

Cada cartão é gravado separadamente. Um conflito isolado no banco deixa só aquele cartão de fora e não interrompe a sincronização. Um cartão fica de fora quando não tem número único de NF ou fornecedor identificável. Também fica de fora quando outra ficha já o reconhece ou repete a mesma NF e fornecedor. Nesse caso, a associação normal ou a conferência resolve o vínculo, e a mensagem da sincronização informa quantos cartões ficaram de fora. Ao importar o XML ou cadastrar a nota com o mesmo número e um fornecedor compatível, a ficha criada pelo cartão recebe chave, CNPJ, série, emissão e total. O cartão, as pendências e o histórico são mantidos. Dados divergentes geram conflito para conferência. Na ação **Chave** de uma ficha sem CNPJ, o fornecedor é associado pelo CNPJ da chave.

Com a pasta padrão autorizada, **Sincronizar** cria a pasta `FORNECEDOR NÚMERO` de cada cartão da lista que ainda não a tem. O nome usa o fornecedor do cartão, como na captura. Para uma ficha criada pelo cartão, o navegador procura na pasta o XML com o mesmo número de NF e o envia vinculado ao cartão (`POST /xml` com `CardId`). O servidor só aceita o XML se a ficha desse cartão ainda não tiver chave, se o número coincidir e se o CNPJ, quando conhecido, for o mesmo. A ficha recebe chave, CNPJ, série, emissão, total, parcelas e dizeres. A partir daí, os documentos da pasta seguem para o cartão como nas demais notas. Uma pasta sem o XML fica aguardando a próxima sincronização. Dois XMLs com o mesmo número impedem a leitura da pasta. O navegador atualiza a projeção local a cada minuto enquanto a tela estiver visível sem diálogo e ao voltar para a aba.

O serviço lê [ações de mudança de lista](https://developer.atlassian.com/cloud/trello/guides/rest-api/action-types/) dos cartões presentes na origem. A baixa depende só da leitura completa e bem-sucedida da lista de origem (cartões abertos, paginada): cartão vinculado que não aparece nela dá baixa na nota, com o evento **Encaminhamento** (quando a nota estava na lista) e **Pago por inferência do Trello**. Todas as baixas da leitura são feitas de uma vez, sem esperar o lote de 40 notas e sem consultar cada cartão. Erros de rede, autenticação ou limite interrompem a leitura e não dão baixa. Lista vazia também não dá baixa, por segurança. A baixa não comprova pagamento bancário: cartão movido por engano para outra lista também sai do painel, e volta quando o cartão retorna à origem. Notas em **Movido para análise** de versões anteriores recebem a baixa na primeira sincronização.

Há exclusão mútua por processo, verificação de revisão no banco e uma nova tentativa de leitura em erros transitórios 503/504. O limite e a pausa de requisições usam o serviço Trello existente. A falha fica visível sem apagar a última leitura bem-sucedida. Dados nunca consultados, com erro ou com mais de 24 horas são sinalizados. A data do último lote bem-sucedido não garante que todo o acervo tenha sido atualizado.

### Antes de ativar em ambiente operacional

1. Garanta cópia de segurança, banco de destino conferido, HTTPS, permissões e chaveiro persistente do ASP.NET Core Data Protection. Preserve a mesma identidade da aplicação e as chaves antigas. Chaves efêmeras podem tornar os complementos fiscais e os recibos ilegíveis após a troca do contêiner.
2. Revise o SQL e as migrations anteriores pendentes. Aplique a migração EF Core de forma controlada ao ambiente autorizado. O backend não migra na inicialização. Não reverta a coluna de cotação para obrigatória com notas sem cotação. Para reversão, planeje a recuperação a partir do backup.
3. Atualize o backend e o frontend juntos. Mantenha as configurações existentes de [captura](captura-nfe.md), [Autentique](autentique.md) e [Trello](trello.md). As variáveis `Trello__ApiKey`, `Trello__ApiToken` e `Trello__BoardId` ficam no servidor. Mantenha os recibos em diretório privado persistente.
4. Confirme o fuso `Tracking__TimeZone`, inicialmente `America/Sao_Paulo`. Selecione uma única lista ativa no painel administrativo. Para inicialização, `Tracking__SourceListId` aceita o ID da lista. A escolha salva no banco prevalece. No ambiente local foi selecionada a lista TESTE. Trocar a lista altera o escopo da fila.
5. A rotina periódica é opcional. `Tracking__IntervalMinutes=0` ou variável ausente a mantém desligada. Valores positivos são limitados ao intervalo de 5 a 1440 minutos. Habilite em apenas uma instância. Quando habilitada, a rotina começa 30 segundos após a inicialização e processa um lote por intervalo. Dimensione conforme o volume e os limites do quadro.

Comandos de referência para a raiz do projeto em ambiente autorizado, depois de conferir a conexão e o backup.

```sh
dotnet ef migrations script --idempotent --project backend/Fiora.csproj --output /tmp/fiora-migracoes.sql
dotnet ef database update 20261212211916_TrackInvoiceProcessing --project backend/Fiora.csproj
```

## Homologação local

A execução da solução com o fluxo do Trello aprovou 164 testes, incluindo 27 casos da central, e manteve 45 testes relacionais legados optativos desativados. A verificação TypeScript e o build Vite passaram. O aviso de nulabilidade preexistente em `ExecutiveInventory.cs`, linha 54, permanece.

- Migração aplicada em PostgreSQL 16 descartável, isolado por socket. Reimportar a mesma chave retornou o mesmo ID. O fluxo de cadastro manual, associação da chave e importação adicionou as informações da cotação e parcela à ficha existente.
- O transporte de teste simula saída, análise, indisponibilidade do cartão, falhas de autorização, arquivamento, baixa, retorno e sincronizações repetidas. Os casos de teste verificam o bloqueio das quatro ações manuais, as contagens e a preservação do histórico.
- Playwright MCP em `/NotasFiscais/Acompanhamento`, 1440 × 900 e 390 × 844. Dados sintéticos para fila, filtro de baixas, bloqueio da conferência fora da lista e exibição de devolução. Capturas locais em `artifacts/acompanhamento/queue.png` e `queue-mobile.png`.
- Medição HTTP da versão anterior à restrição por lista, com 26 notas de cenários variados e 10.000 simplificadas com uma parcela e uma pendência cada. O filtro de pendências trouxe 10.026 notas em 402 páginas. A primeira consulta após invalidar o cache levou 623 ms. As repetições levaram 129, 50 e 89 ms. A última página trouxe uma nota em 93 ms e uma busca pelo número levou 66 ms. São medições pontuais, sem concorrência e sem latência externa.
- Os testes da central em `tests/Fiora.Consumption.Tests/InvoiceTrackingTests.cs` exercitam regras, ambiguidade, preservação de correções, reenvios, valores e integração com transporte Trello simulado. A validação não consultou serviços com documentos reais nem aplicou migrations no banco do hospital.

## Limites e evolução

A identificação de boleto por metadados pode falhar com nomes genéricos. O XML pode não conter todos os dizeres, dados bancários ou vencimentos. A central não comprova pagamento por extrato, não verifica a assinatura fiscal, não busca cotações no Drive e não monitora a assinatura do Autentique. Os vínculos passados dependem do XML, do registro local e da conferência do operador. O fluxo anterior de demonstração do navegador permanece separado.

Antes de ampliar o volume, avaliar agregações SQL e consultas de movimentos por cursor. Hoje a seleção de notas é incremental, mas cada lote relê os cartões da lista e o histórico dos vínculos ativos. Uma instalação com várias réplicas precisaria de coordenação distribuída do agendador. Outras melhorias incluem busca autorizada de cotações, validação de conteúdo de boletos e homologação das regras com amostras autorizadas do hospital.
