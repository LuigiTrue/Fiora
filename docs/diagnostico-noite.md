# Diagnóstico da tarefa noturna (Fase 0)

Data: 17/12/2026. Levantamento feito sobre o código da branch, sem alterar comportamento. Base para as fases de famílias Mestre/Filho, formatação, dashboard e Ficha do Produto ([prompt](../PROMPT_FIORA_NOITE.md)).

## Dashboard atual (Início)

`frontend/src/pages/HomePage.tsx` monta quatro quadros e a grade por item e local. Os números vêm de duas leituras:

| Quadro | Endpoint | Cálculo no servidor |
| --- | --- | --- |
| Consumo valorizado do mês e histórico de 12 meses | `GET /api/estoque/consumo` (`StockConsumptionQueryService.GetOverviewAsync`) | Soma de `monthly_consumptions.TotalQuantity × monthly_item_prices.UnitPurchasePrice` por competência. Produto sem preço fica fora da soma |
| Acuracidade mensal | `GET /api/estoque/indicadores` (`StockDashboard.Accuracy`) | Conferências físicas (`location_stock_checks`) em que contado = registrado, sobre o total de conferências do mês |
| Itens com estoque crítico | `StockDashboard.CurrentRows` | Linha por **item × estoque**. Cobertura = saldo de lotes válidos **só no estoque padrão** do item ÷ média dos registros de `daily_consumptions` dos **últimos 28 dias** (`Usable × Dias / Soma`). Crítico quando a cobertura é menor que `CriticalDays = 7`; excesso acima de `ExcessDays = 90`. Dias sem registro não entram no denominador |
| Grade por item e local (`IndicatorGrid`) | mesmo endpoint | As mesmas linhas, com filtro, ordenação e exportação (`exportGrid.ts`) |
| Giro e risco de validade (dados do mesmo DTO) | `StockDashboard.Turnover` e `StockExpiryRiskService.GetHorizonAsync` | Giro pela posição mensal (`inventory_positions`) e valor dos lotes que vencem em 90 dias sem consumo previsto |

Problemas para o uso diário: o crítico olha um único estoque por item (o padrão), a janela de 28 dias ignora os dias sem saída, a regra de 7 dias avisa tarde, nada considera as OCs em aberto e os quadros de consumo valorizado não indicam uma ação.

## Serviços que tocam estoque, consumo, projeção ou pedido

| Serviço | Situação | Precisa respeitar a família? |
| --- | --- | --- |
| `StockDashboard` | Ativo (Início, Análise e Pedidos leem `indicadores`) | Sim: crítico e ABC por mestre |
| `ExecutiveInventory` | Ativo (painel executivo por competência) | Sim: linhas e ABC por mestre |
| `AbcConsumptionDashboard` | Ativo; `AnalyzeAsync(db, …)` é o ponto único da curva ABC usado por `StockDashboard`, `ExecutiveInventory`, `AbcXyzService` e pelo pedido (`AbcXyzService.ClassesAsync`) | Sim, e corrigir aqui propaga a família para todos |
| `AbcXyz` (`AbcXyzService`, S10) | Ativo (Curva ABC, fila XYZ, padrão de demanda P4) | Sim: linhas por mestre e padrão semanal somado |
| `XyzCriticalityService` | Ativo (grava a criticidade por item) | Sim: a criticidade é do mestre |
| `StockConsumptionQueryService` | Ativo (aba Consumo) | Sim: linhas por mestre |
| `StockExpiryRiskService` | Ativo (Vencimentos) | Não para o lote: lote, validade e local são do filho. O resumo por produto usa o mestre |
| `StockTransferQueryService` | Ativo, mas a aba Transferências mostra "indisponível" | Sim: sugestões por mestre |
| `ReplenishmentService` | Ativo (Operacional 997/998/1059) | Reposição é física, por lote e local. Mantida por filho (decisão registrada) |
| `PurchaseRequestService(.Generation)` e `PurchaseCalculator` | Ativos (pedido de compras) | Sim: linha só do mestre, com consumo, lotes, OCs e kits somados dos filhos |
| `AccuracyService` (P8) | Ativo (aba Acurácia) | Sim: séries diárias por mestre |
| `KitService` (P3b) | Ativo (composição de carrinhos) | Composição é física (filho). Mantida |
| `ConsumptionAnalysisService`, `ConsumptionForecastService`, `InventoryAnalysisService`, `AbcClassificationService`, `PurchasePlanningService`, `ConsumptionDataQualityService` | **Somente contrato**: todos os métodos lançam `NotImplementedException` | Não há cálculo a adaptar. A projeção do dashboard não pode usar o `ConsumptionForecastService` |

