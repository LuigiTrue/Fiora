# Auditoria visual do Fiora

Data: 13/12/2026 · Escopo: interface do aplicativo (`frontend/`) comparada ao Design System `fiora-ui`. Nenhum código da aplicação foi alterado.

## Método e limites

- **Skill:** não existe uma skill chamada “Revew” neste ambiente. Usei `better-interface`, a revisão de interface inteira, com as sete skills de domínio (acessibilidade, layout, texto, tipografia, cores, acabamento e movimento). A `interface-review` só avalia diffs e só pode ser acionada por você.
- **Autoridade de design:** `Fiora-Design/` (identidade), depois `docs/design/DESIGN_SYSTEM.md` e, por último, `frontend/src/styles/tokens.css` e os componentes.
- **Inspeção:** aplicação rodando no Vite, navegada via Playwright MCP (Chromium headless). A referência `Fiora-Design` foi executada em uma cópia temporária, para comparar lado a lado.
- **Dados:** somente sintéticos, com a API interceptada. O backend ASP.NET não foi executado. Nomes, valores e notas nas imagens são fictícios.
- **Tamanhos:** 320, 390, 768, 1024, 1366, 1440 e 1920 px de largura. Estados normal, vazio, erro, carregamento, sem permissão, hover, foco e pressionado.
- **Idioma dos controles nativos:** “December”, “mm/dd/yyyy” e “Choose File” vêm do idioma do navegador de teste. O defeito apontado é o uso de controles nativos sem o estilo do Fiora, não o idioma.
- **Fora dos achados:** itens exclusivos de desenvolvimento (“Abrir demonstração com dados fictícios”, `/design-system`, atraso artificial do esqueleto).

Caminhos de código relativos a `frontend/src/`. Severidade: **Crítica** (risco de erro operacional), **Alta** (bloqueia, engana ou se repete em todo o sistema), **Média** (prejudica leitura, eficiência ou consistência), **Baixa** (acabamento).

## Resumo

**Fidelidade geral: 5,5 / 10.**

A casca (barra lateral, topo, tipografia serifada, paleta, cartões com borda de 2 px e sombra dura, abas e banner) é muito fiel à referência. A fidelidade cai no conteúdo dos módulos: tabelas com a primeira coluna pintada como cabeçalho, abas que são uma caixa vazia com uma frase, controles nativos misturados aos do sistema, números sem arredondamento e páginas de exceção sem estilo.

| Tela | Nota |
| --- | --- |
| Login | 6,5 |
| Visão geral | 6,5 |
| Itens em estoque | 4,5 |
| Análise de estoque | 4,5 |
| Atualização de dados | 5,5 |
| Pedidos de compras | 4,0 |
| Notas fiscais | 3,0 |
| Acompanhamento de notas | 6,5 |
| Captura de notas | 5,0 |
| Operacional | 4,5 |
| Configurações | 5,5 |
| Sessão (verificando / erro) | 5,0 |
| Acesso negado | 3,0 |
| Página não encontrada | 1,0 |

## Problema transversal mais grave

### G1 · Crítica · Nome do produto cortado no celular
- **Problema:** em 390 px, nomes longos terminam fora do cartão (“Cateter intravenoso periférico 20G com dispositivo de…”). Na Visão geral a tabela nem vira cartão: tem 892 px dentro de 318 px, e várias linhas do mesmo cateter ficam idênticas, com o local fora da tela. Há rolagem horizontal, mas sem indicação clara.
- **Evidência:** ![Itens em 390 px](auditoria-visual-fiora/clip-390.png) ![Visão geral em 390 px](auditoria-visual-fiora/home-390-table.png)
- **Diferença:** a referência pede conteúdo legível sem cortes; a célula herda `white-space: nowrap`, regra pensada para cabeçalhos.
- **Recomendação:** não aplicar o estilo de cabeçalho às células de linha (ver G2), permitir quebra do nome e levar a tabela de indicadores ao mesmo formato de cartões de Itens.
- **Código:** `styles/globals.css:106`, `features/stock/presentation.tsx:59`, `features/stock/stock.css:65-70`, `features/inventory-dashboard/IndicatorGrid.tsx:54`.

