# Progresso da tarefa noturna

Prompt: [PROMPT_FIORA_NOITE.md](PROMPT_FIORA_NOITE.md). Decisões: [docs/decisoes-noite.md](docs/decisoes-noite.md). Branch: `claude/eloquent-goldberg-b4famq`. Há um commit por fase, sem push, merge nem deploy.

## Resumo do que entrou

- **O Início virou painel de decisão.** Os números são calculados no servidor e respondem a quatro perguntas:
  - o que acaba nos próximos 15 dias, com faixa urgente abaixo de 7;
  - o que pode faltar nos próximos 6 meses, pela projeção FEFO com os pedidos no prazo;
  - quanto dinheiro está parado em baixo giro, com valor e validade;
  - o que está guardado no lugar errado, com as transferências sugeridas.

  Os KPIs são atalhos para os blocos, e cada bloco tem filtros e exportação para Excel e PDF. Regras: [docs/dashboard-bi.md](docs/dashboard-bi.md).
- **Famílias Mestre/Filho.** O filho é o mesmo produto de outro fabricante, com outro código.
  - **Soma no mestre:** consumo, cobertura, ABC/XYZ, acurácia, pedido de compras, Início, ficha e risco de vencimento.
  - **Fica no filho:** o físico, ou seja, lote, local, nota e contagem.
  - **Vínculo:** o sistema sugere e uma pessoa confirma. Só o vínculo confirmado entra nos cálculos.
- **Ficha do produto** (`/Estoque/Produto/:codigo`). Reúne estoque por local e lote, consumo de 12 meses com tendência, projeção de 6 meses com os pedidos, compras e preço, e a família. Abre pelo nome do produto em qualquer tabela e pela busca. Documento: [docs/ficha-produto.md](docs/ficha-produto.md).
- **Números num formato só.** O módulo `frontend/src/lib/format.ts` padroniza:
  - unidade contável inteira;
  - dinheiro com 2 casas;
  - dias inteiros, com "> 1 ano" acima de 365;
  - percentual com 1 casa;
  - zero sem sinal.
- **Análise de estoque.** Ganhou a aba Cobertura por local, com a grade que saiu do Início. A aba Transferências, antes indisponível, passou a mostrar as sugestões.
- **Consumo por setor.** Passou a ser gravado na importação do relatório financeiro.

## Fases

- [x] **Fase 0 — Diagnóstico.** [docs/diagnostico-noite.md](docs/diagnostico-noite.md).
  - Nenhum relatório do Soul MV traz o código do mestre.
  - Seis serviços analíticos são só contrato.
  - As quantidades por setor do R_SAI_SETOR_ESP_CONSO eram descartadas.
- [x] **Fase 1 — Famílias Mestre/Filho (backend).**
  - **Estrutura:** tabela `item_family_links` (migration aditiva), vinculador sugerido (`FamilyMatching`) e resolvedor único (`ProductFamilies`).
  - **Rotas:** `GET /api/estoque/familias`, `POST …/vinculos` e `POST …/recusas`, com CSRF e perfil de edição.
  - **Onde se aplica:** ABC/XYZ, consumo, acurácia, painel de estoque, inventário executivo, criticidade e pedido de compras.
  - **Crítico:** passou a 15 dias (`StockRules`).
  - **Testes:** 8 testes sintéticos com a família Midazolam 10 mg (3 filhos), incluindo integração com PostgreSQL.
- [x] **Fase 2 — Formatação numérica (frontend).** Módulo único `frontend/src/lib/format.ts`:
  - quantidade por unidade contável;
  - média;
  - dinheiro com 2 casas e compacto;
  - dias inteiros com "> 1 ano";
  - percentual com 1 casa.

  O módulo substituiu os formatadores locais de estoque, análise, acurácia, importação, pedidos e OCs, notas, captura, Início e laboratório.
- [x] **Fase 3 — Novo dashboard de BI (Início).**
  - **Endpoint:** `GET /api/inicio/painel` (`HomeDashboardService`, cálculo puro testado). Calcula:
    - críticos abaixo de 15 dias, com faixa urgente abaixo de 7;
    - ruptura em 6 meses, por projeção FEFO com os pedidos no prazo;
    - baixo giro, com valor e validade;
    - transferências, por regra.
  - **Consumo por setor:** passa a ser gravado (`sector_consumptions`, migration aditiva) e exige reimportar o relatório financeiro.
  - **Tela:** faixa de KPIs clicáveis, quatro blocos-pergunta, barras, filtros, exportação, Skeleton e estados.
  - **Análise:** a grade por item e local foi para a aba Cobertura por local, e a aba Transferências ganhou as sugestões.
  - **Documento:** [docs/dashboard-bi.md](docs/dashboard-bi.md).
