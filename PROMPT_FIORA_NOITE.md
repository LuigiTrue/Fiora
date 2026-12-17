# Tarefa noturna — Fiora: famílias Mestre/Filho, Dashboard de BI e Ficha do Produto

Você vai trabalhar sozinho a noite toda. Eu não estarei disponível para responder perguntas. **Não pare para perguntar nada**: quando houver dúvida, escolha a opção mais segura e reversível, registre a decisão em `docs/decisoes-noite.md` e siga em frente. Leve o tempo que for preciso. Faça uma fase por vez, na ordem abaixo, e só avance quando a fase atual estiver compilando, testada e commitada.

Antes de qualquer código, leia: `AGENTS.md`, `backend/AGENTS.md`, `frontend/AGENTS.md`, `docs/arquitetura.md`, `docs/importacoes.md`, `docs/intelligence/*.md`, `frontend/DESIGN_SYSTEM.md`, `docs/design/DESIGN_SYSTEM.md` e a skill `fiora-ui`. Todas as regras desses arquivos continuam valendo (dados sintéticos nos testes, nada contra dados reais, Skeleton em toda tela, `PageTabList` para abas, tokens semânticos, validação no navegador).

## Controle de execução

1. Rode `git status`. Preserve qualquer trabalho local. Crie a branch `feat/bi-familias-ficha` a partir da atual.
2. Crie `PROGRESSO-NOITE.md` na raiz com a lista das fases abaixo como checklist. Atualize-o ao fim de cada fase (o que foi feito, arquivos principais, testes, pendências). Se a sessão for interrompida, eu ou você retomamos a partir dele.
3. Use a lista de tarefas do Claude Code para acompanhar as fases.
4. Ao fim de cada fase: `dotnet build Fiora.sln`, `dotnet test Fiora.sln`, `npm --prefix frontend run typecheck`, `npm --prefix frontend run build`. Tudo verde → um commit com mensagem clara em português. **Não faça push, merge nem deploy.**
5. Se uma fase travar de verdade (algo que não dá para resolver sem mim), registre o bloqueio em `PROGRESSO-NOITE.md`, deixe o código consistente e passe para a próxima fase que não dependa dela.

---

## Fase 0 — Diagnóstico (sem alterar código)

Produza `docs/diagnostico-noite.md` com:

- Onde o dashboard atual (`frontend/src/pages/HomePage.tsx` + `backend/Services/Implementations/StockDashboard.cs`) busca e calcula cada número. Hoje o crítico usa `CriticalDays = 7`, cobertura só no estoque padrão e janela de 28 dias de `DailyConsumption`.
- Todos os serviços que tocam estoque, consumo, projeção ou pedido de compras e que, portanto, precisarão respeitar a família Mestre/Filho. Mapeie pelo menos: `StockDashboard`, `ExecutiveInventory`, `InventoryAnalysisService`, `ConsumptionAnalysisService`, `ConsumptionForecastService`, `AbcConsumptionDashboard`, `AbcClassificationService`, `XyzCriticalityService`, `StockConsumptionQueryService`, `StockExpiryRiskService`, `StockTransferQueryService`, `ReplenishmentService`, `PurchasePlanningService`, `PurchaseRequestService(.Generation)`, `PurchaseCalculator`, `AccuracyService`, `KitService`.
- Como os relatórios do Soul MV identificam o produto (procure em `backend/Services/Import/*` e em `tests/Fixtures`) e **se algum relatório traz o código do produto mestre** ou só a descrição. Esse achado define a estratégia da Fase 1.
- Todos os pontos do frontend que formatam números (`Intl.NumberFormat`, `toFixed`, `maximumFractionDigits`, `brl`, `qty` em `features/stock/presentation.tsx` etc.).

## Fase 1 — Famílias de produto Mestre/Filho (backend)

### Regra de negócio

No Soul MV existe um cadastro **mestre** e vários **filhos**, normalmente um por fabricante/apresentação comercial. Exemplo: Midazolam 10 mg tem um cadastro para cada fabricante, todos ligados ao mestre. **A descrição do mestre sempre termina com `(M)`.**

