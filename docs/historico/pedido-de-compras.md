# Pedido de Compras do Fiora

> Desde 13/12/2026 o fluxo está exposto em `api/compras/pedidos` e na tela React; mudanças de regra estão em [Pedido de compras](../intelligence/phase-04-pedido-de-compras.md). A seção Tela atual descreve o acesso e a geração disponíveis em Pedido de Compras. O restante deste relatório registra a implementação anterior e suas regras de cálculo.

## Tela atual

Em **Pedido de Compras → Gerar Pedido de Compras**, informe identificação, referência e responsável. Cada categoria projeta os 30 dias seguintes à referência. O cálculo usa o consumo diário, o último saldo utilizável registrado em todos os estoques, incluindo Farmácia Central (997) e Fracionamento (1059), as perdas por validade e as entradas confirmadas até cada data. Considera também a proteção configurada na categoria e o mínimo do produto. Uma entrega no fim do período pode cobrir o total do mês e ainda deixar uma falta antes de sua chegada.

O grid mostra os produtos com necessidade positiva. **Qtd. aprovada** começa com a sugestão, em unidades de consumo. Se houver fator de embalagem, a sugestão é arredondada para embalagens inteiras. A quantidade aprovada pode ser editada, inclusive para zero. Os cards mostram a previsão do pedido inteiro e de cada categoria, independentemente da busca e da página. **Salvar quantidades** permite retomar a revisão em outra sessão. **Aprovar pedido completo** grava as edições e encerra a revisão de todas as categorias em uma transação. O comprador usa as quantidades aprovadas para fazer a solicitação no SOULMV.

A coluna **Consumo dos últimos 3 meses** exibe os totais líquidos dos três meses anteriores à referência, na unidade do produto. As barras compartilham uma escala por linha. O mês mais recente usa azul mais intenso, as hachuras indicam cobertura parcial e o traço identifica meses sem registros. Clique em qualquer célula para abrir a análise na própria linha. O gráfico mostra janeiro a dezembro do ano da referência e permite consultar o valor e os dias registrados de cada mês. Abaixo dele ficam a memória da sugestão em und, a unidade cadastrada do produto, o valor do saldo disponível e o CV das quinzenas completas. O valor do saldo é a quantidade disponível multiplicada pelo preço unitário salvo na geração.

O preço unitário vem do mês da referência. Na ausência de preço positivo, usa-se o mês imediatamente anterior. A linha expandida informa a competência usada. Cada valor é a quantidade aprovada multiplicada pelo preço unitário. Se faltarem preços nos dois meses, os cards identificam o subtotal e quantos produtos ficaram sem preço. Quando nenhum produto selecionado tem preço, a previsão fica indisponível até importar os preços e recalcular.

A seção **Conferência de produtos** permite conferir o estoque e registrar ordens em trânsito fora do grid. A sugestão inicial usa os dados disponíveis e desconta apenas entradas registradas e elegíveis. O traço na coluna de trânsito indica que as ordens ainda precisam de conferência. Produtos sem base de consumo ou de estoque aparecem nessa seção com a indicação **Sem sugestão**. Produtos sem categoria podem ser classificados na própria tela. Esses dois grupos ficam fora da aprovação. Para um pedido aberto gerado pelas regras anteriores, use **Recalcular pedido** antes de editar as quantidades na grade ou aprovar em lote. Ao recalcular, o sistema mantém as quantidades ajustadas dos produtos que ainda apresentam necessidade positiva e retira da compra os produtos que deixaram de atender a esse critério. Pedidos concluídos preservam seus valores históricos.

### Verificação de 30/11/2026

A suíte de 118 testes passou com PostgreSQL isolado. No Chromium, o cenário usou consumo de 2 unidades/dia e saldo de 10 unidades em dois produtos. O grid sugeriu 50 unidades de cada e ocultou um terceiro produto com saldo de 60. As edições para 40 e 10 unidades foram aprovadas em conjunto com um filtro ativo. Ao reabrir o pedido, o total era R$ 230,00, composto por 40 × R$ 5,00 do mês da referência e 10 × R$ 3,00 do mês anterior.

## Como o comprador usa a tela

Em **Operacional → Pedido de Compras**, abra uma solicitação em andamento ou clique em **Novo pedido de compras**. Informe descrição, data de referência e responsável. O sistema preenche o responsável com o login autenticado. As observações acompanham o cabeçalho. Configure as cinco coberturas e salve. O catálogo do pedido reúne os produtos ativos na criação. Produtos cadastrados depois entram em novos pedidos.