- [x] **Fase 4 — Ficha do Produto.**
  - **Acesso:** rota `/Estoque/Produto/:codigo`, fora do menu. Abre pelo nome do produto em todas as tabelas (`ItemName`) e pela busca no topo. O código de um filho abre o mestre, com o filho destacado.
  - **Endpoints:** `GET /api/estoque/produtos/{codigo}` (`ProductSheetService`, com as mesmas regras do Início) e a busca `GET /api/estoque/produtos?busca=`.
  - **Conteúdo da ficha:**
    - estado com cor, ícone e rótulo, ABC/XYZ e família;
    - seis indicadores, regras e alertas;
    - projeção de 6 meses com pedidos, ruptura e nível de 15 dias;
    - consumo de 12 meses com média e tendência, diário e por setor;
    - estoque por local e lotes com validade;
    - compras: OCs, solicitações, entradas, preço médio e variação;
    - família com vínculo manual, confirmação, recusa e desvínculo.
  - **Catálogo:** componente novo `ColumnChart`.
  - **Documento:** [docs/ficha-produto.md](docs/ficha-produto.md).
- [x] **Fase 5 — Revisão final.**
  - **Verificações:** suíte completa e builds.
  - **Navegador:** validação com dados sintéticos em 1440 e 390 px, com teclado e com os estados de carregamento, vazio e erro. Telas: Início, ficha do mestre e do filho, Itens em estoque, Análise e Pedidos de compras. As 38 capturas estão em [docs/auditoria-visual-fiora/noite/](docs/auditoria-visual-fiora/noite/README.md).
  - **Correções:**
    - o risco de vencimento passou a usar a família; era o único serviço agregador sem o resolvedor;
    - o formatador deixou de mostrar "-0%" e "+0%";
    - a Cobertura por local mostra dias inteiros na tela e no PDF;
    - o foco do teclado permanece na aba "Posição de estoque".
  - **Busca no código:** nenhum formatador local sobrou.

## Decisões tomadas

Todas são reversíveis. Estão registradas com o motivo em [docs/decisoes-noite.md](docs/decisoes-noite.md). As principais:

- **Limiares num lugar só.** Ficam em `StockRules`:
  - crítico abaixo de 15 dias de cobertura e urgente abaixo de 7;
  - excesso acima de 90 dias;
  - baixo giro acima de 180 dias, ou sem consumo em 180 dias;
  - alerta de validade em 90 dias;
  - ruptura em 180 dias, dividida em 6 janelas de 30;
  - transferência por concentração com 90% do consumo em 6 meses.
- **Cobertura.** O estoque utilizável é a soma dos lotes válidos nos estoques que entram no pedido de compras. A média é de 90 dias por dia importado. Com menos de 30 dias de diário, usa as 6 últimas competências fechadas.
- **Ruptura conservadora.** Usa a maior média entre 30 e 90 dias, com FEFO. O pedido com entrega vencida não entra na projeção e aparece como alerta.
- **Baixo giro.** Soma todos os locais. Sem preço, o valor fica parcial ou vazio, nunca zero.
- **Família em tabela própria.** Só a decisão de uma pessoa é gravada. Unidade diferente nunca vincula, e não há cadeia nem filho em duas famílias. O código do filho abre a ficha do mestre.
- **Cálculo no servidor.** Há um endpoint por tela, e o Início e a ficha usam as mesmas funções. O cliente só formata, filtra e exporta.
- **Identidade.** A Terracota foi mantida, sem token novo. O Fiora-Design não estava no ambiente, então valeu `docs/design/DESIGN_SYSTEM.md`. A Impeccable não está instalada e foi lida só como consulta.
- **Ambiente.** Usada a branch da sessão no lugar de `feat/bi-familias-ficha`. O MCP do Playwright não abriu e foi substituído por um script temporário fora do repositório. As baselines visuais não foram atualizadas.

## O que ficou pendente