- O mestre é o produto de verdade para análise. **Estoque do mestre = soma dos estoques de todos os filhos** (mais o saldo do próprio mestre, se houver).
- **Consumo do mestre = soma do consumo dos filhos** (diário, mensal, por setor, valorizado).
- Os filhos **nunca** aparecem como produto à parte em telas de consumo, cobertura, criticidade, ABC/XYZ, ruptura, giro, transferência, sugestão ou pedido de compras. Neles aparece o mestre.
- Os filhos continuam existindo para o que é físico: lote, validade, local, conferência, espelho, nota fiscal, entrada. Na Ficha do Produto (Fase 4), o mestre mostra a quebra por filho.
- Produto sem família é tratado como mestre de si mesmo (família de um item só). Nada muda para ele.

### Implementação

1. Modele a relação de forma aditiva: por exemplo `Item.MasterItemId` (nullable, FK para `Item`) ou uma tabela `item_families`. Escolha a que menos impacta o restante, justifique em `docs/decisoes-noite.md` e crie **uma migration nova** (sem alterar migrations existentes, sem seed com dados reais).
2. Vínculo:
   - Se a Fase 0 achou o código do mestre em algum relatório, preencha o vínculo na importação.
   - Se não achou, crie um **vinculador sugerido**: detecte mestres pelo sufixo `(M)` (tolerante a espaços e caixa), normalize a descrição (remova `(M)`, fabricante, pontuação, espaços duplos, acentos) e sugira filhos por correspondência de princípio ativo + concentração + forma farmacêutica + unidade. Unidade incompatível nunca vincula automaticamente.
   - Vínculos sugeridos ficam pendentes de confirmação; vínculos confirmados entram nos cálculos. Crie endpoints (com CSRF e autorização de escrita, seguindo `Access.cs`) para listar sugestões, confirmar, desfazer e vincular manualmente.
3. Crie **um ponto único** de resolução de família (ex.: `ProductFamilies` / `IProductFamilyResolver`) que todos os serviços usem para mapear `ItemId → MasterId`. Proibido espalhar lógica de `(M)` pelo código.
4. Aplique o resolver em todos os serviços mapeados na Fase 0. Agregue **antes** de calcular coberturas, médias, classes e sugestões, nunca depois.
5. Testes sintéticos obrigatórios (xUnit, no padrão de `tests/`): família Midazolam 10 mg com 3 filhos de fabricantes diferentes, estoques e consumos distintos. Prove que: o estoque do mestre é a soma; o consumo é a soma; os filhos não aparecem no dashboard, no ABC, no XYZ nem no pedido de compras; a cobertura do mestre usa estoque e consumo somados; item sem família continua igual; unidade incompatível não vincula.
6. Atualize `docs/api.md`, `docs/arquitetura.md`, `docs/importacoes.md` e regenere os tipos TS (`npm run api:types`, com a API local rodando; se não for possível subir a API, atualize `schema.d.ts` de forma coerente e registre).

## Fase 2 — Formatação numérica (frontend)

Retire o excesso de casas decimais em todo o sistema, com um módulo único de formatação (ex.: `frontend/src/lib/format.ts`) usado por todas as telas:

- Quantidades: inteiro quando a unidade for contável (UN, AMP, FR, CP, CX, etc.); no máximo 1 casa quando houver fração real. Separador de milhar pt-BR.
- Dinheiro: 2 casas sempre (hoje `brl` aceita até 6). Em KPIs grandes, formato compacto (`R$ 1,2 mi`, `R$ 350 mil`) com valor exato no `title`/tooltip.
- Dias de cobertura: inteiro (`12 dias`); acima de 365, `> 1 ano`.
- Percentuais: no máximo 1 casa.
- Não altere precisão no backend nem nos dados persistidos: isto é só apresentação.

