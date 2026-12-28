# Reposição

A reposição abastece a Farmácia Central (997) e a Farmácia do Centro Cirúrgico (998) a partir do Fracionamento (1059). O que o Fracionamento não tem é pedido à CAF (999), no caso de medicamentos e soros, ou ao Almoxarifado (996), no caso de materiais. Este documento descreve as regras do cálculo. O uso das telas está no [guia](guia.md), e os contratos estão em [Contratos HTTP](api.md).

## Tipos de produto

O tipo separa a sugestão em **medicamentos**, **soros** e **materiais** e define a quem pedir quando falta no Fracionamento. Ele fica em `item_classifications` (migration `ClassifyProductTypes`): produto, tipo, autor e data. As espécies ficam em `item_species`. Sem linha gravada, vale a sugestão do Fiora, calculada a cada leitura por `ProductTypeRules` (`Services/Replenishment/ProductTypes.cs`). A sugestão segue esta ordem:

1. **Espécie do MV** na posição de estoque mais recente em que o produto aparece. "Medicamento" sugere medicamento, ou soro quando o nome segue a regra dos soros (abaixo). Espécies de material hospitalar, equipamento de enfermagem, cirurgias, higiene, limpeza, expediente, impressos e laboratório sugerem material. Espécie, classe ou subclasse de soros ou de soluções parenterais sugerem soro. Bem permanente fica sem sugestão.
2. **Nome**: soro (regra abaixo), remédio das listas de princípios ativos (controlado, alta vigilância, antibiótico, antifúngico e antiviral) ou termo de material (luva, cateter, seringa, compressa…). Sem espécie do MV e sem termo conhecido, a sugestão é medicamento, a confirmar. Nomes com dieta, fórmula ou nutrição ficam sem sugestão, e também os produtos cuja espécie do MV não diz o tipo.

Até 28/12/2026 havia um passo entre os dois: a categoria antiga do catálogo (`items."ItemType"`), que a importação deduzia pelo nome. A coluna, o enum e o classificador saíram do projeto (migration `SeparatePurchasesByProductType`), e nenhum tipo foi gravado no lugar dela.

A sugestão pelo nome, e o produto sem sugestão, aparecem em **A confirmar** e **Sem tipo**, em Configurações → Produtos. As que vêm da espécie do MV já valem sem confirmação.

**Regra dos soros.** O nome precisa trazer soro, cloreto de sódio, NaCl, SF, SG, fisiológico, glicose, glicosado, dextrose, ringer, água destilada ou bidestilada, água para injeção, manitol, bicarbonato de sódio ou solução polieletrolítica, **e** um volume de 100 mL ou mais ("500ML", "1.000 ML", "1L"). A ampola de 10 mL continua medicamento.

**Espécies.** São opcionais, várias por produto, e valem para qualquer tipo. O Fiora sugere no máximo uma, só para medicamentos e soros: controlado, antibiótico, antifúngico, antiviral ou alta vigilância. A sugestão usa o nome, a subclasse do MV (psicotrópicos, controlados, antibióticos…) e listas de princípios ativos. Morfina e fentanil são de alta vigilância e controlados: vale controlado. A lista de controlados da reposição inclui os opioides, os benzodiazepínicos e os demais itens da Portaria 344 comuns no hospital. Na reposição, pesam só as espécies marcadas como fora dela. De início, só **Controlado**.

**Fora da reposição.** Produtos com uma espécie fora da Reposição, mesmo que tenham outras, e produtos com **abastecimento direto no 997** não ficam no Fracionamento e não aparecem na sugestão. Quem grava medicamento sem espécie decide que ele não é controlado. Por isso o painel já traz a espécie sugerida, e o lote grava a sugestão junto.

### Tabelas de tipos e espécies

A equipe cria os próprios tipos e espécies em Configurações → Classificação. As tabelas vêm da migration `AddProductCatalog` e são a fonte da leitura; `Kind` e `Species` de `item_classifications` só acompanham.

