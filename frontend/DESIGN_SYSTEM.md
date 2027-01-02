# Fiora Terracota

Comece pelo [Design System oficial](../docs/design/DESIGN_SYSTEM.md) e pelas [capturas do Lovable](../docs/design/references/). O guia abaixo complementa as regras de implementação. A documentação de Fiora Vital registra a identidade anterior.

## Fluxo obrigatório de UI

1. **Consulte o Design System.** Identifique os padrões de navegação, tipografia, cor, espaçamento e estados que se aplicam à tela.
2. **Procure componentes existentes.** Verifique os primitivos, composições, layouts e efeitos em `src/components/` e os usos em `src/features/`.
3. **Consulte os registries quando necessário.** Se faltar uma peça, pesquise no shadcn/ui e no React Bits pelos registries configurados em `components.json`. Avalie API, acessibilidade e dependências antes de incorporar o componente.
4. **Aplique o Impeccable.** Use a skill no contexto de `frontend/` para avaliar a tarefa do usuário, a hierarquia da informação, a legibilidade, a navegação por teclado e o comportamento móvel. As decisões aprovadas do produto orientam a aplicação dessas diretrizes.
5. **Implemente a interface** com os componentes selecionados e os tokens semânticos do projeto.
6. **Teste a rota alterada no Playwright MCP.** Abra a página no Vite local, percorra a tarefa principal com dados fictícios e capture a tela em desktop e celular. Inspecione as imagens e a árvore de acessibilidade. Exercite foco, teclado e os estados relevantes, como vazio, erro e sucesso. Para animações, teste também com movimento reduzido.
7. **Corrija os problemas encontrados** de alinhamento, espaçamento, contraste, legibilidade, hierarquia, rolagem horizontal e interação na interface em desenvolvimento.
8. **Valide novamente.** Repita o percurso e confira as capturas nos tamanhos afetados. Registre a rota, as dimensões, os estados exercitados e o resultado. Se o navegador ou a rota estiver indisponível, registre a validação visual como pendente. Tipagem e build complementam essa verificação.
9. **Documente novos padrões aprovados.** Registre o componente ou token, quando usá-lo e onde encontrar um exemplo. Mantenha as alternativas em avaliação no laboratório.

## Ferramentas locais

O Playwright MCP roda pelo Codex com Chromium headless e perfil isolado. Para reproduzir a configuração em outra máquina de desenvolvimento com Node e npm, execute uma vez no terminal:

```sh
PLAYWRIGHT_SKIP_BROWSER_GC=1 npx -y --package=@playwright/mcp@0.0.86 -c 'playwright install chromium'
codex mcp add playwright -- npx -y @playwright/mcp@0.0.86 --browser chromium --headless --isolated
codex mcp get playwright
```

Confirme que `playwright` aparece em `/mcp` no Codex. Se a sessão já estava aberta e as ferramentas ainda não aparecerem, reabra o cliente. Com `npm run dev` em `frontend/`, use o navegador para abrir a rota da tarefa. Para verificar a instalação isoladamente, abra `http://127.0.0.1:5173/design-system`, abra o diálogo e feche-o com Escape. Redimensione o navegador e confira a tabela, o foco e a seleção das abas. Guarde as capturas localmente.