Substitua todos os formatadores locais encontrados na Fase 0. Valide visualmente as telas de estoque, análise, pedidos e o início.

## Fase 3 — Novo Dashboard (tela Início) com visão de analista de BI sênior

O painel atual (consumo valorizado, histórico e acuracidade) não ajuda no dia a dia. Substitua por um painel operacional, rápido de ler, que responda "o que eu preciso fazer hoje?". Tudo no nível do **produto mestre** (Fase 1) e com **estoque somado em todos os locais**, salvo onde indicado.

Antes de desenhar, invoque as skills `fiora-ui` e `dataviz` e aja como **analista de BI sênior**: defina para cada bloco a pergunta que ele responde, a métrica, a regra, o recorte, a ordenação padrão e a ação esperada do usuário. Documente isso em `docs/dashboard-bi.md`.

### Blocos obrigatórios

1. **Faixa de KPIs no topo** (contadores clicáveis que filtram/rolam até o bloco): nº de produtos críticos, nº em risco de ruptura em 6 meses, valor parado em baixo giro, nº de sugestões de transferência. Data/hora do espelho de estoque visível.

2. **Estoque crítico** — tabela principal.
   - Crítico = **projeção de cobertura < 15 dias** (troque `CriticalDays = 7` por 15 e torne o parâmetro configurável num só lugar).
   - Cobertura = estoque utilizável somado (lotes válidos, todos os locais de abastecimento relevantes) ÷ consumo médio diário. Use a média dos últimos 90 dias de consumo, com fallback para o histórico mensal quando o diário estiver incompleto; registre a regra.
   - Colunas: produto mestre (link para a Ficha), estoque total, consumo médio/dia, cobertura em dias, data prevista de ruptura, pedido em aberto (se houver), curva ABC/XYZ.
   - Ordenação por menor cobertura; busca; filtro por categoria/tipo; exportação (reaproveite `exportGrid.ts`).
   - Faixas de cor: < 7 dias (perigo), 7–14 (alerta).

3. **Risco de ruptura em 6 meses**.
   - Produtos cuja projeção (estoque atual + pedidos de compra em aberto com previsão de entrega, menos consumo projetado pelo `ConsumptionForecastService` ou média com sazonalidade/tendência) zera em até 180 dias.
   - Mostre a data estimada de ruptura e uma visualização tipo **linha do tempo/Gantt** ou barras horizontais por mês (mês 1 a 6), agrupando por mês de ruptura. Tabela abaixo com detalhe.

4. **Baixo giro com alto estoque**.
   - Produtos com cobertura alta (ex.: > 180 dias) ou consumo nulo/baixo nos últimos 6 meses e estoque relevante.
   - **Filtrado e ordenado pela soma total do estoque** (quantidade somada de todos os locais e o valor correspondente). Filtro de valor/quantidade mínima.
   - Visualização: gráfico de dispersão (cobertura × valor em estoque) ou barras horizontais Top N por valor parado, mais a tabela. Inclua alerta de validade próxima quando houver (`StockExpiryRiskService`).

5. **Sugestões de transferência**.
   - Produtos consumidos (quase) só em um setor/estoque específico e armazenados em outro. Exemplos: itens de **hemodiálise** → setor de hemodiálise; itens de **CME** → CME; **psicotrópicos/controlados → estoque 997**.
   - Use o consumo por setor (`SectorConsumptionImportService`), as regras já existentes (`StockFamily`, `Sections`, `ItemType`, `DirectTo997` em `ReplenishmentService`/`StockProductSettings`, `StockTransferQueryService`) e uma regra de concentração (ex.: ≥ 90% do consumo dos últimos 6 meses num único setor). Torne o limiar configurável.
   - Tabela: produto, local atual, quantidade, destino sugerido, motivo ("100% do consumo na hemodiálise", "controlado: deve ficar no 997").

Remova do início os quadros de consumo valorizado/histórico. Se a acuracidade ainda for útil, leve-a para a Análise de estoque; registre a decisão.

### Visual