| Tabela | O que guarda |
| --- | --- |
| `product_types` | Tipo: nome, base (medicamento, soro ou material, que decide entre CAF e Almoxarifado) e se está ativo |
| `species_groups` | Grupo que organiza as espécies na lista: Controle, Segurança, Classe terapêutica e Mecanismo de ação |
| `product_species` | Espécie: nome, grupo, se entra na Reposição e se está ativa. Só **Controlado** fica fora |
| `item_species` | Uma linha por espécie do produto. Só existe para produto com tipo gravado |
| `item_classifications.TypeId` | O tipo do produto, um só |
| `item_catalog_settings.Restock` | Forma de reposição: automática (0, o padrão de todos), sempre acompanhar (1) ou sob demanda (2). A tela grava, mas a tabela de Críticos ainda não usa |

- **Registros do sistema.** Os tipos 1 a 3 e as espécies 1 a 5 correspondem aos códigos antigos mais 1 (`CatalogType.IdOf`, `CatalogSpecies.IdOf`). Podem ser renomeados, mas não excluídos, porque as sugestões apontam para eles.
- **Nomes sem repetição.** `Key` é o nome em maiúsculas e sem acento, com índice único em cada tabela.
- **Exclusão.** O banco recusa excluir tipo ou espécie em uso e grupo com espécies. Apagar o tipo gravado de um produto apaga as espécies dele.
- **Gravação dupla.** `ItemClassification.Classify` escreve nas colunas antigas e nas tabelas novas. Com isso, voltar à versão anterior do Fiora não exige desfazer a migration.
- **Ressincronização.** A migration `ResyncProductClassification` leva às tabelas novas o que a versão anterior gravou só nas colunas antigas. Depois de voltar de versão e publicar de novo, repita essa conferência: a versão antiga não conhece as tabelas novas.
- **Limite da volta de versão.** As colunas antigas guardam uma espécie só. Uma versão anterior veria **Controlado**, se houver, ou a primeira das cinco do sistema.

## Consumo por setor

A reposição usa o consumo por setor do R_SAI_SETOR_ESP_CONSO (`sector_consumptions`), atribuído ao estoque da farmácia que abastece o setor (`ConsumptionSectors`):

| Setor | Vai para | Quando |
| --- | --- | --- |
| Centro cirúrgico e kits de cirurgia, parto normal e cesariana | 998 | O produto está vinculado ao 998 |
| Demais setores assistenciais | 997 | O produto está vinculado ao 997 e o setor não tem estoque próprio vinculado ao produto |
| Farmácia, almoxarifado, fracionamento, CAF e áreas administrativas | Nenhum | O Almoxarifado abastece direto, ou o setor só movimenta estoque |

O centro cirúrgico é a exceção do 997. Se o produto não está vinculado ao 998, o consumo do centro cirúrgico não vai para a Farmácia Central. Um setor tem estoque próprio quando o produto está vinculado a um estoque de mesmo nome ou da mesma área (hemodiálise, CME e esterilização, nutrição e lactário). Nesse caso, o setor se abastece desse estoque.

Os nomes dos setores são lidos sem acento e sem pontuação. O centro cirúrgico é reconhecido por "centro cirúrgico", "C. cirúrgico" e "bloco cirúrgico". Os kits, por "kit" com cirurgia, parto ou cesárea, além de "parto normal" e "cesárea". Clínica cirúrgica e UTI cirúrgica continuam assistenciais e vão para o 997. A recuperação pós-anestésica, quando é um setor próprio, também vai para o 997.

## Sugestão diária do 997 e do 998

`ReplenishmentPlanService` (`GET /api/reposicao/diaria`) calcula a cada leitura quanto cada produto vinculado ao 997 ou ao 998 precisa para **2 dias (4 plantões)** e de onde tirar. Entram só os produtos vinculados ao destino em Configurações. Controlados e produtos de abastecimento direto no 997 ficam de fora e aparecem apenas na contagem **Fora da lista**. Sem espelho de estoque importado, a lista fica vazia.

**Consumo diário.** Para cada destino, o serviço soma o consumo por setor atribuído a ele (tabela acima) e divide pelos dias cobertos. São duas médias, e vale a maior: a dos 12 meses fechados anteriores ao mês corrente e a dos 3 mais recentes desses 12. Um aumento recente pesa logo, e uma queda recente não derruba a meta de uma vez. Mês importado antes de terminar, isto é, com a importação financeira anterior ao fim do mês, conta só os dias até a importação. Importado no primeiro dia, fica de fora. Mês sem importação não entra.