## Análise por tela

### Login — nota 6,5
![Login](auditoria-visual-fiora/login-1440.png)

A referência não tem tela de login; a comparação é com os tokens e componentes.

| # | Severidade | Problema e diferença | Recomendação |
| --- | --- | --- | --- |
| L1 | Média | O erro aparece abaixo do botão, como texto miúdo, longe do campo. Em credencial recusada os dois campos ficam vermelhos sem explicar qual corrigir. ![Erro](auditoria-visual-fiora/login-negado.png) | Colocar a mensagem acima do botão ou junto ao campo, com ícone, no padrão de alerta. |
| L2 | Baixa | Caixa “Manter sessão” nativa de 17 px, menor que os demais controles (`styles/application.css`, `.fv-login-fields`). | Padronizar a caixa de seleção e garantir alvo de 24 px (o rótulo já ajuda). |
| L3 | Baixa | O painel terracota tem só marca e slogan, com grandes vazios; destoa do banner ilustrado da Visão geral. | Reaproveitar a ilustração isométrica ou reduzir a altura do painel. |

No celular o layout empilha bem: ![Login 390](auditoria-visual-fiora/login-390.png)

### Visão geral — nota 6,5
![Aplicativo](auditoria-visual-fiora/home-1440.png)
![Referência](auditoria-visual-fiora/ref-home-1440.png)

| # | Severidade | Problema e diferença | Recomendação |
| --- | --- | --- | --- |
| H1 | Alta | Percentual com três casas (“35,714%”) em indicador de destaque (`features/inventory-dashboard/StockIndicators.tsx:14`, `features/stock/presentation.tsx:35`). | Uma casa no máximo em percentuais. |
| H2 | Média | A tabela longa fica entre os indicadores e o segundo grupo de números e o gráfico de consumo, que acabam enterrados. A referência usa “Estoque em foco” + “Pontos de atenção” resumidos. | Resumir a tabela (itens críticos, com “ver todos”) ou movê-la para o fim. |
| H3 | Média | Os quatro indicadores não têm o mesmo peso: valor longo cai para 21 px (`styles/globals.css:264`) e “R$ 48.231,77” parece secundário. Mais abaixo aparece outro modelo de KPI (`.stk-metric`, negrito), diferente do `StatCard`. | Usar um único componente de indicador e um único tamanho. |
| H4 | Média | Os três cartões de gráficos têm cabeçalhos, recuos e tamanhos de descrição diferentes entre si. | Um único cabeçalho de seção (21–22 px + descrição), como na referência. |
| H5 | Média | “Competência” é um `input type="month"` nativo (`StockIndicators.tsx:136-142`); empilhado com “Sobre os dados”, forma um canto desalinhado. Durante carga e falha mostra “--------- ----”. | Controle no padrão de seleção do Fiora, na mesma linha do botão. |
| H6 | Média | Em falha, dois cartões de erro empilhados, com o botão encostado no texto. ![Falha](auditoria-visual-fiora/fail-home.png) | Um só estado de erro, com espaçamento e próximo passo. |
| H7 | Baixa | “Acesso aos módulos” é um `details` sem estilo, com o triângulo do navegador (`pages/HomePage.tsx:31`). A referência usa os cartões “Seu próximo passo”. | Usar o padrão de cartões da referência. |
| H8 | Baixa | Textos auxiliares de 8 a 11 px (índice do banner 8 px, descrição dos indicadores 10 px). | Piso de 11–12 px. A referência compartilha parte disso. |

Celular: ![Visão geral 390](auditoria-visual-fiora/home-390.png)

### Itens em estoque — nota 4,5
![Itens](auditoria-visual-fiora/itens-1440.png)
![Referência Estoque](auditoria-visual-fiora/ref-estoque-1440.png)