## Como os relatórios do Soul MV identificam o produto

| Relatório | Leitor | Identificação |
| --- | --- | --- |
| R_CONS_DIARIO | `ConsumptionImportService` | Código Soul MV + descrição + unidade |
| R_SAI_SETOR_ESP_CONSO | `SectorConsumptionImportService` | `código - descrição` por linha, dentro de blocos SETOR e ESPÉCIE. **As quantidades por setor são lidas, mas só o preço é gravado** (`monthly_item_prices`) |
| R_RESUMO_ENTRADA | `StockEntryCsvReader` | Código + descrição, fornecedor e nota |
| R_CONF_LOTE (espelho) | `StockMirrorCsvReader` / `PdfParserService` | Código + descrição + unidade; o lote traz a coluna FABRICANTE |
| R_POS_EST | `StockPositionCsvReader` | Código + descrição, com espécie → classe → subclasse |

**Nenhum relatório traz o código do produto mestre.** A ligação Mestre/Filho só pode vir da descrição (o mestre termina com `(M)`) com confirmação humana. A Fase 1 usa um vinculador sugerido. As fixtures de teste não têm mestres: os testes usam dados sintéticos.

Outra lacuna para o dashboard: a regra de transferência pela concentração do consumo por setor precisa das quantidades por setor do R_SAI_SETOR_ESP_CONSO, que hoje são descartadas.

## Formatadores numéricos do frontend

| Arquivo | Formatador | Problema |
| --- | --- | --- |
| `features/stock/presentation.tsx` | `brl` (até 6 casas) e `qty` (até 3 casas), usados em ~100 pontos | Dinheiro com 6 casas e quantidades com 3 casas em unidade contável |
| `pages/HomePage.tsx` | `decimal` (1 casa) e data local | Local |
| `features/inventory-dashboard/HistoryPlot.tsx` | `decimal` (2 casas) | Local |
| `features/imports/ImportPanel.tsx` | `quantity` (3 casas) e preço com 6 casas | Local |
| `features/stock/AccuracyPanel.tsx` | percentual, dias e giro | Local |
| `features/purchasing/PurchaseOrders.tsx` | `decimal` | Local |
| `features/imports/DataHealthPanel.tsx` | `count` (inteiro) | Local, correto |
| `features/tracking/shared.tsx`, `TrackingPage.tsx`, `Analysis.tsx` | `money` e contagens | Notas fiscais: valores da nota, sempre 2 casas. Preservados |
| `features/capture/*` | valor total da NF-e | Valor fiscal da nota, 2 casas. Preservado |
| `components/effects/*`, `features/design-system/*` | Animações e laboratório | Fora do escopo |

## Testes e ambiente

- `dotnet build Fiora.sln`: sem erros (3 avisos antigos). `dotnet test Fiora.sln`: 262 aprovados e 61 ignorados (suíte PostgreSQL opt-in).
- Com PostgreSQL local descartável e o opt-in ligado só no terminal desta sessão: 323 aprovados e 1 falha que já existia (`StockPdfFlowTests.ExistingPdfFlowReturnsAfterStockIsCommitted`, "Sequence contains more than one element", estado compartilhado entre testes da mesma classe). A configuração padrão da suíte não mudou.
- O repositório `Fiora-Design` não existe neste ambiente: a referência de identidade é `docs/design/DESIGN_SYSTEM.md` e `docs/design/references/`.