1. Escolha Medicamentos, Materiais, Higienização, Escritório ou CME. Em **Produtos sem classificação**, procure pelo código ou nome e vincule à etapa selecionada. A seção fica registrada também para pedidos futuros. O cadastro de consumo atribui um tipo genérico por padrão, por isso esse tipo requer decisão do comprador. Tipos específicos como medicamentos e soluções, material médico, limpeza, papelaria e esterilização têm correspondência direta.
2. Confira os parâmetros e clique em **Gerar sugestões**. A revisão usa unidades de consumo. O número de embalagens aparece na explicação. O horizonte aplicado no grid corresponde à geração gravada. **Recalcular etapa** aplica as alterações de cobertura. Trocar de etapa ou salvar e voltar também aplica alterações pendentes nos parâmetros.
3. Use a busca e os filtros para identificar risco de ruptura, criticidade Z, dados insuficientes e ajustes. **Conferir** abre “Por que este item está no pedido?”. A primeira aba reconstrói a conta. **Consumo**, **Saldo e OCs** e **Projeção** permitem confrontar valores e datas. A tecla Escape fecha o diálogo.
4. Na aba **Conferência**, verifique a unidade e a natureza do consumo, o saldo e as OCs na data de referência. Informe o fator de embalagem e, quando necessário, um mínimo operacional. Uma lista conferida de OCs vazia registra que o comprador verificou a ausência de pedidos confirmados. Uma contagem substitutiva vazia registra saldo conferido igual a zero. Salve a conferência para atualizar aquele produto.
5. Em **Decisão do comprador**, informe a quantidade aprovada em unidades de consumo e justifique a alteração. Quantidade zero exclui o item da compra e preserva sua memória. Uma decisão positiva exige embalagem inteira e conferência de consumo, estoque e OCs. Uma nova geração mantém a decisão manual e sinaliza **Reconferir ajuste**. O comprador pode confirmar a mesma quantidade com a justificativa.
6. **Concluir etapa** aceita uma etapa gerada sem produtos. Para uma etapa com pendências, registre a conferência ou a decisão correspondente. A quinta conclusão encerra a solicitação quando todos os produtos têm seção. **Ver concluídos** permite consultar o resultado. O valor do grid soma as quantidades aprovadas positivas multiplicadas pelos preços disponíveis. A indicação **parcial** identifica a falta de preço em parte dessas linhas. Sem nenhum preço aplicável, o grid mostra **Indisponível**.

Administração, Farmácia e Almoxarifado podem trabalhar no pedido. O perfil Consulta tem acesso à leitura. A solicitação interna começa e termina neste fluxo. Recebimentos futuros dependem de confirmação separada do fornecedor.

## Fontes e limites de interpretação

| Informação | Origem e tratamento |
| --- | --- |
| Catálogo e unidade | `Item` fornece código, descrição, unidade, atividade e tipo. O mapeamento persistido por produto tem precedência sobre `ItemType`. A chave do item no pedido impede contagem em duas etapas. |
| Consumo | `DailyConsumption` contém quantidade líquida por produto e dia. O sistema mantém frações, devoluções e zeros registrados. Uma data ausente fica como lacuna. A importação aceita competências em andamento e preserva produtos ausentes numa reimportação. |
| Disponibilidade | `ConsumptionImportRecord` identifica arquivo, competência, data final coberta e data de gravação. Não há versões diárias por produto. Para cada dia, utiliza-se a data mais tardia entre dia + defasagem cadastrada e o primeiro registro de importação daquela competência que cobre o dia. Sem histórico de importação, aplica-se somente a defasagem cadastrada. O valor inicial editável é um dia. A hipótese de cobertura por competência e a substituição das quantidades em reimportações limitam a reconstrução retrospectiva. |
| Uso final e ruptura histórica | O diário não discrimina movimento, setor de destino nem falta de estoque. O comprador confirma que a série representa consumo final na unidade cadastrada. Se o relatório misturar transferências, a composição deve ser resolvida na origem antes de confirmar. A tela permite registrar um intervalo de ruptura conhecida por produto no pedido. Dias afetados permanecem no histórico observado e ficam fora da estimação da média e dos ensaios comparativos que os atravessam. |
| Saldos e lotes | `StockBalance`, `Batch` e `Location` representam o último espelho conhecido por produto, lote e local. A geração soma os lotes de todos os locais com saldo registrado, inclusive locais marcados como inativos. A data da última atualização é informativa. O espelho não versiona saldos antigos nem fornece campos independentes de bloqueios e reservas. O comprador pode confirmar o espelho ou substituí-lo integralmente por uma contagem utilizável por local, lote e validade. |
| Ordens e prazos | `Quotation` identifica a cotação e `Danfe` registra dados da nota. Faltam linhas de OC com quantidades confirmadas, entregas parciais e previsões. A conferência específica do pedido registra número, quantidade pedida, quantidade recebida e data prevista de disponibilidade por parcela. A falta de datas históricas entre solicitação e disponibilidade para uso exige prazo de reposição cadastrado na etapa. |
| Preços | `MonthlyItemPrice` fornece o preço por código e competência da referência. O cálculo reutiliza o preço resolvido pela importação financeira de Saídas por Setor. A importação ignora preços zero, usa o preço positivo único ou resolve preços distintos pela razão entre totais financeiros e quantidades das linhas válidas. A estimativa depende da comparabilidade do preço com a unidade de consumo. O financeiro não valida conversões físicas. |
| XYZ e ABC | A última versão de `ItemCriticalityChange` até a referência preserva a decisão da equipe, inclusive a retirada de classificação. Z identifica alta criticidade. Para ABC, usa-se o resultado registrado em `AbcClassificationResult` com término mais recente até a referência, com desempate pelo identificador do resultado. Ausências permanecem visíveis. |

