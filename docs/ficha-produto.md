# Ficha do produto

A ficha (`/Estoque/Produto/:codigo`) reúne numa tela o que hoje fica espalhado entre itens, análise, pedidos e notas: estoque por local e lote, consumo, projeção de 3 meses, compras, alertas e a família Mestre/Filho. Ela não aparece no menu. Abre pelo nome de qualquer produto nas tabelas do sistema (componente `ItemName`) e pela busca no topo da própria tela. Aberta a partir de [Itens em estoque](itens-em-estoque.md), guarda os filtros da lista em `?voltar=`. A aba aberta fica no endereço (`?aba=`; o Resumo fica sem parâmetro), e o caminho no topo volta à tela de onde a pessoa veio. Sem código (`/Estoque/Produto`), a tela mostra só a busca.

Todo o cálculo é do servidor: `GET /api/estoque/produtos/{codigo}` (`ProductSheetService`) usa as mesmas regras do [dashboard de BI](dashboard-bi.md) (`HomeDashboardService.Evaluate` e `Simulate`). O frontend só apresenta, filtra a exibição e escreve as frases dos alertas a partir dos campos estruturados.

## Família

- O código de um filho abre a ficha do **mestre**, com a família somada, e devolve o código aberto em `highlight`. A tela avisa ("Você abriu … filho deste mestre") e destaca a linha na aba Família, com o rótulo "Código aberto" (não só cor).
- Os números do topo, a projeção e as compras somam a família inteira. Lote, validade e reposição continuam no código de cada produto; as tabelas de lotes, pedidos e entradas mostram o código do membro quando a família tem filhos.
- As regras do cadastro (estoque padrão, mínimo, máximo, embalagem, conversão do espelho e tipo no pedido) são as do mestre.
- Quem edita (**Itens em estoque: Vincular famílias**; `editable` na resposta) confirma ou recusa sugestões do vinculador, desfaz vínculos (com confirmação) e vincula manualmente pela busca. As rotas são as da [Fase 1](api.md) (`POST /api/estoque/familias/vinculos` e `.../recusas`); o servidor recusa cadeia, unidade diferente e produto já vinculado a outro mestre (409 com a mensagem em português, mostrada na tela). Depois de cada mudança a ficha recarrega sem piscar o Skeleton.

## Conteúdo