| # | Severidade | Problema e diferença | Recomendação |
| --- | --- | --- | --- |
| G2 | Alta | A primeira coluna é pintada como cabeçalho (fundo bege, texto esmaecido, sem quebra), porque `tbody th` herda `.data-table th`. O nome do produto, o dado mais importante, parece desabilitado. A referência não faz isso. Afeta Visão geral, Itens, Análise, Atualização de dados, Pedidos, Entradas e Operacional. | Restringir o estilo a `thead th`; célula de linha com fundo do cartão e texto principal. |
| I1 | Alta | Valores com até seis casas (“R$ 25.093,028571”) e médias com três (“142,667 BOL”) (`features/stock/presentation.tsx:34-35`). Parece dado bruto e dificulta comparar. | Moeda com duas casas na tabela; precisão total só no detalhe, se necessária. |
| I2 | Média | Em 768 e 1366 px o nome sem quebra empurra colunas para fora ou quebra número e unidade em duas linhas. ![768 px](auditoria-visual-fiora/itens-768.png) | Quebrar o nome, manter número e unidade juntos. |
| I3 | Média | Busca e filtro soltos fora do cartão, tabela recuada dentro dele. Na referência, título, descrição, busca e filtro ficam dentro do cartão e o cabeçalho da tabela vai de borda a borda. | Adotar a anatomia de tabela da referência. |
| I4 | Média | Um botão “Detalhes” contornado em cada linha compete com o conteúdo; é `size="sm"`, com raio de 7 px em vez de 2 px (`components/ui/button.tsx:25`, também presente na referência) e texto de 12 px. | Ação discreta na linha (link ou ícone com nome acessível) e raio de 2 px. |
| I5 | Média | O diálogo “Detalhes” é uma lista plana de rótulo sobre valor, sem agrupamento. ![Detalhes](auditoria-visual-fiora/dlg-detalhes.png) | Agrupar em seções e alinhar rótulo e valor em duas colunas. |
| I6 | Baixa | No celular, cada campo tem sublinhado próprio e “Ficha” rotula o botão “Detalhes”, o que gera ruído. | Remover os fios internos e o rótulo redundante. |
| I7 | Baixa | Abas “Posição” e “Não lançados” são só um aviso de indisponível (ver R1). | Estado vazio padrão. |

### Análise de estoque — nota 4,5
![Análise](auditoria-visual-fiora/analise-1440.png)

| # | Severidade | Problema e diferença | Recomendação |
| --- | --- | --- | --- |
| A1 | Alta | Quatro das cinco abas (ABC, XYZ, Vencimentos, Transferências) são uma caixa estrutural com sombra e uma frase cinza; o resto da tela fica vazio (`pages/ModulePage.tsx:31-33,41-44`). A referência tem `EmptyState` com ícone, título e explicação. ![ABC](auditoria-visual-fiora/analise-abc.png) | Usar `EmptyState`; considerar marcar as abas indisponíveis. |
| A2 | Média | Sem dados: três cartões “Sem registro” em negrito grande e tabela só com cabeçalho, com a mensagem colada nele, sem recuo. ![Vazio](auditoria-visual-fiora/empty-analise.png) | Um estado vazio único, com o próximo passo (importar consumo). |
| A3 | Baixa | O gráfico de histórico usa “R$ mil” solto acima do eixo e deixa um buraco sem explicação no mês sem registro. | Legendar o mês ausente. |

Também valem G1, G2, I1, I3 e I4.

### Atualização de dados — nota 5,5
![Atualização](auditoria-visual-fiora/dados-1440.png)