A aba Consumo agrega o diário em meses e informa a quantidade de dias registrados. A soma de um mês parcial representa apenas esses dias. O pico usa os meses completos e é uma observação histórica. A comparação entre as duas últimas quinzenas completas consecutivas mostra a variação recente. As contagens de períodos positivos e dias com zero ajudam a identificar intermitência. O relatório setorial alimenta exclusivamente preços. A composição gráfica disponível é a participação de cada estoque no saldo utilizável.

## Previsão e simulação retrospectiva

A referência representa o fechamento do dia. A projeção começa no dia seguinte. O motor lê até 365 dias anteriores, contados até a data de corte definida pela defasagem. Para as médias candidatas, a janela termina em referência menos defasagem. Cada data da janela deve ter quantidade disponível e utilizável. A média diária líquida é limitada inferiormente a zero para prever demanda física.

As origens históricas recuam de 15 em 15 dias a partir da referência. Em cada origem, o motor verifica a disponibilidade dos 90 dias de treinamento, calcula as três médias e confronta cada média multiplicada pelo horizonte com a soma observada nos dias seguintes. Usa somente origens comuns às três candidatas, com horizonte completamente observado até o corte da avaliação. A frequência de subestimação aparece como número de déficits sobre número de ensaios. A magnitude é a média dos déficits entre os casos subestimados. O erro absoluto médio é a média de `|previsão − consumo observado|` em unidades do produto.

Entre janelas atualmente utilizáveis, vence o menor erro absoluto médio. O desempate privilegia menos subestimativas e depois a janela mais curta. Sem ensaio comparável, aplica-se a menor janela completa disponível. Sem janela completa, usa-se a média dos dias utilizáveis nos últimos 90 dias. Se nenhum dia estiver disponível, a taxa e a demanda ficam indisponíveis e o item segue para revisão.

Para o CV, os blocos de 15 dias são adjacentes, sem sobreposição, ancorados para trás a partir de referência menos defasagem. O mesmo procedimento se aplica ao horizonte da etapa quando diferente de 15. Apenas blocos integralmente registrados fornecem totais. O desvio-padrão amostral divide a soma dos desvios quadráticos por `n − 1` antes de extrair a raiz. O CV é `100 × desvio / média` para média diferente de zero e pelo menos dois períodos válidos. Uma média líquida negativa decorre de devoluções superiores às saídas e produz o sinal correspondente na fórmula. O cálculo permanece separado da reserva e da criticidade XYZ.

## Da demanda às embalagens

| Parcela | Regra |
| --- | --- |
| Horizonte H | Modo manual usa a cobertura total informada. Modo calculado soma intervalo entre revisões e prazo cadastrado até disponibilidade para uso. Prazo de zero dias representa disponibilidade imediata. |
| Demanda D | Média diária selecionada × H. |
| Reserva R | Média diária × dias de segurança ou D × percentual / 100. |
| Estoque-alvo | D + maior entre R e mínimo operacional. Ambos representam a mesma proteção. |
| Saldo inicial S | Soma de quantidades positivas de lotes elegíveis na referência. Entram os saldos de todos os locais, inclusive os atualizados após a referência. Lotes vencidos na referência ficam fora do saldo utilizável. A contagem conferida substitui o conjunto inteiro, evitando descontar reservas duas vezes. |
| Entradas E | Para cada parcela de OC confirmada e conferida, considera-se pedida − recebida, se positiva e disponível entre referência + 1 e referência + H, inclusive. Atrasadas, sem data, fora do horizonte e entregues aparecem com o motivo da decisão. |
| Necessidade líquida N | Máximo entre zero e estoque-alvo − (S − perda por vencimento projetada) − E. |
| Embalagens e custo | Embalagens = teto de N / fator. O motor mantém o total e o número de dias da amostra durante o cálculo para que uma dízima na média diária não gere uma embalagem extra. Sugerida em unidades = embalagens × fator. Estimativa = unidades aprovadas × preço unitário da competência. |