O Impeccable é uma skill do Codex. Invoque `$impeccable` com a tela e o objetivo da alteração e indique este documento como referência visual. Tanto a skill quanto o servidor de navegador pertencem ao ambiente de desenvolvimento do Codex. [Playwright MCP](https://github.com/microsoft/playwright-mcp) · [Configuração MCP do Codex](https://developers.openai.com/codex/mcp/)

## Abas de página

O padrão obrigatório é o de **Análise de estoque**. Monte `PageTabList` dentro de `Tabs.Root`, informe `label` e a lista `tabs` com pares `id` e `label`, e use cada `id` como `value` do respectivo `Tabs.Content`. A página controla a seleção e o carregamento do painel.

A lista tem fundo suave e rótulos de texto. A aba selecionada usa a superfície de cartão, texto semibold e sombra discreta. Em telas estreitas, a lista tem rolagem horizontal. Preserve a navegação por setas, o foco visível e os tokens do tema ativo. A implementação e os estilos compartilhados ficam em [PageTabList.tsx](src/components/ui/PageTabList.tsx) e [page-tabs.css](src/components/ui/page-tabs.css).

## Caminho de navegação

O `Shell` mostra o caminho em toda tela: as telas por onde a pessoa passou, da mais antiga à atual. Cada uma é um link para o endereço em que ela ficou, com a aba e os filtros. Nenhuma tela monta o próprio caminho. As páginas públicas (`/sobre` e `/privacidade`) usam o mesmo `Breadcrumb` com a volta ao início. Login e troca da senha provisória não têm caminho, porque ainda não há tela para voltar.

- **Regras** em [trail.ts](src/lib/trail.ts). Abrir uma tela que já está no caminho volta até ela, sem repetir. Redirecionamento (`replace`) troca a última parada. O limite é de seis telas, com o Início. Passando disso, sai primeiro a mais antiga entre telas seguidas do mesmo tipo (produto a produto) e, se não houver, a mais antiga depois do Início.
- **Onde fica.** Em `sessionStorage` (`fiora:caminho`), só no navegador, separado por aba e por usuário. Sobrevive a recarregar e some ao fechar a aba ou sair da conta. Nada vai para o servidor.
- **Link direto.** Sem caminho guardado, ele começa pelas telas de cima: a lista em `?voltar=` ou a tela em que a atual se abre.
- **Tela interna nova** (um pedido, um cartão, um mês): dê a ela um endereço próprio e uma linha em `screenFor`, com identificação, nome e tela de cima. Sem isso, ela conta como a tela do menu.
- **Nome que depende dos dados** (produto, pedido, número da NF): chame `useScreenName(nome)` na tela. Nunca passe nome de paciente, porque o caminho fica guardado no navegador.
- **Largura.** A barra mostra as duas últimas telas e a atual. As outras ficam no menu "…" (**Telas anteriores**). Com menos de 560px para o caminho, fica uma anterior. Com menos de 360px, ficam o menu e a volta para a tela anterior. Só nomes longos encurtam, com o texto inteiro em `title`.

Exemplos no catálogo, seção **Caminho de navegação**.

## Indicadores e barras do painel

Padrões criados para o Início e a ficha do produto, ainda em aceite. Os exemplos estão no catálogo (`/design-system`, seções de cartões, **Barras** e **Colunas**), no Início e na ficha.

- **Cartão-atalho.** `StatCard` com `href` vira um link para o que detalha o número: outra tela, já filtrada, ou uma aba ou seção da mesma página. Na mesma página, o destino é um `SectionPanel` com `id`, e quem trata o clique leva o foco ao título (`${id}-title`). `unit` separa a unidade do valor e `tone` (`critical`, `warning`, `regular`) colore o ponto. A cor nunca aparece sozinha: o rótulo e a descrição dizem o estado.
- **Prévia de aba.** Na Visão geral, cada aba é um `.hd-split`: lista de até 8 linhas à esquerda, gráfico que a filtra à direita e **Ver tudo** (com o destino para leitor de tela) no cabeçalho da lista. Busca, filtros e exportação ficam na tela de destino.
- **Barras de uma série.** `components/shared/BarList` desenha barras horizontais finas na primária (`--chart-1`), da mesma linha de base, com o valor na ponta. Use para uma única medida por categoria (produtos por mês, valor por produto). Com `onSelect`, cada linha vira um botão com `aria-pressed` que filtra a tabela, e um novo clique limpa o filtro. Mantenha sempre a tabela ao lado como versão acessível e exportável. Abaixo de 640 px o rótulo fica acima da barra.
- **Faixas de cobertura.** Urgente e atenção usam os tokens de status com ícones diferentes, legenda e texto para leitor de tela.
- **Colunas de uma série.** `components/shared/ColumnChart` desenha colunas finas na primária a partir do zero, com cantos de 2px no topo. Referências (média, nível) são linhas tracejadas com rótulo direto na ponta; a tendência é uma reta sólida na cor do texto. Período em andamento fica claro com contorno tracejado, e "sem registro" é uma faixa clara, nunca zero. Tooltip pelo ponteiro e pelas setas (Home, End, Page Up/Down), com o valor anunciado ao leitor de tela, e a tabela de valores recolhível abaixo. Use para série temporal de uma medida (consumo por mês ou por dia). `note` acrescenta o detalhe do valor ao tooltip e à tabela ("56 de 68 produtos"), e `gap` dá nome à coluna sem valor ("Sem espelho") na legenda, no tooltip e na tabela. Para duas medidas de escalas diferentes, use dois gráficos, um abaixo do outro, nunca dois eixos. Exemplos no catálogo, seção **Colunas**.
- **Projeção de estoque.** `features/product/ProjectionChart`: uma linha na primária com área clara, o nível de 15 dias tracejado e rotulado, a ruptura como linha vertical em `--destructive` com o rótulo "Acaba em…", chegadas (triângulo cheio) e vencimentos (triângulo vazado) na linha, legenda e tabela de eventos. Abaixo de 560 px os rótulos das chegadas saem (o tooltip e a tabela continuam).
- **Nome do produto como link.** `ItemName` leva à ficha do produto. O sublinhado usa `--border` e ganha a primária no hover e no foco; o foco tem contorno de 2px. Use `link={false}` quando o código não for do cadastro (produto de nota ainda não lançado, dados de demonstração).
- **Escolha segmentada.** `components/shared/SegmentedChoice` mostra de duas a quatro opções lado a lado, com uma só marcada. É feita de botões de opção nativos: Tab entra no grupo e as setas trocam a escolha. A opção marcada usa a primária, como o filtro ligado (`Button` `secondary` com `aria-pressed`), e o grupo tem a borda de 2px dos botões. `size="sm"` serve para linhas de lista. Abaixo de 640 px, as opções dividem a largura e ganham 40px de altura para o toque. Sem valor, nada fica marcado. Use para gravar uma escolha (tipo do produto em Configurações → Tipos de produto). Para ligar e desligar filtros, continue com os botões `aria-pressed`. Exemplo no catálogo, seção **Escolha segmentada**.
- **Lista de separação.** Na tela Reposição (`features/replenishment`), o celular mostra um cartão por produto, com alvos de 40px, e o computador mostra uma tabela por solicitação, com as mesmas larguras de coluna em todos os blocos. No computador, os cartões formam uma grade de colunas de 26rem. Os lotes seguem a ordem FEFO, e o primeiro tem a borda na cor do texto. A quantidade a pedir tem fundo claro de acento. A parte marcada fica com o fundo de status regular e o ícone de pacote conferido. Quando a ação troca o botão (marcar, desfazer, ajustar), o foco passa para o controle que aparece no mesmo cartão ou linha. Abaixo de 44rem, a tabela vira cartões, como as do estoque: quantidade e situação lado a lado e os lotes na largura toda.
- **Nível por faixa.** Nos indicadores da Reposição, cada tipo de produto num estoque tem uma barra fina (8px) dividida pelas faixas, da pior para a melhor: sem saldo (`--destructive`), crítico, abaixo da meta e na meta (tokens de status), com 2px de superfície entre as partes. A legenda fica acima das barras, e a linha de números embaixo de cada barra repete as quantidades por extenso, que também vão no `aria-label` da barra. Assim a cor nunca é a única pista, inclusive para quem não distingue vermelho, âmbar e verde. "Sem consumo" fica fora da barra e aparece só no texto. Use para a composição de um total por estado; para comparar quantidades entre categorias, use `BarList`.
- **Avisos por bloco.** Na aba Avisos da Reposição, cada aviso forma um bloco com o cabeçalho dos grupos de solicitação (índice, sobretítulo, título e contagem). Abaixo vêm uma frase com a regra e a tabela Produto, Estoque e detalhe. O bloco que afeta o paciente (lote vencido) vem primeiro, com o índice "!" em fundo crítico claro, e não usa humor. Os cartões de indicador no topo levam ao bloco e passam o foco para o título, como os atalhos do Início. O detalhe diz o que aconteceu (lote, quantidade, data) e o que fazer, e o lote citado no texto desce inteiro para a linha seguinte (`.rp-batch`), sem quebrar no hífen.
- **Cobertura escolhida na hora.** No pedido do 1059, `SegmentedChoice` traz os prazos comuns, e um formulário curto ao lado (**Outro prazo** e **Calcular**) aceita qualquer valor válido. A escolha aparece na hora, o painel fica com `aria-busy` até o novo cálculo chegar, e o foco continua no controle usado. Se o cálculo falhar, a escolha volta à anterior.
