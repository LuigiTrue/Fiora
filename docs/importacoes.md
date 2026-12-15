# Importações e regras de negócio

O backend reutiliza os leitores originais. A competência selecionada e o conteúdo do relatório têm papéis diferentes em cada fluxo. O frontend deve enviar o arquivo original, o tipo e a competência.

| Formato | Comportamento confirmado |
| --- | --- |
| R_CONS_DIARIO | Cobertura diária completa até o fim do mês encerrado ou até hoje em Brasília. Identificação por código Soul MV. Preserva sinal, frações e zero. Calcula a média decimal em três casas com AwayFromZero. Diferença absoluta da média informada maior que 1 gera aviso. Reimportar substitui os dados dos itens enviados. O preço pode estar ausente |
| R_SAI_SETOR_ESP_CONSO | Leitura independente de preços, inclusive antes do cadastro do item. Ignora zeros. Um preço positivo distinto é usado diretamente. Com preços positivos distintos, pondera pelo total e pela quantidade das linhas elegíveis, incluindo devoluções. Seis casas no arredondamento final. Preço indeterminável permanece nulo. Reimportar substitui os preços da competência e sincroniza os consumos mensais vinculados |
| R_RESUMO_ENTRADA | Cabeçalhos de 11, 18 ou 20 campos. Trata linhas de continuação por página, código numérico do produto, data dd/MM/yyyy na competência e conferência do total geral quando presente. Mantém movimentos e substitui o conjunto do mês na confirmação |
| Espelho de estoque (R_CONF_LOTE) em CSV ou PDF | Um arquivo até 10 MiB. O CSV é o formato recomendado: traz os produtos sem controle de lote, gravados no lote `SEM LOTE` com validade-sentinela 31/12/9999, e é recusado se o estoque atual de um produto não bater com a soma dos lotes. O PDF não consegue ler linhas sem lote nem lotes sem dígito. Lote repetido em duas linhas soma as quantidades e fica com a validade mais próxima. Validação de conteúdo e leiaute Soul MV, parsing de produto/lote/local e gravação transacional. Remove saldos obsoletos, inativa itens ausentes e captura a posição mensal (`inventory_positions`) e a fotografia diária por lote (`stock_snapshots`, uma por data de Brasília; reimportar no mesmo dia substitui a do dia). O retorno de sucesso ocorre após o commit. O nome exibido no fluxo antigo era informação de sessão |
| Estoque JSON | Importador legado de itens, lotes, locais e saldos. O serviço permanece disponível internamente |

O leitor CSV usa vírgula como separador, Windows-1252, números pt-BR, aspas e campos de largura variável conforme o relatório. A identificação de duplicatas, o tratamento de cabeçalhos e as validações de precisão pertencem a cada parser. Preserve `CsvReportFormat`, os leitores específicos, os testes sintéticos e os locks transacionais por competência.

A API aceita um CSV não vazio, com até 10 MiB e nome de até 255 caracteres. O calendário parte do ano anterior ou do histórico mais antigo. Uma competência de consumo já importada volta a pendente quando o novo dia em Brasília ultrapassa a cobertura. A prévia expira por padrão em 15 minutos. Ao trocar o arquivo ou cancelar, o cliente deve descartar o ticket. Reiniciar o processo invalida as prévias pendentes. Uma instância do serviço suporta requisições sucessivas no único Web Service definido para esta etapa.

No diário, blocos com o mesmo código e dia não são somados. O leitor distingue repetição idêntica de quantidades conflitantes e verifica a cobertura antes da persistência. Os relatórios financeiros e de entradas mantêm suas próprias regras de agrupamento.

A lógica de consumo/preço e os casos de dados faltantes, substituição e concorrência têm descrição complementar em [importações independentes](historico/importacao-mensal-conjunta.md). As seções de aplicação de migrations nesse documento são registros históricos.