| # | Severidade | Problema e diferença | Recomendação |
| --- | --- | --- | --- |
| D1 | Alta | Situações “Importado”, “Pendente”, “Atualização pendente” e “Falhou” usam a mesma etiqueta neutra (`features/imports/History.tsx:49`, `features/stock/stock.css:29`). A falha não salta aos olhos; o token de alerta existe (`stock.css:30`) e não é usado. | Cores de status do DS mais ícone, mantendo o texto. |
| D2 | Alta | O aviso de substituição total de dados usa fundo bege comum, igual a informação neutra (`features/imports/imports.css:44`). | Usar a cor de atenção do DS. |
| D3 | Média | Erro “Selecione um arquivo .CSV.” aparece como texto comum. ![Erro](auditoria-visual-fiora/dlg-import-erro.png) | Cor de erro, ícone e `role="alert"` junto ao campo (o `role` não foi verificado neste caso). |
| D4 | Média | Campo de arquivo nativo; botões desabilitados esmaecidos mantêm a cor cheia e parecem ativos; duas ações coloridas competem (`Processar` e `Exportar`). ![Diálogo](auditoria-visual-fiora/dlg-import.png) | Seletor de arquivo estilizado; uma ação primária; desabilitado neutro. |
| D5 | Média | Seletor “Ano” nativo, diferente do seletor de Itens (`History.tsx:37`, `imports.css:36`). | Um só componente de seleção. |
| D6 | Média | Doze botões contornados repetidos (“Atualizar/Anexar arquivo”). | Ação discreta por linha; destacar só o mês que precisa de ação. |
| D7 | Média | Falha na consulta mostra o texto sem botão de tentar novamente dentro do estado de erro (`History.tsx:40`). | Incluir a ação no próprio erro, como nas outras telas. |
| D8 | Baixa | “Atualização pendente” em todos os meses passados vira ruído (com dados reais, depende da regra do servidor). | Revisar a regra com quem usa a tela. |

### Pedidos de compras — nota 4,0
![Pedidos](auditoria-visual-fiora/pedidos-1440.png)
![Referência](auditoria-visual-fiora/ref-compras-1440.png)

| # | Severidade | Problema e diferença | Recomendação |
| --- | --- | --- | --- |
| P1 | Alta | A tela principal do módulo é um aviso “ainda indisponível” no topo, seguido de uma tabela de bases que não é o que o título promete (`pages/ModulePage.tsx:55-56`). A referência mostra filtros, colunas de pedidos e estado vazio ilustrado. | Estrutura de tabela + `EmptyState` da referência; a atualização das bases como seção secundária. |
| P2 | Média | “Consultar importações” é um link solto no canto do cartão, sem peso de ação. | Botão contornado no cabeçalho da seção. |

Também valem G2 e R2 (sem descrição de página).

### Notas fiscais — nota 3,0
![Cadastrar nota](auditoria-visual-fiora/notas-cadastrar.png)

| # | Severidade | Problema e diferença | Recomendação |
| --- | --- | --- | --- |
| N1 | Alta | Duas das três abas são só uma frase com link para outra tela. “Cadastrar nota” não cadastra nada (`pages/ModulePage.tsx:60-61`). O usuário dá um clique a mais sem ganhar nada. | Remover as abas redundantes e apontar o menu direto para Acompanhamento. |
| N2 | Média | Três entradas com nomes quase iguais (“Notas fiscais”, “Acompanhamento de Notas Fiscais”, “Captura de Notas Fiscais”). | Simplificar a árvore do módulo. |
| N3 | Média | Em 390 px a aba selecionada “Entradas mensais” fica cortada na borda. | Rolar a lista de abas até a aba ativa. |

### Acompanhamento de notas — nota 6,5
![Acompanhamento](auditoria-visual-fiora/acomp-1440.png)

| # | Severidade | Problema e diferença | Recomendação |
| --- | --- | --- | --- |
| T1 | Média | Grade de categorias com 6 colunas e 5 itens: sobra uma célula vazia (`features/tracking/tracking.css`, `.track-categories`). | `repeat(5, …)` ou preencher. |
| T2 | Média | Tabela apertada: fornecedor em três linhas, “Pago por inferência do Trello” em quatro; em 1366 px a última coluna é cortada. | Larguras mínimas por coluna e rótulos curtos. |
| T3 | Média | Indicadores com ícone em quadrado cheio, visual que o `StatCard` da referência não tem; há três níveis de números antes da tabela. | Usar `StatCard` e recolher os secundários. |
| T4 | Média | Filtros usam `select` e campos de data nativos. | Componentes do sistema. |
| T5 | Baixa | O botão de configurações é só uma engrenagem, isolada ao lado de ações com texto. | Acrescentar rótulo ou agrupar. |
| T6 | Baixa | Ao abrir o diálogo da nota, o “X” já aparece com anel de foco, e tem 16×16 px (`components/ui/dialog.tsx:70`; igual na referência). | Foco inicial no conteúdo e alvo de pelo menos 24 px. ![Nota](auditoria-visual-fiora/dlg-nota.png) |
| T7 | Baixa | Falha: texto solto fora de cartão e a área restante vazia. ![Falha](auditoria-visual-fiora/fail-acomp.png) | Estado de erro padrão. |