Se algum parâmetro estiver inválido ao salvar um pedido, o formulário seleciona a etapa e informa o campo que precisa de correção.

A projeção diária retira o saldo remanescente de lotes cuja validade terminou, recebe as entradas datadas e consome primeiro o lote que vence mais cedo. O lote pode ser usado até o dia de validade inclusive. Entradas com validade futura desconhecida são tratadas como disponíveis até o final do horizonte. Demanda descoberta no dia é registrada separadamente e não gera saldo físico negativo. A primeira data com demanda descoberta sinaliza ruptura. A segunda projeção acrescenta a quantidade aprovada na referência mais o prazo cadastrado. Inicialmente ela coincide com a sugestão. Salvar um ajuste atualiza a curva simulada usando a memória gravada do item. Ela permite verificar uma falta antes da entrega mesmo quando a compra cobre o total do período.

Sem confirmação das OCs ou sem uma base de saldo, a necessidade líquida fica indisponível. Um espelho ainda sem conferência pode gerar estimativa provisória. Sem confirmação do consumo final ou fator positivo, o grid mantém a quantidade comprável pendente. Uma conferência identifica autor e instante. Alterações nos valores do diário ou do espelho usado após essa conferência retiram a respectiva confirmação no recálculo. O comprador pode documentar uma decisão para itens raros e críticos com histórico escasso.

## Exemplo verificável — cenário de teste

O teste `UsesComparableWindowsFefoRemainingReceiptsAndOneSafetyAllowance` usa dados sintéticos, restritos ao teste. Na referência de **01/10/2026**, há 240 dias com 2 UN/dia. As janelas de 30, 60 e 90 dias obtêm erro zero em sete origens comuns. A de 30 dias vence o desempate. As quinzenas completas somam 30 UN cada e têm CV de 0%.

| Passo | Conta |
| --- | --- |
| Cobertura manual | 45 dias. Intervalo de revisão de 15 dias e prazo de 7 dias são exibidos separadamente. |
| Demanda e proteção | 2 × 45 = 90 UN. Segurança de 20% = 18 UN. Mínimo = 12 UN. Alvo = 90 + 18 = 108 UN. |
| Lote | O saldo de 14 UN vence em 03/10. Nos dias 02 e 03/10, são usadas 4 UN. Em 04/10, perdem-se 10 UN e ocorre a primeira ruptura. |
| Recebimentos | OC de 12 UN com 4 UN já recebidas, disponível em 09/10. Entram 8 UN. A OC vencida e a OC sem data ficam pendentes. |
| Necessidade | 108 − (14 − 10) − 8 = 96 UN. |
| Embalagem | 96 ÷ 10 = 9,6 embalagens. Sugeridas 10 embalagens, equivalentes a 100 UN. |
| Estimativa | A R$ 1,25/UN em outubro, aprovar 100 UN equivale a R$ 125,00. Se o comprador aprovar 80 UN, a estimativa passa a R$ 100,00 e a sugestão de 100 UN continua visível. |
| Risco anterior à entrega | A chegada simulada de 100 UN em 08/10 cobre a demanda desse dia. O período descoberto começa em 04/10. |

## Persistência e implantação

A migration `20261129202349_AddPurchaseRequests` acrescenta cinco tabelas. `purchase_requests` guarda cabeçalho, situação e versão de concorrência. `purchase_stages` mantém parâmetros, geração e conclusão. `purchase_lines` guarda uma linha por pedido e produto, sua seção, os valores do grid, a aprovação e a justificativa. `purchase_memories` armazena em JSONB a base e o resultado da última geração do item. `purchase_products` mantém seção atribuída manualmente, fator e mínimo reutilizáveis em pedidos futuros. Todas as tabelas de domínio anteriores são preservadas pela nova migration.

A rota e o acesso pelo menu continuam em `/Operacional`. O componente utiliza `IPurchaseRequestService` para o fluxo transacional. O contrato analítico preexistente `IPurchasePlanningService` não modela pedidos, etapas, aprovações nem snapshots. A interface reutiliza o gráfico de Análise de Estoque e as mesmas classificações do cadastro.