- **Push, revisão e merge da branch.** Aguardam sua autorização: o prompt proíbe push.
- **Baselines visuais.** Divergem `dashboard-1366x768`, `dashboard-1440x900`, `dashboard-1920x1080`, `dashboard-390x844` e `library.png`. Há dois motivos: o Início e o catálogo mudaram de propósito, e o Chromium deste ambiente não é o do Playwright fixado no projeto. Nenhuma baseline foi atualizada.
- **`schema.d.ts` defasado.** Regenerar o arquivo inteiro com `npm run api:types` reescreve cerca de 1.400 linhas e quebra o typecheck. Por isso, os tipos novos foram copiados da geração (Fase 1).
- **Consumo por setor.** O dado só existe para importações feitas a partir desta branch. A regra de consumo concentrado das transferências fica inativa até reimportar o R_SAI_SETOR_ESP_CONSO.
- **Revisão das sugestões de família em lote.** Hoje a confirmação é feita produto a produto, na aba Família da ficha. A lista completa de pendentes só sai pela API (`GET /api/estoque/familias`). Uma tela de revisão em lote agilizaria a primeira carga.
- **Erro do servidor em inglês.** Um 500 não tratado devolve o ProblemDetails padrão do ASP.NET ("An error occurred while processing your request."). O cliente mostra esse título no lugar da mensagem em português.
- **Cobertura por local.** A grade antiga marca "Crítico" em vermelho para tudo abaixo de 15 dias. Falta a faixa Urgente (< 7) que o Início e a ficha usam.
- **Pedidos de compras.** O caminho e o sobretítulo dizem "Operações", mas o menu agrupa a tela em "Compras". A divergência é anterior a esta tarefa.
- **Pedidos antigos com filhos.** Pedidos criados antes do vínculo podem ter linhas de filhos. Essas linhas ficam sem consumo ao recalcular.
- **Serviços só contrato.** `ConsumptionForecastService` e outros cinco continuam lançando `NotImplementedException`. O painel não depende deles.
- **Falhas antigas.** O teste `StockPdfFlowTests.ExistingPdfFlowReturnsAfterStockIsCommitted` já falhava com PostgreSQL antes da tarefa. Os 3 avisos de nulidade estão em linhas que esta branch não tocou.
- **Validação não feita aqui.**
  - O MCP do Playwright não abriu, porque o navegador dele não está instalado no ambiente.
  - Nenhuma tela foi aberta com dados reais, o que esta tarefa proíbe.
  - O campo de mês apareceu em inglês no Chromium sem interface. No seu navegador, ele segue o idioma do sistema.

## Como testar amanhã

1. **Pegue a branch.** Depois do push, rode `git fetch origin claude/eloquent-goldberg-b4famq` e `git switch claude/eloquent-goldberg-b4famq`.
2. **Teste o backend.** Rode `dotnet build Fiora.sln` e depois `env -u FIORA_RUN_POSTGRES_TESTS -u CONSUMPTION_TEST_CONNECTION dotnet test Fiora.sln --no-build`. O esperado é 287 aprovados e 66 ignorados.
3. **Teste a integração (opcional).** Use só um PostgreSQL descartável:

   ```bash
   FIORA_RUN_POSTGRES_TESTS=1 CONSUMPTION_TEST_CONNECTION="Host=127.0.0.1;Port=5432;Username=postgres;Password=…;Database=postgres" dotnet test Fiora.sln --no-build
   ```

   O esperado é 353 aprovados e a falha antiga de `StockPdfFlowTests`. A fixture cria e apaga bancos com nome aleatório. Nunca aponte para o banco do hospital.
4. **Teste o frontend.** Rode `npm --prefix frontend ci`. Depois rode `npm --prefix frontend run lint`, `npm --prefix frontend run typecheck` e `npm --prefix frontend run build`.
5. **Rode os testes de navegador.** Use `npm --prefix frontend run test:visual`. Os 5 testes funcionais devem passar e as 5 capturas vão divergir. Para ver as diferenças, rode `npx playwright show-report` dentro de `frontend/`.
6. **Suba a aplicação.** Copie `.env.example` para `.env` e rode `docker compose up --build`. O comando aplica as duas migrations novas, ambas aditivas: `LinkProductFamilies` e `PersistSectorConsumption`. Use um banco de homologação ou uma cópia com backup.
7. **Reimporte o relatório financeiro.** Reimporte o R_SAI_SETOR_ESP_CONSO dos últimos 6 meses para ativar o consumo por setor.
8. **Percorra as telas:**
   - **Início (`/Home`):** confira os KPIs (o clique leva ao bloco), os quatro blocos, os filtros, a exportação e o "Sobre os dados".
   - **Ficha:**
     - Clique no nome de um produto para abrir a ficha.
     - Abra pelo código de um filho: ela deve mostrar o mestre, com o filho destacado.
     - Na aba Família, confirme, recuse e desvincule.
     - Busque por código sem zeros (`123`) e por palavras (`dipi sod`).
   - **Análise (`/StockAnalysis`):** abas Cobertura por local e Transferências.
   - **Itens e pedidos:** em `/Estoque/Itens` e `/PedidoCompras`, o nome do produto deve levar à ficha.
   - **Configurações (`/Configuracoes`, aba Produtos):** confira o link para a ficha.
9. **Compare com as capturas.** As capturas de [docs/auditoria-visual-fiora/noite/](docs/auditoria-visual-fiora/noite/README.md) foram geradas com dados sintéticos.

## O que depende de você

