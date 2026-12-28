# Fase 2: base de dados confiável e S9 (situação dos dados)

Data: 13/12/2026. Escopo autorizado: etapas 0 e 1 do plano da [Fase 1](phase-01-data-audit.md#5-ordem-recomendada-de-implementação), até o S9.

## O que foi entregue

| Etapa | Entrega | Arquivos |
| --- | --- | --- |
| 0 | Fotografia diária do espelho por lote (histórico de saldo) | `Domain/Entities/StockSnapshot.cs`, `Services/Import/InventoryPositionCapture.cs`, migration `CaptureDailyStockSnapshots` |
| 1 | S9: atualidade das fontes e verificações de qualidade | `Services/Intelligence/DataHealth.cs`, `Api/IntelligenceController.cs` |
| 1 | Aba **Situação dos dados** em Atualização de dados (aba padrão) | `frontend/src/features/imports/DataHealthPanel.tsx`, `frontend/src/api/intelligence.ts` |

**Fora deste escopo, conforme o plano:**
- Importadores de consumo por estoque, de transferências e de Produtos Confirmados (etapa 2 em diante).
- O R_CONSUMO_ALFABETICA e o relatório de transferências ainda não aparecem como fontes no S9. Entram junto com os importadores.

## Fotografia diária do espelho

- **Tabela:** `stock_snapshots`. Chave: dia (data de Brasília) × estoque × item × lote. Campos: validade, quantidade, unidade cadastrada e instante da captura.
- **Quando grava:** na mesma transação da importação do espelho, pelo PDF ou pelo JSON legado, logo após a posição mensal (`inventory_positions`). Reimportar no mesmo dia substitui o dia. Dias anteriores nunca são alterados.
- **Validade:** convertida como nas demais consultas de estoque (`DateOnly.FromDateTime` do valor UTC).
- **Migration:** cria a tabela e copia a posição vigente como primeiro dia do histórico, na data de Brasília da última atualização de saldo.
- **Finalidade:** viabilizar S11 (demanda reprimida), S12 (validade) e a evolução da cobertura. Com importação diária, o histórico útil começa a existir em 8 a 12 semanas.

## S9: regras

### Fontes

| Fonte | Base | Rotina | Regra de situação |
| --- | --- | --- | --- |
| Consumo diário | Maior `RecordedThrough` em `consumption_imports` | Diária | Em dia se cobre hoje; Atenção com 1 dia de atraso; Atrasado a partir de 2 |
| Espelho de estoque | Maior dia em `stock_snapshots`. Sem histórico, usa a última atualização de `stock_balances` e avisa | Diária | Igual ao consumo |
| Entradas | Data de Brasília da última importação em `stock_entry_imports` | Diária | Igual ao consumo |
| Preços | Maior competência em `financial_imports` | Mensal | Em dia com o mês anterior importado. Até o dia 10, a falta do mês anterior é Atenção; depois, Atrasado |

A situação "Sem dados" indica que a fonte nunca foi importada. Os limites estão em constantes de `DataHealthService` e têm testes de regra.

### Verificações de qualidade

| Chave | Verificação | Severidade | Regra |
| --- | --- | --- | --- |
| `preco-ausente` | Consumo sem preço no último mês fechado | Média | Itens com consumo positivo no mês completo mais recente e sem preço não nulo em `monthly_item_prices` |
| `unidade-consumo` | Unidade do consumo diferente do cadastro | Alta | Últimos 3 meses. A comparação ignora caixa e espaços, porque o PDF quebra palavras ("COMPRIMI DO") |
| `unidade-entrada` | Unidade das entradas diferente do cadastro | Média | Entradas dos últimos 90 dias, com a mesma normalização |
| `validade-implausivel` | Lote com validade implausível | Alta | Ano anterior a 2000 ou validade a mais de 20 anos de hoje |
| `lote-vencido` | Lote vencido com saldo | Alta | Saldo positivo e validade anterior a hoje (exclui as validades implausíveis) |
| `saldo-negativo` | Lote com saldo negativo | Alta | Quantidade menor que zero |
| `tipo-pendente` | Produto ativo com tipo a confirmar | Média | Item ativo sem tipo gravado, com sugestão só pelo nome ou sem sugestão (desde 28/12/2026; antes, `categoria-pendente`, pela categoria antiga) |

Cada verificação devolve a contagem total, o impacto e até 10 exemplos (código, nome, ocorrência). A leitura usa uma transação `RepeatableRead` para que todas as contagens descrevam o mesmo estado do banco.

### Decisões

- **Serviço novo em vez do contrato antigo.** `IConsumptionDataQualityService` foi mantido sem alteração. Seu contrato trata a ausência de um item num mês como lacuna, e a Fase 1 mostrou que essa ausência significa "sem movimento reportado". O destino desse contrato fica para a revisão dos serviços órfãos.
- **A interface mostra, não corrige.** As correções (conversões, categorias, baixas) continuam nas telas e no MV. A aba é o checklist diário do analista.

## Verificação executada

- `dotnet build Fiora.sln`: sem erros. O único aviso já existia (`ExecutiveInventory.cs:54`).
- **Suíte padrão:** 178 aprovados e 49 ignorados (PostgreSQL opt-in). As 6 falhas em `ApiSessionTests` ("PipeWriter does not implement UnflushedBytes") vêm do ambiente: esta máquina só tem o runtime .NET 10, e os testes .NET 8 rodaram com `DOTNET_ROLL_FORWARD=Major`. Nenhuma delas toca o código novo.
- **Suíte com PostgreSQL:** rodou numa instância **temporária e descartável** criada no scratchpad, nunca no banco da aplicação. Os 13 testes de `DataHealthRuleTests` e `DataHealthTests` passaram, incluindo a fotografia diária com reimportação no mesmo dia. `StockPdfFlowTests.ExistingPdfFlowReturnsAfterStockIsCommitted` passa isolado e falha na classe: `ClearAsync` não limpa `locations`, e outro teste cria um segundo estoque. O problema é anterior a esta fase.
- **Frontend:** `typecheck` e `build` sem erros. O `lint` tem apenas um aviso, que já existia. `test:visual`: 4 aprovados. As 4 falhas são do Dashboard (cerca de 40% dos pixels, no banner e nos indicadores), tela não alterada e com mudanças locais anteriores. As baselines não foram atualizadas.
- **Navegador:** Playwright com API interceptada e dados 100% sintéticos, em 390 × 844, 1366 × 768 e 1920 × 1080. Foram exercitados carregamento (Skeleton), erro com "Tentar novamente", conteúdo, expansão por teclado (Enter) e navegação entre abas. Nenhum erro no console. Ajustes feitos após a inspeção: datas e rotina sem quebra de linha e indicador de expansão nas verificações. Tamanhos de 1440 × 900 e quebras intermediárias não foram capturados.
- **Migration:** gerada e compilada, **não aplicada** ao banco local (`AGENTS.md`). Para aplicar, rode em `backend/`:

```sh
dotnet ef database update CaptureDailyStockSnapshots --context AppDbContext
```

Esta máquina só tem o runtime .NET 10. Se o comando acusar falta do runtime 8, prefixe com `DOTNET_ROLL_FORWARD=Major`.