A abertura lê cabeçalho, etapas e resumo dos itens. O popup consulta a memória do produto sob demanda. A geração consulta diário, catálogo, preços, classificações e saldos em lote e grava o conjunto numa transação. A chave do formulário e o lock transacional do PostgreSQL impedem duplicação ao repetir a criação. Uma versão de pedido impede sobrescrever trabalho concorrente. Uma falha de gravação reverte a alteração. O serviço de log da aplicação registra falhas técnicas e a lista permite retomar o último estado gravado. Novas importações somente afetam um item salvo quando o comprador solicita nova geração. A memória representa a geração vigente, e o valor anterior ao primeiro ajuste permanece na linha.

O projeto aplica migrations explicitamente. Em um banco já atualizado até `AddItemCriticalityHistory`, execute `dotnet ef database update` com a conexão do ambiente. A migration de retorno remove as cinco tabelas de compras, inclusive as solicitações gravadas nelas.

| Arquivo ou diretório | Responsabilidade |
| --- | --- |
| `Components/Pages/Operational/PurchaseOrder.razor` e code-behind | Lista, criação, retomada, navegação, filtros e revisão. |
| `Components/Pages/Operational/CoverageEditor.razor` e `PurchaseExplanation.razor` | Políticas, memória numérica, gráficos de consumo/projeção, conferência e decisão. |
| `Domain/Entities/PurchaseRequest.cs`, `Data/AppDbContext.cs` e `Migrations/` | Entidades, mapeamentos, chaves, migration e snapshot EF. |
| `Models/Purchasing/PurchaseAnalysis.cs` | Parâmetros, fontes conferidas, evidências e resultados. |
| `Services/Purchasing/PurchaseCalculator.cs` | Previsão, ensaio retrospectivo, variabilidade, validade, rupturas e embalagem. |
| `Services/Purchasing/PurchaseRequestService*.cs` | Leitura em lote, gravação, integridade do pedido e snapshots por item. |
| `Services/Interfaces/IPurchaseRequestService.cs` e `Program.cs` | Contrato do fluxo e injeção de dependência. |
| `tests/Fiora.Consumption.Tests/Purchase*Tests.cs` | Cálculos e fluxo persistido em PostgreSQL isolado. |

## Validação executada em 29/11/2026

- A solução compilou com `dotnet build --no-restore` sem erros ou avisos. A suíte completa com `dotnet test --no-build` e `CONSUMPTION_TEST_CONNECTION` passou em **110 testes**, sem falhas ou testes ignorados.
- Os testes de cálculo cobrem média zero, lacuna de importação, indisponibilidade retrospectiva, ruptura histórica informada, CV amostral, mínimo operacional, horizonte calculado, entrega parcial, OC vencida ou sem data, perda por validade, ruptura anterior à entrega, preço ausente e falta de fator. Um caso com média periódica fracionária verifica o arredondamento exato em embalagens.
- Os testes de persistência exercitam criação simultânea com o mesmo identificador, classificação depois de gerar uma etapa, retomada após alteração do diário, proteção contra gravação desatualizada, preservação de ajuste, atualização da projeção aprovada, valor parcial do pedido e conclusão das cinco etapas. O teste de migração da suíte também levou um banco com registros anteriores até a migration atual e verificou os dados preservados.
- No Chromium, com login e dados exclusivos de teste em PostgreSQL isolado, a navegação em 1366 × 768 percorreu criação, parâmetros, geração, detalhe do produto, gráficos, conferência de lote e OC, ajuste, saída, recarga da página e retomada pelo grid. O teste verificou o foco inicial no popup e seu retorno ao produto após Escape. Também gerou Escritório, recalculou Medicamentos e concluiu Materiais sem itens.
- A leitura final desse pedido no banco confirmou horizontes de **45, 30, 20, 15 e 10 dias**. Materiais usou 23 dias entre revisões mais 7 dias de reposição. Medicamentos conservou **96 UN líquidas, 100 UN sugeridas e 80 UN aprovadas**, com ajuste marcado para reconferência após o recálculo. Escritório permaneceu com demanda própria de 30 unidades e quantidade comprável pendente.
- A migration foi aplicada ao banco descartável de validação. A validação utilizou cenários de teste e não mediu o tempo de geração com o volume integral do almoxarifado.

## Aplicação no banco local

Em 29/11/2026, o EF Core aplicou `20261129202349_AddPurchaseRequests` ao banco `fiora` em `127.0.0.1:5432`. A conferência confirmou as cinco tabelas de compras e o histórico de migrations atualizado. As 21 tabelas de dados preexistentes mantiveram suas contagens de linhas. O backup anterior à aplicação está em `/home/luigi/.local/state/fiora/backups/fiora-before-purchase-requests-20261129T205610Z.dump`.