1. **Autorizar o push** da branch e depois revisar e mesclar.
2. **Confirmar os vínculos sugeridos.** Faça isso na aba Família da ficha de cada mestre "(M)". Só os vínculos confirmados agregam consumo e estoque. Confira com atenção as sugestões de confiança média, marcadas com "forma a conferir".
3. **Validar os limiares** de `StockRules` com a Farmácia e o Almoxarifado:
   - crítico em 15 dias e urgente em 7;
   - excesso em 90 dias;
   - baixo giro em 180 dias;
   - alerta de validade em 90 dias;
   - ruptura em 6 meses;
   - transferência com 90% do consumo num setor.

   Também valide a regra da maior média entre 30 e 90 dias. Cada limiar se muda num lugar só.
4. **Aceitar ou recusar as 5 diferenças de captura.** Se aceitar, atualize as baselines na sua máquina com o Chromium do Playwright fixado no projeto: `npx playwright test --update-snapshots` em `frontend/`.
5. **Reimportar o relatório financeiro**, para o consumo por setor e as transferências por concentração.
6. **Decidir sobre a grade Cobertura por local:** se ela deve adotar as faixas Urgente e Atenção do Início.
7. **Decidir a mensagem de erro do servidor:** ProblemDetails em português na API, ou o cliente ignorar o título genérico do 500.
8. **Decidir o que fazer com os pedidos antigos** que tenham linhas de filhos: recalcular ou recriar.

## Linha de base (antes das mudanças)

- `dotnet build Fiora.sln`: sem erros. `dotnet test Fiora.sln`: 262 aprovados, 61 ignorados (PostgreSQL opt-in).
- Com PostgreSQL local e opt-in: 323 aprovados, 1 falha pré-existente (`StockPdfFlowTests.ExistingPdfFlowReturnsAfterStockIsCommitted`).

## Verificações por fase

### Fase 3

- **.NET:**
  - `dotnet build`: sem erros nem avisos.
  - `dotnet test`: 276 aprovados e 64 ignorados.
  - Com PostgreSQL: 340 aprovados e a mesma falha pré-existente.
- **Frontend:** `typecheck` e `build` sem erros. O `lint` só aponta o aviso antigo de `capture/documents.ts`.
- **Playwright** (configuração temporária com o Chromium pré-instalado):
  - 4 testes funcionais aprovados, entre eles o novo "Painel do Início: atalhos e filtros".
  - As 5 capturas divergem e **aguardam aceite**, sem baseline atualizada. A da biblioteca já divergia antes; as do Início mudaram de propósito.
- **Navegador** com API simulada e dados sintéticos, em 390, 1366, 1440 e 1920 px:
  - Sem rolagem horizontal nem erro no console.
  - Teclado: o atalho dos KPIs leva o foco ao bloco, e o filtro por mês usa `aria-pressed`. O diálogo "Sobre os dados" fecha com Escape e devolve o foco.

### Fase 4

- **.NET:**
  - `dotnet build`: sem erros. Há 3 avisos em linhas que esta branch não tocou: `ExecutiveInventory.cs:55`, `DemandPatternTests.cs:84` e `InvoiceTrackingTests.cs:309`.
  - `dotnet test`: 287 aprovados e 65 ignorados.
  - Com PostgreSQL: 352 aprovados e a mesma falha pré-existente.
  - `ProductSheetTests` tem 11 testes puros e 1 de integração.
- **Frontend:** `typecheck` e `build` sem erros. O `lint` só aponta o aviso antigo.
- **Playwright** (configuração temporária): 5 testes funcionais aprovados, entre eles o novo "Ficha do produto: link, busca, filho e abas". As 5 capturas continuam divergentes e **aguardam aceite**.
- **Navegador** com API simulada e dados sintéticos, em 390, 1366, 1440 e 1920 px:
  - Sem rolagem horizontal. Console limpo, exceto o 404 esperado do código inexistente.
  - Teclado conferido nas abas, na busca (setas, Enter, Escape), nos gráficos (setas, Home/End, Escape) e no diálogo de desvínculo (Escape devolve o foco).
- **Configurações:** a aba Produtos agora leva à ficha para a família.

### Fase 5

- **.NET:**
  - `dotnet build --no-incremental`: sem erros, com os mesmos 3 avisos antigos.
  - `dotnet test`: 287 aprovados e 66 ignorados.
  - Com PostgreSQL: 353 aprovados e a mesma falha pré-existente. O novo teste do vencimento pela família passa.
- **Frontend:** `typecheck` e `build` sem erros. O `lint` só aponta o aviso antigo.
- **Playwright** (configuração temporária): 5 testes funcionais aprovados. As 5 capturas continuam divergentes e **aguardam aceite**.
- **Navegador** com API simulada e dados sintéticos, em 1440 e 390 px:
  - 38 capturas, sem rolagem horizontal.
  - Console limpo, exceto os 404 e 500 esperados.
  - Teclado conferido no Início (cartões de KPI), na ficha (busca, abas, gráfico e diálogo) e em Itens em estoque (a troca de aba mantém o foco).
