# Visão geral

A Visão geral (`/Home`) reúne os indicadores de todas as áreas e quatro abas curtas sobre o estoque. Cada número leva à tela que mostra os detalhes. Abaixo do cabeçalho fica o banner terracota da referência (`PageBanner`), com o atalho **Explorar estoque**.

| Parte | Origem | Conteúdo |
| --- | --- | --- |
| Estoque | `GET /api/inicio/painel` (`HomeDashboardService`) | Quatro cartões; cada um abre a aba do assunto |
| Compras, notas e reposição | `GET /api/inicio/areas` (`AreaIndicatorsService`) | Quatro cartões; cada um abre a tela da área já filtrada |
| Abas | A mesma resposta do estoque | Críticos, Podem faltar, Parados e Lugar errado |

As duas leituras são independentes: se uma falha, a outra continua na tela e a que falhou oferece **Tentar de novo**. O servidor faz todo o cálculo. O frontend só filtra e limita a prévia.

Todas as regras somam os filhos no produto mestre ([famílias](arquitetura.md#famílias-mestrefilho)). Os limites ficam em um só lugar, `backend/Services/Intelligence/StockRules.cs`, e voltam na resposta (`rules`) para os textos da tela.

| Constante | Valor | Uso |
| --- | --- | --- |
| `CriticalCoverageDays` | 15 | Crítico: cobertura abaixo disso, em produto de uso recorrente |
| `UrgentCoverageDays` | 7 | Faixa de perigo dentro dos críticos |
| `AverageWindowDays` | 90 | Média diária da cobertura, da projeção e do baixo giro (3 meses) |
| `RecurringWeeks` / `DemandWeeks` | 3 / 13 | Uso recorrente: semanas com saída, das 13 da janela acima |
| `MinimumCoveredDays` | 30 | Mínimo de dias do diário; abaixo disso vale a base mensal |
| `AverageMonths` / `RecurringMonths` / `FallbackMonths` | 3 / 2 / 6 | Base mensal: competências da média, meses com saída para o uso ser recorrente e competências lidas |
| `RuptureHorizonDays` / `RuptureWindowDays` / `RuptureWindows` | 90 / 30 / 3 | Projeção de ruptura em janelas de 30 dias (3 meses) |
| `DeliveryHorizonDays` | 180 | Até onde a aba Atenção projeta o estoque para comparar com a entrega da SC |
| `SlowCoverageDays` / `SlowWindowDays` | 180 / 180 | Baixo giro |
| `ExpiryAlertDays` | 90 | Alerta de validade no baixo giro |
| `TransferConcentration` / `TransferWindowMonths` | 0,90 / 6 | Consumo concentrado num setor |
| `PharmacyStockCode` | 997 | Guarda de controlados e itens de abastecimento direto |

## Bases comuns

- **Estoque utilizável.** Soma dos lotes com validade a partir de hoje nos estoques que contam no pedido de compras (`PurchaseScope`: 996, 997, 998, 999, 1059, 1103, 1765, 1458 e os gravados como "conta no pedido"). Lote vencido não conta.
- **Média diária.** Soma do consumo diário da janela até a última data importada, dividida pelos dias com registro na janela (dia sem linha do produto conta como zero). A cobertura e a projeção usam a maior média entre 30 e 90 dias, para o consumo recente pesar mais. Produto com saldo que não saiu nos 90 dias usa a de 180. Produto zerado usa os 90 dias que terminam na última saída dele, se ela foi nos últimos 90: senão, o que falta há semanas pareceria sem uso. Zerado com a última saída antes disso conta como sem consumo e sai de Críticos e de Sob demanda; o que não pode faltar (criticidade Z, carrinho ou maleta, mínimo no cadastro) não tem esse limite. Com menos de 30 dias de diário nos últimos 90, a média usa as 3 últimas competências completas (quantidade ÷ dias), e a tela avisa "Média pelos meses fechados".
- **Uso recorrente ou esporádico.** É recorrente o produto (somando a família) que saiu em pelo menos 3 das 13 semanas da janela; na base mensal, em 2 das 3 competências. Com menos de 90 dias registrados, a exigência cai na mesma proporção. Sem recorrência não há data de ruptura, porque a média não diz quando sai a próxima unidade. Isto não é o padrão **Esporádico** da aba Curva ABC (`DemandPattern`, 52 semanas), que serve à análise e à acurácia.
- **Unidade.** Se a unidade do relatório de consumo de algum membro difere da unidade do mestre, o produto sai de críticos e ruptura (somar unidades diferentes daria um número falso). A contagem aparece no aviso do topo (`freshness.unitMismatch`).
- **Pedidos em aberto.** `OpenSolicitations`: saldo a receber das SCs dos últimos 3 meses. Entrega prevista a partir de hoje entra na projeção; SC sem data prevista ou com a data vencida aparece à parte e não entra ([regras](acompanhamento-entregas.md)).
- **Produtos avaliados.** Os itens ativos e os inativos com consumo nos últimos 6 meses (diário dos últimos 180 dias ou, na base mensal, uma das 6 competências fechadas). A importação do espelho inativa o item que não vem no relatório, ou seja, sem saldo; sem essa regra, o produto zerado que continua sendo consumido sumiria dos críticos justamente quando acaba.
- **Atualização.** O topo mostra a hora do espelho de estoque, até quando vai o consumo diário (com dias de registro na janela) e o período do consumo por setor.

## Indicadores das áreas

| Cartão | Regra | Abre |
| --- | --- | --- |
| SCs em aberto | SCs emitidas nos últimos 3 meses com saldo a receber e item não cancelado, e a soma dos itens ([regras](acompanhamento-entregas.md)) | Acompanhamento de Entregas |
| Entregas atrasadas | Itens dessas SCs com data prevista vencida; a descrição conta os que estão sem data | Acompanhamento de Entregas, só atrasadas |
| Notas com pendência | Notas na lista de origem do Trello com alguma pendência aberta ([regras](acompanhamento.md)). O cartão mostra só o total; o que falta em cada nota fica na tela dela | `/NotasFiscais/Acompanhamento?pendencia=pendentes` |
| Faltas na reposição | Produtos do 997 e do 998 sem saldo ou críticos, com as mesmas faixas da aba Indicadores da Reposição | `/Reposicao?aba=indicadores` |

O total de notas segue a permissão do Acompanhamento: cada área (`purchases`, `invoices`, `replenishment`) vem nula para quem não a consulta, e o cartão some. A data do espelho de estoque fica na linha de atualização, com link para a Atualização de dados.

## Abas

A aba fica em `?aba=` (`ruptura`, `parados`, `transferencias`); Críticos abre sem parâmetro. Cada aba tem dois painéis lado a lado (empilhados abaixo de 1100 px): a lista com até 8 linhas e, ao lado, o gráfico que a filtra. **Ver tudo** abre a tela completa, onde ficam a busca, os demais filtros e a exportação.

| Aba | Lista | Ao lado | Ver tudo |
| --- | --- | --- | --- |
| Críticos | Criticidade Z primeiro, depois o que acaba antes | Produtos por categoria (filtra) | Análise de estoque, aba Críticos |
| Podem faltar | Ruptura mais próxima primeiro | Produtos por mês da ruptura (filtra) | Itens em estoque, com risco de ruptura |
| Parados | Até 10 barras com o maior valor parado | Parados que vencem em 90 dias | Itens em estoque, parados, por valor |
| Lugar errado | Sugestões de transferência | Sugestões por motivo (filtra) | Análise de estoque, aba Transferências |

As seções seguintes descrevem as regras de cada assunto. Elas valem também para as telas de destino.

## Cartões do estoque

| | |
| --- | --- |
| Pergunta | Quanto há em cada problema agora? |
| Métricas | Críticos (e quantos urgentes), ruptura em 3 meses (e quantos já no 1º mês), valor parado em baixo giro (produtos e sem preço), sugestões de transferência (e produtos) |
| Regra | As mesmas dos blocos abaixo; os números são a contagem integral, sem filtro |
| Corte | Nenhum |
| Ordem | Hierarquia fixa: críticos → ruptura → baixo giro → transferências |
| Ação esperada | Clicar no cartão abre a aba do assunto e põe o foco no título dela |

## Produtos com estoque crítico

Produto retirado da lista em Análise de estoque fica fora daqui e das contagens por 15 dias ([como funciona](analise-estoque.md#críticos)). Ele volta em `dismissed`.

| | |
| --- | --- |
| Pergunta | Que produtos acabam antes de uma compra normal chegar? |
| Métrica | Cobertura = estoque válido em todos os locais ÷ maior média diária entre 30 e 90 dias. A Análise de estoque e a exportação mostram o período do consumo (`freshness.coverageFrom` a `coverageTo`: do primeiro dia com registro nos últimos 90 até o último importado, ou as 3 competências fechadas) |
| Uso recorrente | Cobertura abaixo de 15 dias, com média positiva: abaixo de 7 **urgente** (perigo), de 7 a 14 **crítico** (atenção). Zerado entra com cobertura 0 e ruptura hoje, se saiu nos últimos 3 meses |
| Uso esporádico | Só entra o que não pode faltar: criticidade Z, item de carrinho ou maleta, ou com mínimo no cadastro. Zerado é **urgente**; abaixo do mínimo é **crítico**. O mínimo com estoque escolhido compara só o saldo desse estoque; sem estoque, o total. Mínimo em outra unidade não é comparado |
| Sob demanda | Os demais esporádicos com cobertura abaixo de 15 dias. Vêm em `onDemand`, fora da contagem |
| Quando acaba | Projeção diária só com o estoque de hoje: a tela não analisa SC (decisão de 23/12/2026). Por isso a data pode ser antes da mostrada na Ficha e em Itens em estoque, que contam as SCs no prazo |
| Colunas da prévia | Produto (com o motivo, quando é esporádico), estoque (todos os locais), consumo (média por dia e semanas com saída) e quando acaba |
| Corte da prévia | Categoria |
| Ordem | Criticidade Z primeiro, depois a data em que acaba, a curva ABC e o nome (servidor) |
| Ação esperada | Pedir reposição urgente, remanejar estoque ou retirar da lista o que já foi resolvido. A Análise de estoque exporta Excel e PDF |

## O que pode faltar nos próximos 3 meses?

| | |
| --- | --- |
| Pergunta | O que vai faltar se nada mudar, mesmo com os pedidos que já existem? |
| Métrica | Data da ruptura projetada e a janela de 30 dias em que cai |
| Regra | Simulação dia a dia por 90 dias (`HomeDashboardService.Project`): o estoque válido de todos os locais é consumido em ordem de validade (FEFO), o lote que vence sai do saldo, os pedidos entram na data prevista e o consumo diário é o maior entre as médias de 30 e de 90 dias (tendência conservadora; o histórico começa em 2026 e não permite sazonalidade). A ruptura é o primeiro dia sem saldo para o consumo. Produtos críticos ficam só em **Críticos**, e os de uso esporádico não têm data |
| Visual | Barras horizontais com a quantidade de produtos por mês (1 a 3); cada barra filtra a tabela |
| Colunas da prévia | Produto, estoque utilizável, ruptura prevista (data e dias) e pedido em aberto |
| Corte da prévia | Mês escolhido nas barras |
| Ordem | Ruptura mais próxima primeiro |
| Ação esperada | Antecipar o pedido ou cobrar a SC dos primeiros meses |

## O que está parado ocupando estoque?

| | |
| --- | --- |
| Pergunta | Onde está o dinheiro parado e o que vai vencer nele? |
| Métrica | Saldo de lotes válidos em todos os locais e o valor pelo último preço conhecido de cada membro da família |
| Regra | Cobertura acima de 180 dias ou nenhum consumo positivo nos últimos 180 dias, com saldo positivo. Valor parcial quando algum filho não tem preço; sem preço quando nenhum tem. Alerta de validade: nos lotes que vencem nos próximos 90 dias, a quantidade e o valor que não devem ser usados antes de vencer, e o primeiro vencimento. O uso projetado vem do consumo da família no último ano (dias com registro de algum membro), gastando os lotes de todos os membros por validade (`StockExpiryRiskService`) |
| Visual | Até 10 barras com o maior valor parado, com saldo e cobertura; os produtos sem preço aparecem só em Itens em estoque |
| Lista da prévia | Os que vencem em 90 dias: produto, primeiro vencimento, quantidade e valor |
| Ordem | Maior valor primeiro; sem preço no fim, por saldo |
| Ação esperada | Remanejar, oferecer a outra unidade, suspender compra ou priorizar o uso do que vence |

## O que está guardado no lugar errado?

| | |
| --- | --- |
| Pergunta | Que saldo deveria estar em outro estoque? |
| Regra | Uma regra por produto, nesta prioridade: 1) controlado → 997; 2) cadastro com abastecimento direto no 997 → 997; 3) um setor responde por 90% ou mais do consumo de 6 meses → estoque desse setor (pelo papel do estoque: hemodiálise, CME, nutrição; ou pelo nome igual ao do setor); 4) tipo do produto: hemodiálise → estoque da Hemodiálise, esterilização → CME, dieta enteral → Nutrição. A sugestão sai para cada estoque do pedido que guarda saldo e não é o destino |
| Colunas da prévia | Produto, quantidade, onde está e destino sugerido |
| Corte da prévia | Motivo |
| Ordem | Pela prioridade da regra, depois nome e estoque de origem |
| Ação esperada | Fazer a transferência no Soul MV. A mesma lista aparece na aba Transferências da Análise de estoque |

