# Importações independentes de consumo e preços — 29/11/2026

O fluxo conjunto foi substituído por duas importações independentes em `/DataUpdates` (alias `/DateUpdates`). Ambas usam cards por competência, um único CSV, prévia sem gravação e confirmação por token com validade padrão de 15 minutos. Trocar/remover o arquivo invalida a prévia. O histórico de consumo e o financeiro são persistidos separadamente.

## Consumo

`IConsumptionImportService` / `ConsumptionImportService` processa exclusivamente `R_CONS_DIARIO`. Não recebe o relatório de preços nem depende do leitor setorial. Competências encerradas exigem todos os dias do mês; o mês corrente exige de 1 até hoje em Brasília. Competências futuras, lacunas, dias duplicados, quantidades inválidas e precisão incompatível continuam impeditivos. Zeros, frações e negativos são preservados.

A média persistida é sempre `decimal.Round(total / dias disponíveis, 3, MidpointRounding.AwayFromZero)`. A média do relatório não fornece valores ao cálculo e não impede a gravação: apenas diferenças absolutas **maiores que 1** produzem aviso. Diferença igual a 1, arredondamentos menores e média informada vazia/inválida são ignorados. Se os blocos trouxerem médias diferentes, a comparação considera a maior diferença em relação à média calculada. O total informado continua sendo uma conferência adicional, sem substituir as quantidades diárias.

Produtos ausentes em `items.Code` são cadastrados com código, descrição e unidade do diário antes dos registros de consumo. A classificação inicial segue o padrão da entidade `Item`; não é inferida uma classificação de criticidade. Divergências de unidade entre diário e cadastro ou entre blocos não são validadas nem convertidas; itens existentes mantêm sua unidade cadastrada. Descrições conflitantes entre blocos e limites dos campos do cadastro continuam sendo validados.

Cadastro, diário, consolidação mensal e histórico são gravados na mesma transação. Falhas revertem inclusive os novos itens. O lock PostgreSQL por competência é compartilhado com o financeiro; um segundo lock serializa a criação de cadastros entre competências. Reimportações substituem as quantidades dos produtos enviados sem soma, exclusão de produtos ausentes ou duplicação. Isso também permite ampliar um mês parcial até seu fechamento.

O preço mensal é consultado em `monthly_item_prices` pelo código e pela competência; sua ausência gera `MonthlyConsumption.UnitPurchasePrice = null` em registros novos. Reimportar consumo preserva preços anteriores e utiliza o preço financeiro já disponível. Não exige preço para gravar consumo. A cobertura do snapshot é verificada novamente na confirmação, inclusive na virada do dia.

## Financeiro

`IMonthlyPriceImportService` / `MonthlyPriceImportService` importa somente os preços de `R_SAI_SETOR_ESP_CONSO`. `SectorConsumptionImportService` é o leitor auxiliar desse relatório. CSV usa CsvHelper, Windows-1252 e cultura pt-BR, com colunas variáveis e cabeçalhos repetidos.

A competência é exclusivamente a do card. Não há comparação de datas, unidades, quantidades, totais ou conjuntos de produtos com o diário. Não são criados itens, diários ou mensais de consumo pelo financeiro. Preços podem ser importados antes do cadastro ou do consumo: ficam associados ao código Soul MV em `monthly_item_prices`, único por `(ProductCode, ReferenceMonth)`.

As regras anteriores de resolução do valor unitário foram mantidas:

1. Valores zerados são desconsiderados.
2. Um único preço positivo distinto é copiado diretamente, sem exigir quantidade/valor total.
3. Preços positivos distintos usam `soma de Valor Total / soma de Qtd Moviment.` somente nas linhas com preço positivo, preservando sinais de devoluções.
4. O cálculo usa `decimal`, sem arredondamentos intermediários; o ponderado é arredondado ao final para seis casas com `AwayFromZero`.

Quando não houver valor unitário determinável, o produto recebe `null` e um aviso, sem bloquear o registro dos demais valores. Erros de estrutura/leitura do documento continuam impedindo a confirmação. Não se convertem preços inválidos em zero ou números positivos arbitrários.

A confirmação substitui o conjunto de preços da competência: códigos ausentes no novo relatório e preços indisponíveis passam a `null`. Atualiza somente `UnitPurchasePrice` nos consumos mensais existentes, sem alterar seus totais, médias, cobertura ou registros diários. Preços, atualização dos valores mensais e histórico financeiro são gravados em uma transação. Falhas preservam os preços anteriores. O comportamento é o mesmo importando preços antes ou depois do consumo.

## Banco e compatibilidade

A migration `20261129132124_SeparateMonthlyPrices` cria `monthly_item_prices` e `financial_imports` e copia os valores de `MonthlyConsumption.UnitPurchasePrice` já existentes, inclusive `null`, para a nova tabela por código/competência. A coluna antiga permanece para as consultas e contratos analíticos existentes; os serviços mantêm sua sincronização. Não há criação fictícia de histórico financeiro antigo. O rollback remove apenas as duas novas tabelas; os preços na tabela mensal de consumo permanecem.

`consumption_imports` continua exclusivo do diário. `financial_imports` registra arquivo, competência e data da importação financeira. A aplicação continua sem executar migrations automaticamente ao iniciar.

## Interface e testes

As abas Consumo e Financeiro reutilizam os mesmos cards e painel de upload, com arquivo único e conteúdo adequado ao tipo. O estoque PDF continua separado. A operação usa `LoadingOperationState` e o bloqueio visual existente; a interface é liberada após prévia, confirmação e falhas.

Execute `dotnet build` e `dotnet test --no-build`. Testes PostgreSQL utilizam bancos aleatórios em uma instância indicada por `CONSUMPTION_TEST_CONNECTION`; não usam o banco da aplicação. A suíte cobre importações em ambas as ordens, cadastro automático, unidades divergentes, tolerância da média, `null`, atualização de preços, preservação de quantidades, concorrência, rollback e migração com dados anteriores.

## Validação e aplicação local

Em 29/11/2026, a compilação terminou sem erros ou avisos e os 93 testes passaram, incluindo integração PostgreSQL e migração com dados anteriores. A instância de testes foi criada em `/tmp`, separada do banco da aplicação.

A migration foi aplicada manualmente ao banco local `fiora` em `127.0.0.1:5432`, após backup em `/home/luigi/.local/state/fiora/backups/fiora-before-independent-prices-20261129T132947Z.dump`. A comparação de contagens e hashes confirmou conteúdo idêntico nas 18 tabelas preexistentes. Não havia consumos mensais antigos para copiar nesse banco; a preservação de preços positivos e null foi exercitada no teste de migração. O histórico financeiro iniciou vazio, sem dados de teste.

A validação em Chromium com banco e conta temporários confirmou os uploads separados, a prévia de cadastro automático, a tolerância da média do exemplo 1060,5 / 1061,0, o consumo sem preços, a importação financeira e o histórico após recarregar, além do layout em 390 px.
