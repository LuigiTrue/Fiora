# Progresso da tarefa noturna

Prompt: [PROMPT_FIORA_NOITE.md](PROMPT_FIORA_NOITE.md). Decisões: [docs/decisoes-noite.md](docs/decisoes-noite.md). Branch: `claude/eloquent-goldberg-b4famq`.

## Fases

- [x] **Fase 0 — Diagnóstico.** [docs/diagnostico-noite.md](docs/diagnostico-noite.md). Nenhum relatório do Soul MV traz o código do mestre; seis serviços analíticos são só contrato; as quantidades por setor do R_SAI_SETOR_ESP_CONSO são descartadas.
- [x] **Fase 1 — Famílias Mestre/Filho (backend).** Tabela `item_family_links` (migration aditiva), vinculador sugerido (`FamilyMatching`), resolvedor único (`ProductFamilies`), rotas `GET /api/estoque/familias`, `POST …/vinculos` e `POST …/recusas` (CSRF + edição). Aplicado em ABC/XYZ, consumo, acurácia, painel de estoque, inventário executivo, criticidade e pedido de compras. Crítico passou a 15 dias (`StockRules`). 8 testes sintéticos com a família Midazolam 10 mg (3 filhos), incluindo integração PostgreSQL.
- [x] **Fase 2 — Formatação numérica (frontend).** Módulo único `frontend/src/lib/format.ts` (quantidade por unidade contável, média, dinheiro com 2 casas e compacto, dias inteiros com "> 1 ano", percentual com 1 casa). Formatadores locais de estoque, análise, acurácia, importação, pedidos/OCs, notas, captura, início e laboratório trocados pelo módulo.
- [x] **Fase 3 — Novo dashboard de BI (Início).** Endpoint `GET /api/inicio/painel` (`HomeDashboardService`, cálculo puro testado): críticos abaixo de 15 dias (faixa urgente abaixo de 7), ruptura em 6 meses por projeção FEFO com pedidos no prazo, baixo giro com valor e validade, transferências por regra. Consumo por setor passa a ser gravado (`sector_consumptions`, migration aditiva) e exige reimportar o relatório financeiro. Tela nova com faixa de KPIs clicáveis, quatro blocos-pergunta, barras, filtros, exportação, Skeleton e estados; grade por item/local foi para a Análise (aba Cobertura por local) e a aba Transferências ganhou as sugestões. Documentado em [docs/dashboard-bi.md](docs/dashboard-bi.md).
- [ ] **Fase 4 — Ficha do Produto.**
- [ ] **Fase 5 — Revisão final.**

## Linha de base (antes das mudanças)

- `dotnet build Fiora.sln`: sem erros. `dotnet test Fiora.sln`: 262 aprovados, 61 ignorados (PostgreSQL opt-in).
- Com PostgreSQL local e opt-in: 323 aprovados, 1 falha pré-existente (`StockPdfFlowTests.ExistingPdfFlowReturnsAfterStockIsCommitted`).

## Verificações por fase

- **Fase 3.** `dotnet build`: sem erros nem avisos. `dotnet test`: 276 aprovados, 64 ignorados; com PostgreSQL: 340 aprovados e a mesma falha pré-existente. Frontend: `typecheck` e `build` sem erros, `lint` só com o aviso antigo de `capture/documents.ts`. Playwright (configuração temporária com o Chromium pré-instalado): 4 testes funcionais aprovados, entre eles o novo "Painel do Início: atalhos e filtros"; as 5 capturas divergem (biblioteca já divergia antes; as do Início mudaram de propósito) e **aguardam aceite**, sem baseline atualizada. Navegador com API simulada e dados sintéticos em 390, 1366, 1440 e 1920 px: sem rolagem horizontal nem erro no console; teclado (atalho dos KPIs leva o foco ao bloco, filtro por mês com `aria-pressed`, diálogo "Sobre os dados" fecha com Escape e devolve o foco).