- Nada de painel cinza. Use a paleta semântica completa da identidade Terracota (`frontend/src/styles/tokens.css`): perigo, alerta, sucesso, informação e a cor de marca para destaques e gráficos. Se faltar escala para gráficos (categórica/sequencial), estenda `tokens.css` minimamente, justifique em `docs/decisoes-noite.md` e registre em `SUGESTOES_DESIGN.md`; não mude tipografia, bordas, sombras nem a identidade.
- Hierarquia clara: KPIs → crítico → ruptura 6 meses → baixo giro → transferências. Densidade de informação alta, mas legível. Cards com título como pergunta ("O que acaba nos próximos 15 dias?").
- Skeleton por bloco, estados vazio/erro/sem permissão, responsivo (desktop, tablet e celular), teclado e leitor de tela. Microcopy no tom do Fiora (skill `microcopy-fiora`, se disponível).
- Backend: endpoint(s) dedicados para o dashboard, com cálculo no servidor, DTOs enxutos e testes. Nada de cálculo de negócio no frontend.

## Fase 4 — Ficha do Produto (nova tela)

Crie uma tela de análise individual: rota sugerida `/Estoque/Produto/:codigo` (registre em `modules.ts`/`App.tsx` conforme o padrão; não precisa aparecer no menu). **Todo nome de produto no sistema** (dashboard, itens, análise, pedidos, transferências) deve virar link para ela; reaproveite `ItemName`. Inclua uma busca de produto no topo da tela.

Ao abrir um filho, mostre a ficha do **mestre** com o filho destacado.

Conteúdo, organizado com `PageTabList` ou seções bem hierarquizadas:

1. **Cabeçalho**: nome do mestre, código, unidade, tipo/categoria, ABC/XYZ, status (crítico/regular/excesso) com cor, estoque padrão e regras do produto.
2. **KPIs**: estoque total, consumo médio/dia (30/90 dias), cobertura em dias, data prevista de ruptura, valor em estoque, último preço de compra.
3. **Família**: tabela dos filhos (fabricante/descrição, código, estoque de cada um, participação no consumo, último preço). Ação para gerenciar vínculos.
4. **Estoque por local e lotes**: saldo por local, lotes com validade e destaque para vencimento próximo.
5. **Consumo**: histórico mensal de 12 meses (barras) com linha de média e tendência; consumo diário recente; consumo por setor (quem consome).
6. **Projeção**: curva de estoque projetado para 6 meses, incluindo entradas de pedidos em aberto, com marcação do ponto de ruptura e do nível de 15 dias.
7. **Compras**: pedidos e solicitações em aberto, últimas entradas/notas, preço médio e variação.
8. **Alertas**: sugestões de transferência, baixo giro, divergências de dados (`DataHealth`/`ConsumptionDataQualityService`).

Backend: um endpoint agregado (`GET /api/.../products/{code}/overview` ou similar) que já devolve tudo resolvido por família, com testes. Frontend com Skeleton completo da estrutura, estados de erro e responsividade.

## Fase 5 — Revisão final

1. Rode a suíte completa e os builds.
2. Valide no navegador com o MCP do Playwright (`.mcp.json`), com dados sintéticos/fixtures: Início, Ficha do Produto (mestre e filho), Itens em estoque, Análise de estoque e Pedidos de compras. Faça capturas em 1440 px e 390 px, teste teclado e estados vazio/erro. Salve as capturas em `docs/auditoria-visual-fiora/noite/`.
3. Confira, com uma busca no código, que nenhum serviço de consumo/estoque/compras ignora o resolver de família e que nenhum formatador local sobrou.
4. Finalize `PROGRESSO-NOITE.md` com: resumo do que entrou, decisões tomadas, o que ficou pendente, como testar amanhã (passo a passo) e o que depende de mim (por exemplo, confirmar vínculos sugeridos ou validar limiares).

Lembre: sem push, sem merge, sem deploy, sem dados reais. Uma fase de cada vez, commit ao fim de cada uma, e nada de parar para perguntar.
