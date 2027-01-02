# Fiora Terracota

Comece qualquer alteração de frontend por este guia, pelas [referências do Fiora-Design](references/) e pelo catálogo local `/design-system`. A direção de arte aprovada tem prioridade sobre preferências pessoais. Somente altere a identidade a pedido explícito do usuário. A versão anterior, Fiora Vital, permanece documentada para consulta histórica.

## Como trabalhar

- Consulte o catálogo e os componentes da funcionalidade. Reutilize obrigatoriamente as peças oficiais que atendam à necessidade. Inclua novos componentes reutilizáveis no catálogo importando a implementação de produção.
- Use os tokens de [tokens.css](../../frontend/src/styles/tokens.css). Evite cores arbitrárias e novos padrões de tipografia, sombra, borda ou espaçamento. Documente a necessidade de uma extensão.
- Use Impeccable quando disponível para avaliar usabilidade, consistência, responsividade e acessibilidade sem reinterpretar a identidade.
- Valide no navegador após mudanças visuais sempre que o ambiente permitir. Verifique teclado, mouse, toque, movimento reduzido, carregamento, falhas e dados longos. Registre as limitações e diga explicitamente quando não conseguir fazer a verificação visual.
- Preserve permissões, autenticação, cliente HTTP, contratos, regras, dados de sessão e otimizações de PDF do Fiora. Nenhum estado ilustrativo de integração do Lovable pertence à produção.

## Auditoria e correspondências

O Fiora-Design usa TanStack Start/Router, Vite 8.1.7, React ^19.2, TypeScript ^5.8.3, Tailwind ^4.3.5 e Lucide ^0.575. O Fiora mantém React ^19.2, React Router ^7.9.6, Vite ^7.3, TypeScript ~5.9.3, Tailwind ^4.3.5 e Lucide ^1.88. Em ambos, Tailwind v4 configura o tema no CSS e usa o plugin Vite. O cliente mantém o pacote unificado radix-ui, cn e class-variance-authority. Os imports do Lovable para Radix individual, clsx e tailwind-merge foram compatibilizados com essa base. Não há dependências novas de produção.