O consumo por setor vem do relatório financeiro (R_SAI_SETOR_ESP_CONSO), que passou a gravar as quantidades por setor em `sector_consumptions`. Até o relatório ser reimportado depois da migration, a regra 3 fica parada e a tela avisa.

## Estados da tela

- **Carregando:** Skeleton da atualização, das duas filas de cartões e dos dois painéis da aba, com aviso para leitor de tela. As abas já funcionam enquanto os dados carregam.
- **Erro:** mensagem e "Tentar de novo" na parte que falhou; o resto da tela continua.
- **Sem permissão:** quem não tem **Visão geral** vê os atalhos das telas liberadas; quem não tem nada, o aviso para procurar o administrador. A API responde 403.
- **Produto também em estoque não liberado:** fica fora de críticos, ruptura e parados, e um aviso mostra quantos são ([acesso](acesso.md)).
- **Vazio:** cada aba explica o que significa não ter itens (sem humor em críticos, ruptura e valores).
- **Dado indisponível:** "Sem preço", "Sem consumo" e "Sem registro" nunca viram zero.

## O que saiu da tela

Busca, filtros por faixa e por valor, paginação e exportação ficaram nas telas de destino de cada **Ver tudo**. O consumo de cada produto está na Ficha. A acurácia tem aba própria na Análise de estoque. A grade "Estoque por item e local" deu lugar a [Itens em estoque](itens-em-estoque.md).

## Testes

`tests/Fiora.Consumption.Tests/HomeDashboardTests.cs` cobre o cálculo puro (família Midazolam com três filhos, base mensal, projeção FEFO, pedidos no prazo e vencidos, baixo giro com valor parcial e validade, regras de transferência, unidade divergente, estoque zerado de item inativado pelo espelho) e a integração com PostgreSQL. `MonthlyPriceImportTests.SectorQuantitiesArePersistedAndReplacedWithTheMonth` cobre a gravação por setor. `AreaIndicatorsTests.cs` cobre os totais das áreas e a permissão das notas. No frontend, `tests/visual.spec.mjs` exercita os cartões, as abas, o filtro por mês, a ida ao Acompanhamento já filtrado e a falha isolada das áreas, com os dados sintéticos de `tests/fixtures.mjs`.