**Unidade.** O consumo vem na unidade do relatório de preços do mês (`monthly_item_prices.report_unit`). Unidade vazia ou igual à do produto entra como está. Unidade igual à de origem da regra de exportação do produto (por exemplo, L para galão) é convertida pelo fator da regra. Qualquer outra unidade tira o mês da média, e o produto mostra **Conferir unidade**.

**Meta e necessidade.** A meta é o maior valor entre 2 × consumo diário e o mínimo manual, quando o mínimo do produto está aplicado ao destino e na unidade do produto. A necessidade é a meta menos o saldo utilizável do destino, que soma os lotes com quantidade positiva e validade a partir de hoje. O valor é arredondado para cima: para a unidade inteira ou, nos produtos em mL, para a embalagem (mL por embalagem do catálogo, ou o único volume que aparece no nome).

**Origem e lotes.** A necessidade sai primeiro do 1059. O resto vai à CAF (999), para medicamentos e soros, ou ao Almoxarifado (996), para materiais. Produto sem tipo deixa o resto em **Sem tipo** até ser classificado. Em cada origem, os lotes utilizáveis são tomados em ordem FEFO (validade, depois número do lote) e em múltiplos da embalagem. Quando o 997 e o 998 disputam o mesmo produto no 1059, o mais vazio, com menor saldo em relação à meta, é servido primeiro. A quantidade que nenhuma origem tem é a **falta**.

**Situações.** **Repor**: as origens cobrem tudo. **Parcial**: cobrem só parte. **Sem saldo**: nenhuma origem tem o produto. **Separado**: todas as partes foram marcadas. **Abastecido**: o saldo já cobre a meta. **Sem consumo**: não há consumo nem mínimo. **Conferir unidade**: algum mês ficou fora por unidade. A lista segue essa ordem e, dentro de cada situação, a menor cobertura em dias vem primeiro.

## Pedido do 1059

`GET /api/reposicao/fracionamento?dias=` calcula o pedido do Fracionamento à CAF e ao Almoxarifado. Quem pede escolhe na hora quantos dias o 1059 deve cobrir, de 1 a 30 (o padrão é a semana, 7). Entram os produtos vinculados ao 997, ao 998 ou ao 1059, com as mesmas exclusões da sugestão diária. O produto vinculado só ao 997 ou ao 998 também entra, porque o 1059 abastece os dois.

**Simulação.** O cálculo percorre a cobertura dia a dia a partir do espelho. A cada dia saem os lotes vencidos do 1059 e dos destinos. Em seguida, o 1059 completa a meta de 2 dias de cada destino, primeiro o mais vazio em relação à meta e com lotes FEFO, e cada destino consome a sua média diária. No último dia, o 1059 completa as metas mais uma vez, para que o 997 e o 998 terminem a cobertura com os 2 dias deles. O que o 1059 não tem em algum dia entra no pedido. Um lote do 1059 que vence antes de sair, portanto, não conta.

**Meta e necessidade.** A meta do 1059 (`target`) soma o que ele entrega aos destinos na cobertura e o mínimo manual aplicado ao 1059, quando há. A necessidade soma o que faltou no 1059 durante a simulação e o que falta para ele terminar a cobertura com o mínimo. O valor é arredondado como na sugestão diária. Saldo utilizável e cobertura em dias são do 1059. O consumo diário soma o do 997 e o do 998. `expiresBy` é a validade do primeiro lote do 1059 que vence dentro da cobertura.

**Origem.** A necessidade vai à CAF, para medicamentos e soros, ou ao Almoxarifado, para materiais, em lotes FEFO e em múltiplos da embalagem. Produto sem tipo fica em **Sem tipo**. O que a origem não tem é a falta. As situações são as da sugestão diária.

**Marcações.** As separações em vigor para o 997 e o 998 já saíram da origem (1059, CAF ou Almoxarifado) e entraram no destino, e a simulação começa assim. A marcação do próprio 1059 (**Solicitado**) encerra a origem, como na sugestão diária.

## Separado e solicitado