| Área | O que mostra | Regra |
| --- | --- | --- |
| Cabeçalho | Nome do mestre, código, unidade, tipo, ABC/XYZ, estado com ícone e texto, família e sugestões, atualidade do espelho e do consumo. **Configurar** (só para quem edita) abre Configurações no mestre, com a volta para a ficha | Estado (`status`): urgente abaixo de 7 dias, crítico abaixo de 15, excesso acima de 90, regular entre eles; uso esporádico abaixo de 15 dias é **Sob demanda**, a não ser que não possa faltar ([regra](dashboard-bi.md#produtos-com-estoque-crítico)); "sem consumo", "sem estoque e sem consumo" e "unidade divergente" quando não há cobertura comparável |
| Números | Estoque total e utilizável, consumo médio por dia, cobertura, ruptura prevista, valor em estoque, último preço de compra | Total soma os lotes válidos de todos os locais; utilizável, os estoques do pedido de compras (só referência). Cobertura = total ÷ a média mostrada, a maior entre 30 e 90 dias (`rate`); em produto zerado, a dos 90 dias até a última saída (`averageThrough`). A ruptura e a projeção também partem do total e contam as SCs no prazo; sem uso recorrente, não há data. Último preço: entrada com nota mais recente na unidade do cadastro; em produto de mL, também a nota por embalagem com volume conhecido ("FR 500ML"), mostrada como veio. Valor em estoque: último preço já convertido para a unidade do cadastro (`PackagePricing`) |
| Regras do cadastro | Estoque padrão, tipo no pedido, mínimo (e o estoque do mínimo), máximo, embalagem, conversão do espelho, volume, abastecimento direto no 997 | Valor ausente aparece como "não definido" |
| Resumo | Alertas por gravidade e a projeção de 90 dias | Projeção: saldo no fim de cada dia, FEFO, pedidos no prazo na data prevista, consumo pela maior média entre 30 e 90 dias; nível de 15 dias = consumo × 15. Chegadas, vencimentos e o dia da ruptura vêm em `events` |
| Consumo | 12 meses em colunas com média e tendência, 60 dias recentes, consumo por setor | Mês sem relatório importado é "sem registro" (nulo), diferente de zero. Tendência por mínimos quadrados com 6 ou mais meses fechados; estável entre −3% e +3% ao mês |
| Estoque e lotes | Saldo válido e vencido por local (e se entra na cobertura); lotes por validade | "Vence em breve" até 90 dias; "pode vencer antes do uso" pela projeção de validade da Visão geral: consumo da família, lotes de todos os membros gastos por validade |
| Compras | Preço médio de 12 meses, último, anterior e variação; SCs em aberto (vencidas primeiro) e histórico de SCs; pedidos aprovados sem SC (60 dias) e em elaboração; as 10 últimas entradas com nota (24 meses) | Média ponderada pela quantidade, só nas notas na unidade do cadastro; em produto de mL, a nota por embalagem entra convertida para mL pelo volume. Nota em outra unidade sem conversão aparece com "por CX" e fica fora da média |
| Família | Membros com estoque, utilizável, consumo, participação e último preço; sugestões; vínculo manual | Participação pelo consumo de 90 dias do diário ou dos 6 meses fechados |

### Alertas

O servidor devolve `kind`, `level` e os campos usados por cada tipo; a frase fica no cliente (`features/product/Alerts.tsx`), sem humor em estoque, validade, dinheiro e dado divergente.

| Tipo | Nível | Quando |
| --- | --- | --- |
| Cobertura | Crítico | Uso recorrente com cobertura abaixo de 15 dias (com a data de ruptura, se houver) |
| Essencial | Crítico | Uso esporádico que não pode faltar, zerado ou abaixo do mínimo (com o mínimo e o estoque dele) |
| SobDemanda | Dado | Uso esporádico com cobertura abaixo de 15 dias: por que não conta como crítico |
| Ruptura | Atenção | Fora dos críticos, mas a projeção acaba em até 90 dias |
| EntregaVencida | Atenção | Pedido com entrega prevista já passada e saldo a receber (fora da projeção) |
| UnidadeConsumo | Atenção | Relatório de consumo em unidade diferente do cadastro: cobertura e projeção ficam de fora |
| Transferencia | Atenção | Saldo fora do estoque indicado pela regra de transferência do Início |
| BaixoGiro | Atenção | Cobertura acima de 180 dias ou sem consumo em 180 dias |
| Validade | Atenção | Lotes que podem vencer antes do uso |
| LoteVencido | Atenção | Lote vencido ainda no saldo |
| SaldoNegativo | Atenção | Lote com saldo negativo no espelho |
| ValidadeImplausivel | Dado | Validade antes de 2000 ou a mais de 20 anos |
| UnidadeEntrada | Dado | Entrada com nota em outra unidade nos últimos 90 dias (nota por embalagem com volume conhecido em produto de mL não conta) |
| PrecoAusente | Dado | Consumo no último mês fechado sem preço do relatório financeiro |
| ValorParcial | Dado | Há lote sem preço: o valor em estoque está incompleto |
| TipoPendente | Dado | Tipo sugerido pelo nome, ou sem sugestão: falta confirmar no cadastro |
| MediaMensal | Dado | Menos de 30 dias de consumo diário em 90: a média usa as 3 últimas competências fechadas |
| Sugestoes | Dado | O vinculador tem sugestões para a família |

## Busca

`GET /api/estoque/produtos?busca=` devolve até 12 produtos: código exato, código que começa ou contém os dígitos (zeros à esquerda opcionais), ou nome em que cada palavra digitada começa uma palavra (sem acento; "dipi sod" acha "DIPIRONA SÓDICA"). Ativos primeiro e mestres antes dos filhos; o filho traz o código e o nome do mestre. Na tela: setas escolhem, Enter abre, Escape fecha a lista e depois limpa o campo; um código completo com Enter abre direto.

## Estados

Skeleton com a estrutura da ficha (busca, cabeçalho, seis números, regras, abas e um bloco); "Produto não encontrado" para código inexistente (404), com dica sobre zeros à esquerda; erro de rede com "Tentar de novo"; falha ao recarregar mantém a última leitura com aviso; usuário sem **Itens em estoque** vai para `/acesso-negado`; cada bloco tem estado vazio próprio. As tabelas viram cartões abaixo de 640 px. Os gráficos (`ColumnChart` e a projeção) têm tooltip pelo ponteiro e pelas setas do teclado e a tabela de valores recolhível.

## Testes

- `tests/Fiora.Consumption.Tests/ProductSheetTests.cs`: família Midazolam sintética (mestre e três filhos) com cobertura, estado, participação, locais, lotes, meses sem relatório, dias sem registro, tendência, projeção, preços, alertas e busca; e um teste de integração PostgreSQL (opt-in) que abre a ficha pelo código do filho.
- `frontend/tests/visual.spec.mjs` ("Ficha do produto: link, busca, filho e abas"), com a ficha sintética de `frontend/tests/fixtures.mjs`.
