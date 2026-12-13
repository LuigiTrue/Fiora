# Validação da migração Terracota

Branch local `feature/fiora-terracota`, criada sobre `feature/react_migration`. O diretório já continha alterações rastreadas e arquivos novos, inclusive no backend. Essas alterações continuam no diretório de trabalho. Não houve commit, merge, push nem deploy. A intervenção se limitou à apresentação, aos testes do cliente e à documentação.

## Evidências

| Resolução | Lovable | Comparação lado a lado |
| --- | --- | --- |
| 1366 × 768 | [Original](references/dashboard-1366x768.png) | [Comparação](comparison/side-1366x768.png) |
| 1440 × 900 | [Original](references/dashboard-1440x900.png) | [Comparação](comparison/side-1440x900.png) |
| 1920 × 1080 | [Original](references/dashboard-1920x1080.png) | [Comparação](comparison/side-1920x1080.png) |

Veja também o [login](comparison/login.png), a [biblioteca](../../frontend/tests/baselines/library.png), o [dashboard móvel](../../frontend/tests/baselines/dashboard-390x844.png) e os [estados do Lovable](references/components/).

As capturas usaram Chromium e dados sintéticos. As duas aplicações foram executadas em cópias locais nas portas 5173 e 5175. O Vite 8 da referência falhou na inicialização com erro de segmentação. A cópia visual usou Vite 7 e montagem cliente do RouterProvider com as rotas originais, sem o invólucro HTML do SSR. O repositório Fiora-Design permaneceu intacto. O cliente de produção foi comparado com os arquivos fonte e testes sincronizados no workspace.

Em 1440 × 900 coincidiram as propriedades [medidas](references/computed.json) do menu, barra superior, título, banner, botão, ilustração e primeiro cartão. Confira os [deltas](comparison/differences.json) e os [estados do botão](comparison/button-states.txt). O PNG do banner foi idêntico byte a byte. O botão foi conferido em repouso, hover, pressionado e com foco, com transições habilitadas. A regressão desliga animações.

## Validações e limites

- TypeScript estrito e build do Fiora passaram. O preview de produção exibiu Visão geral em /Home e Página não encontrada nas duas rotas do catálogo. Oxlint registrou um aviso preexistente de caracteres de controle em `features/capture/documents.ts:22`. A expressão de saneamento dos arquivos foi preservada.
- Playwright passou nos oito testes. Foram comparados 14 snapshots, incluindo a referência original do banner. A revisão móvel cobriu os nove módulos em 390 × 844, incluindo estados de carregamento ou erro de serviço. O teste de acompanhamento verifica os filtros e o empilhamento dos indicadores com resposta sintética. O teste de Escape revelou uma falha de fechamento do menu, corrigida antes da última execução.
- Build da solução .NET aprovado com aviso CS8602 em `backend/Services/Implementations/ExecutiveInventory.cs:54`. No runtime 8.0.34, 167 testes passaram e 45 foram ignorados. A tentativa inicial com roll-forward para o runtime 10 produziu seis falhas de incompatibilidade em PipeWriter. Os testes foram repetidos na versão correta, sem alterações no servidor.
- A referência passou no teste de rotas com Vitest 3.2.6 e Vite 7.3.8 temporários. O comando original de Vitest e a leitura direta da configuração TypeScript do Oxlint falharam com erro de segmentação. Oxlint passou com a mesma configuração transpilada para JSON. O build SSR nativo da referência não foi validado.
- A comparação não cobre cada formulário de domínio preenchido, todas as combinações de estados, impressão, autenticação contra o servidor real ou integrações externas. Nenhum documento, dado hospitalar ou credencial foi utilizado. As imagens adaptadas do Fiora ainda precisam de aceite humano.

## Diferenças intencionais

O dashboard preserva os quatro indicadores calculados, o filtro mensal, os gráficos e as tabelas operacionais. O menu inclui Operacional, atalhos para as rotas reais, controles de perfil e saída. A busca filtra os módulos autorizados. Os módulos conservam os filtros, tabelas responsivas, campos especializados e fluxos existentes. O login não possuía equivalente no protótipo e usa a estrutura funcional do Fiora com marca, cores e tipografia Terracota. Os nomes de fonte seguem o Lovable e dependem das fontes instaladas.

## Arquivos da intervenção

Caminhos relativos à raiz do repositório. Os grupos com chaves identificam arquivos da mesma pasta.

- `.gitignore`, `AGENTS.md`, `docs/design/{DESIGN_SYSTEM.md,VALIDACAO.md,comparison/,references/}`.
- `frontend/{AGENTS.md,PRODUCT.md,DESIGN_SYSTEM.md,docs/design-system.md,docs/brand/identidade.md}`.
- `frontend/{index.html,package.json,package-lock.json,playwright.config.ts,tests/fixtures.mjs,tests/visual.spec.mjs,tests/baselines/}`.
- `frontend/public/brand/{favicon.svg,app-icon.svg,manifest.webmanifest}`.
- `frontend/src/{main.tsx,App.tsx,brand/Brand.tsx,brand/appearance.ts,brand/palette.json}`.
- `frontend/src/styles/{application,brand,globals,tokens}.css`.
- `frontend/src/components/fiora/{logistics-illustration,shared}.tsx`.
- `frontend/src/components/layout/{Breadcrumb,Notifications,Shell,Sidebar}.tsx`.
- `frontend/src/components/ui/{PageTabList,badge,button,card,dialog,input,skeleton}.tsx` e `page-tabs.css`.
- `frontend/src/pages/{HomePage,LoginPage}.tsx` e `frontend/src/features/design-system/Terracota.tsx`.
- `frontend/src/features/inventory-dashboard/{IndicatorGrid.tsx,StockIndicators.tsx,indicators.css}`.
- `frontend/src/features/{stock/presentation.tsx,stock/stock.css,settings/settings.css,tracking/TrackingPage.tsx,tracking/Analysis.tsx,tracking/tracking.css}`.

Dependências novas restritas ao desenvolvimento, @playwright/test 1.66.0 e oxlint 1.94.0.