`POST /api/reposicao/separacoes` registra o que saiu de uma origem para um destino: produto, unidade, lotes, quantidades, autor e hora (`replenishment_picks` e `replenishment_pick_lots`, migration `RecordReplenishmentPicks`). A tela chama de **Separado** o que sai do 1059 e de **Solicitado** o que foi pedido à CAF ou ao Almoxarifado no Soul MV.

A marcação vale até o próximo espelho de estoque. Enquanto ele não chega, a marcação desconta os lotes da origem e a necessidade do destino, e o produto sai da lista quando todas as partes estão marcadas. Marcar uma parte encerra aquela origem. Se saiu menos que o sugerido, o resto passa para a origem seguinte. Na última origem, o resto vira falta. O espelho importado depois da marcação já traz a transferência: a marcação deixa de contar e não pode mais ser desfeita.

Limites conhecidos:

- Se o espelho for gerado antes de a transferência entrar no Soul MV, o produto volta à lista.
- Vale uma marcação por produto, destino e origem até o próximo espelho. Uma segunda tentativa recebe 409 com o nome de quem marcou.
- O envio repetido com o mesmo identificador e os mesmos lotes é aceito uma vez só. Com outros lotes, retorna 409.
- A validade gravada de cada lote vem do cadastro de lotes. Um lote digitado que não existe no cadastro fica sem validade.
- O que foi solicitado para o 1059 só entra no saldo dele, na sugestão do 997 e do 998, com o próximo espelho.

## Indicadores

`GET /api/reposicao/indicadores` resume a reposição com as metas de hoje. O que já foi separado ou solicitado para um estoque conta como estoque dele.

**Nível por tipo.** Para o 997 e o 998, com a meta de 2 dias, e para o 1059, com o pedido de 7 dias, cada produto cai numa faixa:

| Faixa | Quando |
| --- | --- |
| Na meta | Não resta necessidade depois das marcações |
| Sem saldo | Resta necessidade, e o estoque não tem saldo utilizável nem marcação |
| Crítico | O que o estoque tem cobre menos de 1 dos 2 dias da meta (no 1059, menos de 2 dos 7 dias) |
| Abaixo da meta | Entre crítico e na meta |
| Sem consumo | Sem meta: sem consumo atribuído nem mínimo. Fica fora da barra |

A tela mostra uma barra por tipo (medicamentos, soros, materiais e, quando há, sem tipo) em cada estoque, com os números ao lado.

**Últimos 14 dias.** Para cada dia e destino, o serviço conta os produtos com meta hoje e quantos deles tinham saldo para essa meta no espelho daquele dia (`stock_snapshots`, só lotes dentro da validade). Dia sem espelho fica sem valor. A meta é a de hoje para todos os dias: o histórico mostra se o saldo de cada dia cobriria a meta atual. O mesmo dia traz quantos produtos foram marcados (data de Brasília), separados do 1059 ou solicitados à CAF ou ao Almoxarifado. Um produto marcado duas vezes no dia, da mesma origem, conta uma vez.