A aba Análises é consistente: ![Análises](auditoria-visual-fiora/acomp-analises.png) O celular, com cartões, é a melhor adaptação do sistema: ![390](auditoria-visual-fiora/acomp-390.png)

### Captura de notas — nota 5,0
![Captura](auditoria-visual-fiora/captura-1440.png)

| # | Severidade | Problema e diferença | Recomendação |
| --- | --- | --- | --- |
| C1 | Alta | O rótulo “Chave de acesso da NF-e” encosta na borda superior do cartão; parece cortado (`features/capture/CapturePage.tsx:202`, `sm:pt-1`). | Recuo igual ao das laterais (24 px). |
| C2 | Média | Coluna centrada de `max-w-4xl` sob um título alinhado à esquerda (`CapturePage.tsx:192`). | Alinhar à mesma margem das outras telas. |
| C3 | Média | As cinco etapas flutuam fora de qualquer cartão, em texto muito pequeno, sem conectores. | Componente de etapas com numeração, como a “jornada” da referência. |
| C4 | Baixa | O interruptor é o único controle de cápsula em uma linguagem de cantos quase retos. | Alinhar ao DS ou usar caixa de seleção. |
| C5 | Baixa | O título do cartão foi omitido; o cartão começa direto no campo. | Cabeçalho de seção. |

O erro de validação está bem tratado: ![Erro](auditoria-visual-fiora/captura-erro.png)

### Operacional — nota 4,5
![Operacional](auditoria-visual-fiora/operacional-1440.png)

| # | Severidade | Problema e diferença | Recomendação |
| --- | --- | --- | --- |
| O1 | Alta | A coluna “Separação e conferência” empilha lote, validade, avisos, instruções, campo e botão em largura mínima; ao abrir, uma linha ocupa quase a tela. ![Avisos](auditoria-visual-fiora/op-avisos.png) | Levar a conferência para um painel ou diálogo; na linha, só lote e quantidade de avisos. |
| O2 | Média | Avisos de validade e de contagem aparecem como texto em negrito, sem cor de status nem ícone (`features/operations/SupplyPanel.tsx`). | Alertas com as cores do DS. |
| O3 | Média | “Sem necessidade” quebra no meio da palavra (“necessida/de”) na coluna Sugestão. | Largura mínima e `white-space` adequado. |
| O4 | Média | `select` nativos e `details`/`summary` sem estilo. | Componentes do sistema. |
| O5 | Média | Duas abas são só aviso de indisponível (ver R1). | `EmptyState`. |

### Configurações — nota 5,5
![Configurações](auditoria-visual-fiora/config-1440.png)

| # | Severidade | Problema e diferença | Recomendação |
| --- | --- | --- | --- |
| F1 | Média | Em “Reposição”, o rótulo encosta no fio do título do grupo; as duas colunas ficam desbalanceadas. | Espaço de 16 px após o título e grade equilibrada. |
| F2 | Média | `select`, caixas de seleção e combo com `datalist` nativos (`features/settings/StockProductEditor.tsx:40-64`). | Componentes do sistema. |
| F3 | Média | Em “Conta”, o segundo cartão tem largura diferente do primeiro. | Mesma largura. |
| F4 | Média | Aba “Estoques” é só um aviso (ver R1). | `EmptyState`. |
| F5 | Baixa | “Pasta padrão” e “Signatários” usam hierarquias de título diferentes. ![Documentos](auditoria-visual-fiora/config-docs.png) | Mesmo cabeçalho de seção. |

### Sessão (verificando / erro) — nota 5,0
![Erro de sessão](auditoria-visual-fiora/sessao-erro.png)

