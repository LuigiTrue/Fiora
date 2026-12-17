# Progresso da tarefa noturna

Prompt: [PROMPT_FIORA_NOITE.md](PROMPT_FIORA_NOITE.md). Decisões: [docs/decisoes-noite.md](docs/decisoes-noite.md). Branch: `claude/eloquent-goldberg-b4famq`.

## Fases

- [x] **Fase 0 — Diagnóstico.** [docs/diagnostico-noite.md](docs/diagnostico-noite.md). Nenhum relatório do Soul MV traz o código do mestre; seis serviços analíticos são só contrato; as quantidades por setor do R_SAI_SETOR_ESP_CONSO são descartadas.
- [x] **Fase 1 — Famílias Mestre/Filho (backend).** Tabela `item_family_links` (migration aditiva), vinculador sugerido (`FamilyMatching`), resolvedor único (`ProductFamilies`), rotas `GET /api/estoque/familias`, `POST …/vinculos` e `POST …/recusas` (CSRF + edição). Aplicado em ABC/XYZ, consumo, acurácia, painel de estoque, inventário executivo, criticidade e pedido de compras. Crítico passou a 15 dias (`StockRules`). 8 testes sintéticos com a família Midazolam 10 mg (3 filhos), incluindo integração PostgreSQL.
- [x] **Fase 2 — Formatação numérica (frontend).** Módulo único `frontend/src/lib/format.ts` (quantidade por unidade contável, média, dinheiro com 2 casas e compacto, dias inteiros com "> 1 ano", percentual com 1 casa). Formatadores locais de estoque, análise, acurácia, importação, pedidos/OCs, notas, captura, início e laboratório trocados pelo módulo.
- [ ] **Fase 3 — Novo dashboard de BI (Início).**
- [ ] **Fase 4 — Ficha do Produto.**
- [ ] **Fase 5 — Revisão final.**

## Linha de base (antes das mudanças)

- `dotnet build Fiora.sln`: sem erros. `dotnet test Fiora.sln`: 262 aprovados, 61 ignorados (PostgreSQL opt-in).
- Com PostgreSQL local e opt-in: 323 aprovados, 1 falha pré-existente (`StockPdfFlowTests.ExistingPdfFlowReturnsAfterStockIsCommitted`).