| Fonte visual | Implementação em frontend/src | Adaptação funcional |
| --- | --- | --- |
| styles.css | styles/tokens.css, globals.css, application.css e brand.css | Aliases de ação, gráficos e formulários atendem aos módulos existentes |
| AppShell | components/layout/Shell, Sidebar, Breadcrumb e Notifications | React Router, perfis, módulos permitidos, busca por /, notificações reais e saída. O Breadcrumb mostra as telas visitadas, guardadas no navegador (`components/layout/Trail` e `lib/trail.ts`; regras em [Caminho de navegação](../../frontend/DESIGN_SYSTEM.md#caminho-de-navegação)). Aviso com tom `error` toca `assets/erro.mp3` (`lib/errorSound.ts`), no máximo uma vez a cada 30 s; o mesmo som toca ao sair da conta |
| Wordmark e favicon | brand/Brand e public/brand | Versões compacta e inversa para menu e autenticação |
| Visão geral | pages/HomePage e features/home-dashboard | Calculada no servidor (`/api/inicio/painel` e `/api/inicio/areas`): duas filas de cartões-atalho e quatro abas (`PageTabList`) com lista curta, gráfico que filtra e **Ver tudo**. A ilustração ficou só no catálogo |
| PageHeader, StatCard e SectionPanel | components/fiora/shared | PageHeader igual ao da referência: sobretítulo, título e uma linha de descrição, os três obrigatórios e escritos em `modules.ts`. StatCard aceita `href` (cartão-atalho), `unit` e `tone`; SectionPanel aceita `id` (região nomeada com título focável) |
| Banner da Visão geral | components/fiora/page-banner (`PageBanner`) | Terracota com título claro, ilustração e um botão, logo abaixo do PageHeader. O teste compara com a imagem da referência |
| ConnectionHelp | features/home-dashboard (Sobre os dados) | Explica as regras de cobertura, ruptura, baixo giro e transferência e a atualidade de cada base |
| Barras de uma série | components/shared/BarList | Barra fina na primária com o valor na ponta; com `onSelect`, cada linha filtra a tabela ao lado, que é a versão acessível |
| Colunas de uma série | components/shared/ColumnChart (estilos em chart.css) | Colunas na primária a partir do zero, média e tendência rotuladas na ponta, período em andamento claro e "sem registro" como faixa (nome próprio com `gap`), detalhe do valor com `note`, tooltip pelo ponteiro e pelas setas, tabela de valores recolhível |
| Ficha do produto | pages/ProductPage e features/product | Cabeçalho com estado (ícone e texto), seis StatCards, regras do cadastro, abas PageTabList, projeção em linha com nível e ruptura rotulados, combobox de busca e gestão da família |
| OperationalPage | pages/ModulePage, components/ui/PageTabList e módulos | Mantém abas Radix, formulários, atalhos e estados de carregamento existentes |
| Button, Card, Input, Badge, Dialog | components/ui | Variantes shadcn, tamanhos compactos adicionais e contratos de slots existentes |
| Select e filtros | features/stock/StockSelect e features/tracking/shared | Seleção Radix e nativa, conforme a tela |
| Aviso de acesso | features/access/AccessNotice | O que falta e quem resolve, sem humor |
| Link conforme o acesso | components/shared/AccessLink | Vira texto quando o usuário não abre o destino; botão some |
| Campo de senha | components/shared/PasswordField | Senha com o botão de mostrar |
| Filtro geral por tipo e espécie | components/shared/ProductScope, lib/productScope e lib/useProductScope | Uma barra por tela, acima das abas; as tabelas leem com `useScoped` e o vazio usa `ScopedEmpty` |
| Filtro de período | components/shared/PeriodFilter e lib/period | Duas datas nativas, limite de 3 meses e aviso na hora; só avisa a tela quando o período vale. Com `check`, a regra muda: o vencimento aceita uma data só e não tem limite |
| Andamento dos documentos | `StageList` em features/opme/parts | Situação de cada documento da nota, com ícone e texto, no OPME e na Captura |
| Tabelas e estados | features/stock/presentation, features/tracking e inventory-dashboard | Mantém ordenação, rolagem, exportações e classificação do serviço. `ItemName` leva o nome do produto à ficha (`link={false}` para código fora do cadastro) |
| EmptyState e DataNotice | Estados de vazio e falha de cada módulo | Mensagens reais de serviço substituem os avisos da integração pendente do protótipo |

## Especificação visual

Os valores oficiais fornecidos no DESIGN_SYSTEM.md do Fiora-Design coincidem com os comentários hexadecimais do CSS aprovado. Os valores OKLCH originais são a fonte executável. Não houve uma segunda paleta Terracota divergente fornecida.

| Token | Cor | Token | Cor |
| --- | --- | --- | --- |
| primary | #853D29 | accent | #F4C98C |
| background | #FAF4EB | card | #FFFCF6 |
| foreground | #362821 | muted | #F2E4D4 |
| muted-foreground | #705748 | border | #DCCAB9 |
| input | #947D6A | destructive | #9A2347 |
| status-critical | #DC2626 | status-critical-background | #FEE2E2 |
| status-warning | #D97706 | status-warning-background | #FEF3C7 |
| status-regular | #059669 | status-regular-background | #D1FAE5 |

Georgia, Times New Roman e serif são a pilha tipográfica. Títulos usam 34 ou 36 px no desktop e 29 px no celular. A grade de fundo mede 32 px. Bordas estruturais de 2 px, cantos de 2 px e sombras rígidas de 2, 4 e 6 px distinguem ações, painéis e diálogos. Campos têm raio de 7 px. O botão padrão tem 36 px. Hover move o botão −1 px nos dois eixos e o estado pressionado o move +1 px. As transições rápidas duram 140 ms. Dialog usa os estados Radix, fade e zoom do original, com limite vertical para conteúdo extenso. A preferência por movimento reduzido é respeitada.

O menu aberto mede 232 px e recolhido mede 76 px. A barra superior mede 65 px. O conteúdo tem limite de 1660 px. Verifique os pontos de quebra de 1500, 1100, 850 e 640 px. Abaixo de 641 px o menu abre sobre o conteúdo e fecha com Escape. Use PageTabList dentro de Tabs.Root e associe os painéis pelo mesmo identificador. Preserve a rolagem das tabelas, inclusive com números e nomes extensos.

## Catálogo e regressão

Na pasta frontend use Node 22.12 ou superior e execute os comandos abaixo.

```sh
npm ci
npx playwright install chromium
npm run dev
```

Abra /design-system. O alias /dev/design-system continua disponível. A importação dinâmica em main.tsx depende de import.meta.env.DEV. O catálogo reúne os primitivos em uso, seleções nativa e Radix, cards, tabela, etiquetas, abas, alertas, marcador, estados de carregamento, diálogo, navegação e ilustração. Use o teclado para verificar o foco e o mouse para inspecionar hover e pressão. Componentes específicos de domínio também exigem revisão nas respectivas rotas.

Em outro terminal, execute `npm run lint`, `npm run typecheck`, `npm run build` e `npm run test:visual`. Playwright inicia o Vite em 127.0.0.1 na porta 5189. Dados sintéticos são interceptados em tests/fixtures.mjs. Chromium do Playwright 1.66.0, escala 1, tema claro, pt-BR, America/Sao_Paulo e movimento reduzido padronizam as capturas. A comparação usa threshold 0 e zero pixels divergentes. Use o mesmo Linux com Liberation Serif disponível e sem Georgia instalada para reproduzir o fallback de Times New Roman. A mudança de rasterizador ou das fontes locais exige inspeção.

- [Originais](references/) contêm o dashboard nas três resoluções solicitadas, estoque e recortes por estado. Badge e Skeleton vieram de uma montagem temporária dos próprios componentes do Lovable. Os demais vieram das rotas renderizadas.
- [Comparações](comparison/) mostram o Lovable à esquerda e a aplicação à direita. [Medições](comparison/differences.json) registram as diferenças das propriedades coletadas a 1440 × 900.
- [Baselines](../../frontend/tests/baselines/) são independentes. O banner é uma cópia exata da referência. As demais imagens registram a composição adaptada do Fiora e ainda aguardam aceite humano. O comando desativa a atualização automática. Inspecione expected, actual e diff em test-results, confira dimensões e CSS computado, corrija o código e repita. Nunca substitua a imagem para eliminar uma falha.
- A validação funcional de integrações reais, impressão e documentos hospitalares depende de ambiente de teste autorizado. Use somente exemplos sintéticos nas evidências.
