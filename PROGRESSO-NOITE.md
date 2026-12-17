# Progresso da tarefa noturna

Prompt: [PROMPT_FIORA_NOITE.md](PROMPT_FIORA_NOITE.md). Decisões: [docs/decisoes-noite.md](docs/decisoes-noite.md). Branch: `claude/eloquent-goldberg-b4famq`.

## Fases

- [x] **Fase 0 — Diagnóstico.** [docs/diagnostico-noite.md](docs/diagnostico-noite.md). Nenhum relatório do Soul MV traz o código do mestre; seis serviços analíticos são só contrato; as quantidades por setor do R_SAI_SETOR_ESP_CONSO são descartadas.
- [ ] **Fase 1 — Famílias Mestre/Filho (backend).**
- [ ] **Fase 2 — Formatação numérica (frontend).**
- [ ] **Fase 3 — Novo dashboard de BI (Início).**
- [ ] **Fase 4 — Ficha do Produto.**
- [ ] **Fase 5 — Revisão final.**

## Linha de base (antes das mudanças)

- `dotnet build Fiora.sln`: sem erros. `dotnet test Fiora.sln`: 262 aprovados, 61 ignorados (PostgreSQL opt-in).
- Com PostgreSQL local e opt-in: 323 aprovados, 1 falha pré-existente (`StockPdfFlowTests.ExistingPdfFlowReturnsAfterStockIsCommitted`).
