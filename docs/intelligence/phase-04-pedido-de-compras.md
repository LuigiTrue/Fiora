# Pedido de compras: da sugestão à aprovação

Data: 13/12/2026. Escopo definido pelo usuário: expor e corrigir o fluxo existente até a aprovação interna, mantendo as cinco etapas (Medicamentos, Materiais, Higienização, Escritório e CME). O acompanhamento depois da aprovação (OC do MV, fornecedor, previsão, entregas parciais e emergenciais) fica para a próxima entrega.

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

1. **Pedidos de compras:** pedidos em revisão e aprovados, com etapas concluídas e valor.
2. **Novo pedido:** nome, data de referência (até hoje) e observações. Ao criar, o Fiora calcula as cinco etapas. O GUID do formulário torna a criação idempotente (duplo clique não duplica). Ao lado ficam a situação do espelho e do consumo.
3. **Revisão:**
   - Indicadores: valor previsto, produtos com compra, risco de ruptura e pendências.
   - Abas por etapa, com o número de pendências, mais **Sem etapa** quando houver produtos sem categoria.
   - Por etapa: parâmetros (prazo de reposição, segurança em dias ou %, defasagem do diário) com **Recalcular etapa**, busca e filtros (compra sugerida, risco de ruptura, criticidade Z, dados insuficientes, pendências, ajustados). A grade mostra consumo dos 3 meses anteriores, saldo e trânsito, necessidade em 30 dias e quantidade aprovada editável, com a sugerida e o valor.
   - **Conferir** abre o produto em cinco abas:
     - Cálculo: memória e pontos de atenção.
     - Projeção diária: com e sem o pedido.
     - Lotes.
     - Conferência: fator de embalagem, mínimo, OCs em trânsito, OCs conferidas e saldo conferido.
     - Decisão: quantidade com justificativa; zero exclui o produto.
   - **Salvar quantidades**, **Concluir etapa** e **Aprovar pedido completo** (com confirmação). As alterações não salvas entram na aprovação.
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
- **Não verificado:** tempo de geração com o volume real (cerca de 3.000 produtos ativos em cinco etapas). A geração não foi executada no banco real, porque gravaria um pedido.

## Próximos passos

1. **Medir a geração no banco local:** criar um pedido de teste pela tela e acompanhar o tempo. Se passar de alguns segundos, mover a geração para segundo plano.
2. **Depois da aprovação:** número da OC do MV por produto ou grupo, fornecedor, previsão, entregas parciais conciliadas com o R_RESUMO_ENTRADA, e pedido emergencial com motivo (lista fechada, incluindo "fechamento contábil" e "precaução logística"). As OCs registradas passam a alimentar o trânsito do próximo pedido, no lugar da digitação na conferência.
3. **Gravar a curva ABC:** registrar a classificação ABC por período, para que o pedido use uma curva estável em vez da calculada a cada geração.