| # | Severidade | Problema e diferença | Recomendação |
| --- | --- | --- | --- |
| S1 | Alta | “Tentar novamente” é um `button` sem estilo: parece texto, sem sinal de que é clicável (`auth/SessionProvider.tsx:42`). Marca, mensagem e ação ficam grudadas. | Usar `Button` do sistema, com espaçamento. |

### Acesso negado — nota 3,0
![Acesso negado](auditoria-visual-fiora/noperm-negado.png)

| # | Severidade | Problema e diferença | Recomendação |
| --- | --- | --- | --- |
| X1 | Média | Parágrafo e link soltos, sem cartão, ícone ou botão (`App.tsx:28`). | `EmptyState` com ação. |
| X2 | Baixa | Para perfil sem módulos, a Visão geral fica quase em branco, só com “Acesso aos módulos”. ![Sem permissão](auditoria-visual-fiora/noperm-home.png) | Explicar o motivo e quem pode liberar. |

### Página não encontrada — nota 1,0
![404](auditoria-visual-fiora/404.png)

| # | Severidade | Problema e diferença | Recomendação |
| --- | --- | --- | --- |
| E1 | Alta | HTML cru, colado no canto superior esquerdo, sem casca, sem marca, com link que não parece link (`App.tsx:30`). A referência tem 404 centralizado, com título, explicação e botão. | Tela 404 com o estilo do Fiora. |

## Casca, menus e diálogos

| # | Severidade | Problema | Recomendação |
| --- | --- | --- | --- |
| K1 | Alta | A busca mostra rotas internas como descrição (“/StockAnalysis”, “/FollowingDanfe/Following”) (`components/layout/Sidebar.tsx:32`). A referência mostra descrições humanas. ![Busca](auditoria-visual-fiora/busca-1440.png) | Uma frase por módulo. |
| K2 | Alta | Foco dos botões é um anel de 1 px junto a uma borda escura de 2 px, quase imperceptível, diferente do foco de links (2 px) e campos (`components/ui/button.tsx:7`; a referência tem a mesma classe). Há ainda duas regras globais de foco (`styles/globals.css:18`, `styles/application.css:11`). ![Botão](auditoria-visual-fiora/focus-buscar.png) ![Campo](auditoria-visual-fiora/focus-input.png) | Um único anel de 2 px com afastamento, para todos os controles. |
| K3 | Média | Trilha e sobretítulo dizem “Operações”; o menu diz “Compras”, “Notas fiscais”, “Operacional” (`components/layout/Shell.tsx:113`). | Uma só taxonomia. |
| K4 | Média | Em 1366×768 o menu lateral já precisa rolar e “Recolher menu” some abaixo da dobra. | Compactar ou remover o cartão “Seu sistema, conectado”. |
| K5 | Baixa | O cartão do rodapé repete o link “Configurações”; “Ajuda e navegação” abre a busca (`Sidebar.tsx:188-199`). A referência usa “Status da integração” no cartão. | Remover a duplicidade e nomear pelo que faz. |
| K6 | Baixa | O avatar com seta sugere um menu, mas navega direto para Configurações. | Abrir um menu ou tirar a seta. |
| K7 | Média | `button:disabled` global usa `cursor: wait` e opacidade 0,7, contra `not-allowed` e 0,5 do `Button` (`styles/application.css:8`). | Uma regra só; `wait` apenas durante processamento. |
| K8 | Baixa | O popover de notificações cobre os controles do topo e tem um botão de fechar emoldurado, diferente do “X” dos diálogos. | Padronizar posição e botão de fechar. |

## Problemas recorrentes

