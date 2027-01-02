# Pedido de compras: da sugestão à aprovação

Data: 13/12/2026. Escopo definido pelo usuário: expor e corrigir o fluxo existente até a aprovação interna, com cinco etapas (Medicamentos, Materiais, Higienização, Escritório e CME). Em 15/12/2026 a etapa CME saiu: ver [Quem pede cada produto](#quem-pede-cada-produto-15122026). O acompanhamento depois da aprovação (OC do MV, fornecedor, previsão, entregas parciais e emergenciais) fica para a próxima entrega.

> **Desde 28/12/2026 o pedido é separado pelo Tipo do cadastro**, e não pelas etapas fixas descritas abaixo: ver [Separação por tipo](#separação-por-tipo-28122026).

Atualização de 21/12/2026: o registro de OCs saiu do sistema. Onde este documento fala em OC em trânsito, valem as SCs abertas com data prevista ([acompanhamento de entregas](../acompanhamento-entregas.md)).

## Ponto de partida

O backend do pedido já existia, com testes. Ele cobria criação, cálculo por etapa, memória do cálculo, conferência, ajuste justificado, revisão em grade e aprovação (`Services/Purchasing`; regras de cálculo em [historico/pedido-de-compras.md](../historico/pedido-de-compras.md)). Faltavam a API e a tela: a página de compras informava que não havia serviço.

## O que foi entregue

| Parte | Arquivos |
| --- | --- |
| API `api/compras/pedidos` | `backend/Api/PurchasingController.cs` |
| Correções do cálculo | `PurchaseCalculator.cs`, `PurchaseRequestService.Generation.cs`, `PurchaseRequestService.cs`, `AbcXyz.cs` (`ClassesAsync`) |
| Tela | `frontend/src/features/purchasing/PurchasingPage.tsx`, `OrderReview.tsx`, `ItemReview.tsx`, `api/purchasing.ts` |
| Testes | `tests/Fiora.Consumption.Tests/PurchaseCoverageTests.cs` |

Não houve migration: as tabelas `purchase_*` já existiam.

## Correções de regra

| Antes | Agora | Motivo |
| --- | --- | --- |
| Dia sem registro do item contava como lacuna. Itens intermitentes não completavam nenhuma janela, e a média caía para "dias registrados", o que superestimava a demanda (30 unidades num dia do mês viravam 30 por dia) | Dia coberto por uma importação do diário sem registro do item vale **zero**. Dia sem importação continua como lacuna | Achado da Fase 1: o relatório omite produtos sem movimento |
| Produto ausente do espelho ficava "sem saldo" e sem sugestão, justamente quando a ruptura já aconteceu | Com espelho importado, produto ausente tem **saldo zero** | O espelho só lista lotes com saldo |
| A curva ABC vinha só de `abc_classification_results`, tabela vazia | Sem resultado registrado, usa a curva calculada (S10) nas até 12 competências completas anteriores à referência. A memória registra "Curva calculada de MM/AAAA a MM/AAAA" | Integração com S10 |
| "Dados insuficientes" acendia com qualquer alerta. Embalagem, OCs ou prazo pendentes marcavam todos os itens e impediam concluir a etapa | Passa a valer só quando falta base de consumo ou de saldo. Os demais alertas aparecem em **Pontos de atenção** | Tornar a conclusão por etapa viável |
| Alerta para confirmar, item a item, que o diário não contém transferências | Removido | Resposta de 13/12: o R_CONS_DIARIO não inclui transferências. Unidades divergentes aparecem na Situação dos dados |
| Grade marcava como parcial um mês importado inteiro em que o item teve poucos dias de saída | Mês parcial é o mês com importação incompleta | Mesma regra do zero |

A memória de cada produto guarda apenas os dias registrados; os zeros são reconstruídos pela cobertura das importações. Assim o pedido não armazena centenas de zeros por produto.

## Fluxo na tela

O fluxo mudou em 02/01/2027. Ver [Sugestões e vínculo de SC](#sugestões-e-vínculo-de-sc-02012027).

1. **Pedidos de compras:** pedidos em revisão e aprovados, com etapas concluídas e valor.
2. **Novo pedido:** nome, data de referência (até hoje) e observações. Ao criar, o Fiora calcula as quatro etapas. O GUID do formulário torna a criação idempotente (duplo clique não duplica). Ao lado ficam a situação do espelho e do consumo.
3. **Revisão:**
   - Indicadores: valor previsto, produtos com compra, risco de ruptura e pendências.
   - Abas por etapa, com o número de pendências, mais **Sem etapa** quando houver produtos sem categoria e **Pedido dos setores**, sempre visível, com os produtos marcados como pedido pelo setor em Configurações → Estoques. Em **Sem etapa**, o destino é uma etapa. A aba aberta fica no endereço (`?pedido={id}&aba=`).
   - Por etapa: parâmetros (prazo de reposição, segurança em dias ou %, defasagem do diário) com **Recalcular etapa**, busca e filtros (compra sugerida, risco de ruptura, criticidade Z, dados insuficientes, pendências, ajustados). A grade mostra consumo dos 3 meses anteriores, saldo e trânsito, necessidade em 30 dias e quantidade aprovada editável, com a sugerida e o valor.
   - **Conferir** abre o produto em seis abas:
     - Cálculo: memória e pontos de atenção.
     - Projeção diária: com e sem o pedido.
     - Lotes.
     - Conferência: fator de embalagem, mínimo, OCs em trânsito, OCs conferidas e saldo conferido.
     - Decisão: quantidade com justificativa; zero exclui o produto.
     - Etapa: troca a etapa do produto, que é calculado de novo na etapa nova. Quem pede pelo setor se marca em Configurações → Estoques.
   - Quantidades gravadas sozinhas (2 s depois de digitar e ao sair da tela; **Salvar agora** antecipa), **Concluir etapa** e **Aprovar pedido completo** (com confirmação). As alterações ainda não gravadas entram na aprovação. Detalhes em [O que foi digitado no pedido não se perde](phase-05-planejamento-compras.md#o-que-foi-digitado-no-pedido-não-se-perde-17122026).
4. Pedido aprovado fica somente para consulta. O comprador usa as quantidades aprovadas na solicitação do SOULMV.

Toda alteração usa a versão do pedido. Se outra sessão salvou antes, a API responde 409 e a tela oferece **Recarregar pedido**.

## Permissões

- Leitura: as quatro roles.
- Criação e edição: Administração, Farmácia e Almoxarifado (`EditOperations`).

## Verificação

- **Testes:** suíte completa no PostgreSQL descartável, com 242 aprovados. As 7 falhas são as mesmas anteriores a esta entrega: 6 de `ApiSessionTests`, pelo runtime .NET 10 desta máquina, e `StockPdfFlowTests`, pela ordem dos testes.
  - Os testes de compras que já existiam continuaram passando sem alteração.
  - Testes novos: dia importado sem registro conta zero, produto ausente do espelho tem saldo zero, ABC calculada, mês completo na grade e alertas de processo não marcam dados insuficientes.
- **Frontend:** `typecheck`, `lint` e `build` sem erros novos. Em `test:visual`, só falham as mesmas 4 capturas do Dashboard; as baselines não foram atualizadas.
- **Navegador:** Playwright com API simulada e dados 100% sintéticos, em 390, 1366, 1440 e 1920 px. Fluxos testados:
  - lista, lista vazia e criação com estado "gerando";
  - edição de quantidade e salvamento;
  - diálogo de conferência com OC;
  - aba Sem etapa e parâmetros da etapa;
  - aprovação com confirmação, depois da qual a tela fica só leitura;
  - perfil só de consulta e conflito 409.

  Nenhum erro no console. Corrigido após a inspeção: coluna Ação fora da área visível a 1366 px, título duplicado como h1 e bordas duplicadas no cálculo.
- **Não verificado:** tempo de geração com o volume real (cerca de 3.000 produtos ativos em quatro etapas). A geração não foi executada no banco real, porque gravaria um pedido.

## Quem pede cada produto (15/12/2026)

> Substituído em 17/12/2026: quem pede pelo setor agora se marca por produto em Configurações → Estoques, e a aba Quem pede saiu. Ver [Pedido dos setores pela configuração](phase-05-planejamento-compras.md#pedido-dos-setores-pela-configuração-17122026). O texto abaixo descreve a regra de 15/12.

Primeira entrega do plano da [Fase 5](phase-05-planejamento-compras.md) (P0 e o filtro de saldo de P3).

- **Quatro etapas.** Pedidos novos têm Medicamentos (0), Materiais (1), Higienização (2) e Escritório (3). Pedidos antigos mantêm a etapa CME (4) e continuam funcionando até serem aprovados.
- **Pedidos dos setores.** Nutrição (−2), CME (−3) e Hemodiálise (−4) fazem o próprio pedido. Os produtos desses setores ficam no pedido, sem cálculo, sem sugestão e fora das pendências. Não impedem concluir etapas nem aprovar o pedido. O código −1 continua sendo "sem etapa".
- **Sugestão inicial pelo tipo do item.** Nutrição clínica e fórmulas vai para Nutrição; esterilização e controle de processo, para CME; os três tipos de hemodiálise, para Hemodiálise (antes iam para Materiais). Quem já tinha escolhido a etapa CME passa para o setor CME. Uma escolha manual prevalece sobre o tipo.
- **Mover.** Na aba **Pedidos dos setores**, o produto volta para uma etapa e é calculado na hora. No diálogo **Conferir**, a aba **Quem pede** envia um produto da etapa ao setor: o cálculo e a memória da conferência deste pedido são descartados e a etapa volta a ficar aberta. A escolha vale para os próximos pedidos (`PurchaseProduct.Section`). Para trocar de etapa, o produto passa antes por um setor, como já era a regra.
- **Saldo dos oito estoques.** A geração considera elegíveis só os lotes de 996, 997, 998, 999, 1059, 1103, 1765 e 1458 (padrão de `PurchaseScope`). O papel de cada estoque pode ser mudado em Configurações → Estoques (P2 da [Fase 5](phase-05-planejamento-compras.md#p2-estoques-do-pedido-15122026)); estoque sem papel fica pendente e fora do saldo, e o pedido avisa. Lotes de outros estoques aparecem na aba Lotes, mas não entram no saldo.
- **Proteção pelo nível de serviço (P4 e P5).** A memória mostra o padrão de demanda e a proteção estatística de cada produto. Em Parâmetros da etapa, **Proteção** troca a segurança manual (padrão) pelo nível de serviço do item; com ele, a segurança manual vale só para produto sem histórico. A grade marca o maior mês dos 3 anteriores. Detalhes e simulação na [Fase 5](phase-05-planejamento-compras.md#p4-e-p5-padrão-de-demanda-e-nível-de-serviço-15122026).
- **Carrinhos, maletas e kits (P3b).** A troca dos lotes que vencem nesses estoques no horizonte soma à necessidade, e a composição confirmada de cada tipo vira o mínimo do estoque central: alvo = demanda + troca + máx(reserva, mínimo operacional, recomposição). A memória mostra `kits` (troca, recomposição, tipos e lotes).
- **Contrato.** `OrderDto` ganhou `sectors` e `sectorItems`; `OrderSummaryDto`, `stages` (total de etapas do pedido). `POST /itens/{itemId}/etapa` aceita os códigos dos setores. `POST /etapas/{s}` só aceita etapas do próprio pedido.
- **Sugestão pelo estoque.** Produto sem escolha manual, com saldo só em estoque de setor (1137, 1055, 2390) e nenhum nos 8 estoques, vai para o setor quando o tipo concorda. Quando o tipo indica outra etapa, ele fica em **Sem etapa** com a sugestão, até alguém confirmar (`PendingItemDto.suggestedSection` e `suggestion`). Os 6 produtos compartilhados que ficam com os setores precisam ser enviados ao setor na aba **Quem pede**.
- **Conferência de transferências (P1b).** O pedido novo exige a hora em que as transferências em aberto foram conferidas no Soul MV. O responsável é quem cria o pedido. O cabeçalho mostra a conferência, e um aviso aparece quando o espelho em uso foi importado antes dela (`transfersCheckedAt`, `transfersCheckedBy`, `mirrorImportedAt`, `mirrorBeforeTransfers`). Migration `RecordTransferCheckOnPurchaseRequests`: duas colunas anuláveis em `purchase_requests`; pedidos antigos ficam sem conferência e sem aviso.
- **Lotes.** A aba Lotes do diálogo Conferir mostra o uso de cada lote no pedido: no saldo, vencido ou fora dos estoques do pedido.

Testes: `PurchaseSectorScopeTests` (códigos, tipos, escolha antiga de CME, setores fora da sugestão, mover etapa → setor → etapa, escolha nos pedidos seguintes, sugestão pelo estoque com confirmação), `PurchaseStockScopeTests` (estoque fora dos oito não entra no saldo; conferência de transferências e aviso), `PurchaseCalculatorTests` (lote sem controle não vence) e `StockMirrorCsvTests` (espelho em CSV).

## Separação por tipo (28/12/2026)

Decisão do usuário: a maneira antiga de definir os grupos saiu do projeto, e o pedido segue o **Tipo** do cadastro (Configurações → Classificação).

- **Uma etapa por tipo em uso.** `purchase_stages.Section` é o id de `product_types`, e `Name` guarda o nome do tipo quando a etapa foi calculada: renomear o tipo depois não reescreve um pedido aprovado. Vale o tipo em vigor, gravado ou sugerido ([regra](../reposicao.md#tipos-de-produto)); na família, o do produto com a melhor fonte.
- **Higienização e Escritório** só voltam a ser separações se a equipe criar esses tipos e gravar os produtos neles. Sem isso, esses produtos são Material.
- **Sem tipo (−1).** Produto sem tipo gravado nem sugerido fica fora do cálculo até alguém escolher. A escolha, na aba **Sem tipo** ou em **Conferir → Tipo**, grava no cadastro do produto e por isso exige também a permissão de alterar produtos.
- **Pedido pelo setor (−5).** Não mudou: vem da marcação em Configurações → Estoques e prevalece sobre o tipo.
- **Mudanças depois da criação.** Trocar o tipo no cadastro aparece no aviso do pedido, junto das mudanças de estoque. Ao aplicar, o produto leva a quantidade ajustada, que pede conferência; a etapa nova herda os parâmetros da etapa de onde vem a maior parte dos produtos; a etapa vazia sai.
- **Pedidos anteriores.** As etapas da época ficam como estavam, com o nome gravado e `Section` somada de 1.000.000 (`Sections.FormerStage`), longe dos ids de tipo. Num pedido em revisão, o aviso oferece passar para os tipos. As escolhas manuais de etapa de 0 a 3 (`purchase_products.Section`) foram limpas. As de setor continuam, porque ainda dizem quem pede.
- **Migration `SeparatePurchasesByProductType`.** Remove `items."ItemType"` sem gravar nenhum tipo: um tipo gravado conta como confirmado e libera o produto para quem vê aquele tipo ([acesso](../acesso.md)). A volta (`Down`) recria a coluna com "uso não confirmado", porque a categoria de cada produto se perde.
- **Transferências.** A sugestão de levar material de esterilização para a CME só pela categoria antiga saiu. Continuam o consumo concentrado e, pela espécie do Soul MV, hemodiálise e dieta enteral.

Testes: `PurchaseSectorScopeTests`, `PurchaseRequestFlowTests`, `ProductTypeMigrationTests` e, na tela, "Pedido de compras separado por tipo" em `visual.spec.mjs`.

## Sugestões e vínculo de SC (02/01/2027)

O pedido do Fiora é uma **sugestão**. Quem aprova é a gestora, no Soul MV, e a prova da aprovação é a SC.

- **Aba Sugestões.** Junta os antigos "Em revisão" e "Aprovados". A situação vem dos produtos com quantidade maior que zero: todos numa SC vinculada, **Aprovado**; faltando produto há mais de 2 dias da criação, **Produtos pendentes de aprovação**; até 2 dias, **Aguardando vínculo de SC**.
- **Vincular SC.** Fica ao lado de **Recalcular pedido** e lê o PDF da SC como na aba de SCs. Uma sugestão aceita várias SCs e o vínculo continua possível com a revisão concluída. O produto é comparado pelo código sem zeros à esquerda, com a família; a quantidade não entra na comparação. Tabela `purchase_request_solicitations`, migration `RecordInvoiceEntries`.
- **Apagar.** Quem cria e ajusta pedidos pode apagar qualquer sugestão. SCs e entregas não mudam, e a sugestão nunca entrou no acompanhamento.
- **Concluir revisão** é o antigo **Aprovar pedido completo**: trava as quantidades, sem dizer que a compra foi aprovada.
- **Quantidade sugerida arredondada.** A coluna Aprovada já vem com o valor inteiro (uma casa quando é menor que 1), sem o texto abaixo do campo.
- **Detalhes do produto.** A linha abre um diálogo com consumo, saldo por estoque, entradas e SCs em aberto, e as setas passam pelos produtos da grade. O antigo **Conferir** virou **Cálculo e conferência**, dentro dele.
- O filtro geral de tipo e espécie saiu desta tela. Ficam os da grade, com **Confirmados na SC** e **Pendentes de SC**.

## Próximos passos

1. **Medir a geração no banco local:** criar um pedido de teste pela tela e acompanhar o tempo. Se passar de alguns segundos, mover a geração para segundo plano.
2. **Depois da aprovação:** feito na Fase 5, P7 (15/12/2026): OC por produto, fornecedor, promessa, entregas parciais conciliadas com o R_RESUMO_ENTRADA, compra emergencial com motivo e trânsito automático no pedido seguinte. Ver [P7](phase-05-planejamento-compras.md#p7-ocs-e-prazo-real-15122026).
3. **Gravar a curva ABC:** registrar a classificação ABC por período, para que o pedido use uma curva estável em vez da calculada a cada geração.