**Repor primeiro.** Os 8 produtos a repor (sem saldo, parcial ou repor) com a menor cobertura no 997 e no 998. O desempate segue a situação, o nome e o estoque. A API manda a lista inteira: o [filtro geral por tipo e espécie](itens-em-estoque.md#filtro-geral-por-tipo-e-espécie) vale antes do corte nos 8. Ele também vale para as outras abas, e Marcar todos, copiar e imprimir usam só o que está na tela.

## Avisos

`GET /api/reposicao/avisos` (`ReplenishmentAlertRules`, em `Services/Replenishment/ReplenishmentAlerts.cs`) confere a cada leitura os lotes e os saldos do 997, do 998 e do 1059. Assim o farmacêutico vê numa lista só o que pede atenção, sem abrir produto por produto. Os avisos de lote, de FEFO, de contagem e de unidade valem para os produtos da reposição: os vinculados, sem os controlados e os de abastecimento direto no 997. Os avisos de saldo fora do lugar olham qualquer produto com saldo nos três estoques.

| Aviso | Nível | Quando |
| --- | --- | --- |
| Lote vencido | Crítico | Lote com validade anterior a hoje e saldo no espelho, em qualquer um dos três estoques |
| FEFO fora de ordem | Atenção | Entre dois espelhos seguidos dos últimos 7 dias, saiu um lote enquanto outro, que vence antes e ainda estava na validade, tinha saldo e continuou com saldo |
| Vence antes de acabar | Atenção | No consumo atual, um lote que vence nos próximos 30 dias ainda terá saldo no vencimento |
| Saldo negativo | Atenção | Lote com saldo abaixo de zero no espelho |
| Contagem com erro | Atenção | Menos de 95% das contagens dos últimos 28 dias bateram com o saldo do sistema |
| Controlado no 1059 | Atenção | Controlado com saldo no Fracionamento, que não guarda controlados |
| Abastecimento direto no 1059 | Atenção | Produto de abastecimento direto no 997 com saldo no Fracionamento |
| Saldo sem vínculo | Informativo | Saldo no 997 ou no 998 sem vínculo do produto com esse estoque, ou no 1059 sem vínculo com nenhum dos três |
| Unidade do consumo | Informativo | Algum mês de consumo do destino ficou fora da média por causa da unidade |

A lista vem do mais grave ao informativo. Dentro de cada aviso, a ordem é 997, 998 e 1059, depois o nome do produto.

**FEFO fora de ordem.** O serviço compara, dois a dois, os espelhos diários (`stock_snapshots`) dos últimos 7 dias, com o de 7 dias atrás como ponto de partida. Lotes sem controle (SEM LOTE) e sem validade (31/12/9999) ficam de fora. Em cada produto e estoque vale a última saída fora de ordem. O aviso só aparece enquanto o lote que devia sair continua com saldo e na validade no espelho mais recente. A tela mostra o que saiu, de qual lote e em que espelho, além do lote a usar primeiro, com validade e saldo. Com menos de 2 espelhos na janela, não há saída para comparar, e a tela avisa.

**Vence antes de acabar.** Os lotes com validade saem em ordem FEFO, no consumo diário da sugestão (o maior entre a média de 12 meses e a dos 3 meses recentes). Cada lote começa a sair quando o anterior acaba ou vence e sai até o dia do vencimento, inclusive. A sobra é arredondada para baixo, na unidade ou na embalagem, e entra no aviso quando é maior que zero. No 997 e no 998, vale o consumo do próprio destino, e só nos destinos vinculados ao produto. No 1059, vale a soma do consumo dos dois destinos. Sem consumo atribuído, o lote todo sobra. A projeção usa só o saldo do espelho: o que chegar depois não entra.

**Saldo fora do lugar.** Controlados e produtos de abastecimento direto no 997 com saldo no 1059 geram aviso. No 997 e no 998 eles são esperados. Para os demais produtos, o saldo precisa de vínculo: no 997 e no 998, com o próprio estoque; no 1059, com qualquer um dos três, porque o Fracionamento abastece os produtos do 997 e do 998.

**Limites.** Os avisos usam o espelho mais recente e os espelhos diários dos últimos 7 dias. Uma saída fora de ordem também pode ser uma devolução ou um acerto de lote no Soul MV. Por isso o aviso descreve a saída e o lote a usar primeiro, sem dizer que houve erro. A meta de acurácia (95%) e as janelas (7, 30 e 28 dias) estão fixas no código.

## Contagens

`GET /api/reposicao/{estoque}/contagens` e `POST /api/reposicao/{estoque}/contagens` (`StockCheckService`, em `Services/Replenishment/StockChecks.cs`) mantêm as contagens da aba **Contagens** para o 997, o 998 e o 1059. A lista traz os produtos que podem ser contados no estoque, com o saldo do sistema (todos os lotes) e as contagens dos últimos 28 dias, incluindo as que bateram. Pode ser contado o produto com estoque padrão e vinculado ao estoque. No 1059, basta o vínculo com o 997, o 998 ou o 1059. A lista inclui os controlados, que também são contados.

A contagem grava em `location_stock_checks` o saldo do sistema, a quantidade física, a unidade, o autor e o dia. O cliente envia o saldo que mostrou. Se o saldo mudou, ou a unidade do produto mudou, a API recusa com 409 e a tela pede para atualizar a lista. O mesmo identificador enviado de novo com os mesmos dados é aceito uma vez só. A acurácia é a parte das contagens em que o físico bateu com o sistema, e abaixo de 95% vira o aviso **Contagem com erro**.