1. **R1 — Caixas vazias no lugar de estado vazio.** Cerca de dez abas (`pages/ModulePage.tsx`). Maior causa de aparência inacabada.
2. **R2 — Cabeçalho de página sem descrição.** Só a Visão geral tem; a referência exige em todas (`Shell.tsx:113`).
3. **R3 — Controles nativos misturados.** Três aparências de seleção, além de data, mês, arquivo, caixa de seleção e `details`.
4. **R4 — Estilo de cabeçalho vazando para as linhas** (G1, G2).
5. **R5 — Números sem regra de arredondamento** (H1, I1).
6. **R6 — Status sem cor nem ícone** (D1, D2, O2).
7. **R7 — Excesso de botões contornados**, sem hierarquia entre ação principal e de linha.
8. **R8 — Estados de erro sem espaçamento:** o botão encosta na mensagem e a composição muda de tela para tela.
9. **R9 — Esqueletos com duas cores** (cinza em Visão geral e Análise, bege nas demais; `features/stock/stock.css:93`) e, no Acompanhamento, sem a forma do conteúdo final. ![Cinza](auditoria-visual-fiora/hang-home.png) ![Bege](auditoria-visual-fiora/hang-dados.png)
10. **R10 — Texto e alvos pequenos:** 10–11 px no menu e nos sobretítulos; resumos de 19–23 px de altura; “X” de 16 px; a trilha “Fiora” tem 27×20 px.

## O que está bom

- Paleta, serifada, raios de 2 px, bordas e sombra dura aplicados com coerência nos cartões.
- Abas, banner ilustrado, barra lateral e topo praticamente iguais à referência.
- Nas telas normais a 1440 px não encontrei falha de contraste nem controle sem nome acessível.
- Link “pular para o conteúdo” funciona e, nos 16 passos de teclado testados na Visão geral, havia contorno de foco.
- Não houve rolagem horizontal da página em nenhuma largura testada (o corte de G1 ocorre dentro dos cartões).
- Acompanhamento e a validação da Captura são bons modelos internos.

## Plano de correções

**1. Imediato (risco e percepção)**
1. G1 e G2: limitar o estilo de cabeçalho ao `thead` e permitir quebra do nome (uma correção resolve várias telas).
2. I1 e H1: regra única de casas decimais.
3. D1 e D2: cores e ícones de status e de atenção.

**2. Alto impacto visual**

4. Criar `EmptyState`/estado de erro reutilizáveis e aplicar em R1, A1, A2, P1, R8.
5. Telas 404, sessão e acesso negado (E1, S1, X1).
6. Foco único nos controles (K2) e regra única de desabilitado (K7).
7. Descrições na busca (K1).
8. Recuo da Captura (C1).

**3. Consistência**

9. Padronizar seleção, data, arquivo e caixa de seleção (R3).
10. Descrição em todos os cabeçalhos (R2) e taxonomia única (K3).
11. Anatomia de tabela da referência e ações de linha discretas (I3, I4, D6).
12. Indicadores e cabeçalhos de seção únicos (H3, H4, T3).

**4. Refinamento**

13. Reorganizar Operacional (O1) e a Visão geral (H2); simplificar Notas fiscais (N1, N2).
14. Ajustes de espaçamento, grades, esqueletos, alvos e textos pequenos.

Os itens que alteram o botão `sm` ou o foco também existem na referência; se forem corrigidos no aplicativo, vale registrar a sugestão no `Fiora-Design`.

## O que não foi inspecionado

- **Integração real:** backend, banco, Trello, Autentique e Portal Danfe.
- **Captura depois da consulta:** resultado da nota, editor de atestos, diálogo de assinatura, diálogo de criação de cartão no Trello e seletor de pasta do sistema.
- **Componentes sem rota:** `features/invoices`, `features/purchasing`, empréstimos e registro de erros.
- **`/design-system`:** catálogo apenas de desenvolvimento.
- **Ambientes:** Chrome, Edge, Firefox ou Safari reais, aparelho físico, zoom de 200%, modo de alto contraste, direita para esquerda e leitor de tela.
- **Movimento:** animações e `prefers-reduced-motion` não foram avaliados em execução.
- **Cobertura parcial:** 320 px só teve medição de estouro e duas capturas; contraste foi medido apenas nas telas normais a 1440 px; vazio, erro e carregamento não foram capturados em Itens, Notas fiscais e Captura.
- **Console:** apareceu um aviso do React sobre chaves duplicadas; não identifiquei a origem e ele pode vir dos dados sintéticos.
