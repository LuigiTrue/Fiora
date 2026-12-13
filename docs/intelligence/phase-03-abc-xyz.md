# Etapa S10: curva ABC e criticidade XYZ

Data: 13/12/2026. Escopo escolhido pelo usuário: a etapa da [Fase 1](phase-01-data-audit.md) que usa apenas os dados já existentes, enquanto as amostras dos relatórios por estoque e de transferências não chegam.

## O que foi entregue

| Parte | Arquivos |
| --- | --- |
| Serviço `AbcXyzService` | `backend/Services/Intelligence/AbcXyz.cs` |
| Endpoints | `backend/Api/IntelligenceController.cs` (`GET abc-xyz`, `GET criticidade/{id}/historico`, `POST criticidade/{id}`) |
| Abas **Curva ABC** e **Criticidade XYZ** em Análise de estoque | `frontend/src/features/stock/AbcXyz.tsx`, `StockAnalysis.tsx` |
| Testes | `tests/Fiora.Consumption.Tests/AbcXyzTests.cs` |

Sem migration: a classificação é calculada na consulta, e a criticidade usa a tabela `item_criticality_changes`, que já existia.

## Decisão: regularidade não é criticidade

No Fiora, **XYZ é criticidade**: Z indica alta criticidade, como em pedido de compras. Essa classe é definida pela Farmácia. A variabilidade do consumo, que alguns métodos também chamam de "XYZ", aparece aqui com outro nome, **regularidade**, para não ser confundida com a decisão clínica. O sistema não sugere uma classe Z/Y/X: mostra ABC e regularidade como critérios de prioridade da fila.

## Regras

**Período.** Por padrão, até 12 competências completas, terminando na última completa (hoje, janeiro a outubro de 2026). Competências anteriores a janeiro de 2026 nunca entram (`AbcXyzService.Floor`). O mês corrente, ainda parcial, aparece marcado como "(parcial)" e só entra quando escolhido.

**Curva ABC.** Reaproveita o cálculo de `AbcConsumptionDashboard`, que já tinha testes: valor = quantidade × preço do próprio mês (financeiro; na falta dele, média das entradas com nota fiscal do mês). A classe A reúne os produtos que somam 80% do valor; a B, os 15% seguintes; a C, o restante. Competências sem preço ficam fora do valor e são contadas como "competências sem preço". Ausência de registro num mês importado não é contada como problema.

**Regularidade.** Coeficiente de variação amostral das quantidades mensais no período. Mês importado sem registro do item conta como zero; mês sem importação é ignorado.

| Regularidade | Regra |
| --- | --- |
| Regular | CV ≤ 0,5 |
| Variável | 0,5 < CV ≤ 1,0 |
| Irregular | CV > 1,0 |
| Dados insuficientes | Menos de 3 competências ou média não positiva |

No banco atual (janeiro a novembro de 2026), há 235 itens regulares, 237 variáveis e 770 irregulares. É o esperado para o consumo hospitalar, em que muitos itens têm saída esporádica.

**Criticidade.** A gravação passa por `XyzCriticalityService`, que já existia:
- Somente os perfis Farmácia e Administração podem gravar. A versão esperada impede sobrescrever a decisão de outro profissional (HTTP 409, com o botão "Recarregar dados").
- A justificativa é opcional e tem até 500 caracteres.
- "Sem criticidade" retira a classe e também fica no histórico.
- Itens inativos e códigos fora do cadastro não podem ser classificados.

## Tela

- **Curva ABC:** período (De e Até), busca e filtro por classe. Há um indicador por classe (quantidade, participação e valor), a barra de participação e uma tabela com posição, produto, classe, valor, participação e participação acumulada, regularidade e criticidade.
- **Criticidade XYZ:** matriz de classe ABC × criticidade e a fila de classificação. A fila mostra por padrão os itens sem criticidade, em ordem de curva ABC (A primeiro). O diálogo traz as quatro opções com a definição de cada uma, a justificativa e o histórico.
- Perfis sem permissão veem apenas o histórico.
- As duas abas compartilham a mesma consulta e o mesmo período. Uma decisão salva atualiza as duas sem recarregar.

## Verificação

- **Build:** sem erros. O aviso que restou já existia.
- **Testes:** suíte completa no PostgreSQL descartável: 239 aprovados. As 7 falhas são as mesmas da Fase 2 e anteriores a esta entrega: 6 de `ApiSessionTests`, pelo runtime .NET 10, e `StockPdfFlowTests`, pela ordem dos testes.
- **Frontend:** `typecheck`, `lint` e `build` sem erros novos. Em `test:visual`, as 4 falhas do Dashboard são as mesmas, em tela não alterada; as baselines não foram atualizadas.
- **Navegador:** Playwright com dados 100% sintéticos, em 390, 1366, 1440 e 1920 px, nos estados de carregamento, erro, vazio, perfil só de consulta, conflito 409, gravação, foco após salvar, setas entre as opções e Escape. Nenhum erro no console.
- **Correções feitas após a inspeção:**
  - nomes longos não quebravam e escondiam colunas;
  - "Sem classe" virou "Sem criticidade";
  - o foco agora vai para a fila quando a linha salva sai do filtro;
  - a barra ABC usava tokens inexistentes.

## Próximos passos

- **Registrar a classificação ABC** em `abc_classification_results`, que o pedido de compras já lê. Hoje a curva só é calculada na tela. Depende de definir quando fechar o período (por exemplo, mensal).
- **Classificação pela Farmácia:** a rotina começa pelos itens A, cerca de 175.
- **Importadores de consumo por estoque e de transferências:** aguardam as amostras dos relatórios.
