# Capturas da revisão final da tarefa noturna

Capturas da Fase 5 do [prompt noturno](../../../PROMPT_FIORA_NOITE.md). As decisões estão em [decisões da tarefa noturna](../../decisoes-noite.md#fase-5--revisão-final).

## Como foram geradas

- **Dados sintéticos.** A API foi interceptada com `frontend/tests/fixtures.mjs` e com dados de teste complementares: consumo, indicadores, pedidos, OCs e uma ficha sem dados. Os códigos e nomes são inventados (000123 "Ampola de teste 10 mg/2 mL (M)", 000124 "… fabricante A" etc.). Nenhuma tela foi aberta com API ou banco reais.
- **Navegador.** Chromium pré-instalado, sem o MCP do Playwright, que não abriu neste ambiente. Configuração: escala 1, pt-BR, fuso America/Sao_Paulo e movimento reduzido. Larguras: 1440×900 e 390×844.
- **Página inteira.** A janela é esticada até a altura do documento, porque a captura `fullPage` do Chromium apaga o menu lateral fixo.
- **Conferência.** Em cada tela foram conferidos a rolagem horizontal (nenhuma) e o console. O console ficou limpo, exceto os 404 e 500 esperados nos estados de erro e de código inexistente.
- **Compressão.** Os PNGs foram recomprimidos sem perda, com os pixels conferidos.

## Telas (1440 e 390 px)

| Arquivos | Rota | O que conferir |
| --- | --- | --- |
| `inicio-1440`, `inicio-390` | `/Home` | Faixa de KPIs, críticos (< 15 dias, urgente < 7), ruptura em 6 meses, baixo giro e transferências |
| `ficha-mestre-1440`, `ficha-mestre-390` | `/Estoque/Produto/000123` | Estado com ícone e rótulo, indicadores, alertas, projeção com pedidos e nível de 15 dias |
| `ficha-filho-1440`, `ficha-filho-390` | `/Estoque/Produto/000124` | O código do filho abre o mestre, com o aviso "filho deste mestre" e a linha destacada na aba Família |
| `itens-1440`, `itens-390` | `/Estoque/Itens` | Produtos com consumo; o nome leva à ficha; variação em percentual com 1 casa |
| `analise-1440`, `analise-390` | `/StockAnalysis` | Aba Consumo |
| `analise-locais-1440` | `/StockAnalysis`, aba Cobertura por local | Cobertura em dias inteiros ("8 dias", "—" sem consumo) |
| `analise-transferencias-1440` | `/StockAnalysis`, aba Transferências | Sugestões calculadas pelo painel |
| `pedidos-1440`, `pedidos-390` | `/PedidoCompras` | Pedidos em revisão |
| `pedido-revisao-1440`, `pedido-revisao-390` | `/PedidoCompras`, pedido PED-0045 | Etapas, linhas e setores do pedido |
| `ocs-1440` | `/PedidoCompras`, aba Ordens de compra | Ordens de compra abertas |

## Estados (1440 px, salvo indicação)

| Arquivo | Estado |
| --- | --- |
| `inicio-carregando-1440` | Skeleton do painel |
| `inicio-erro-1440` | Falha do painel (500), com "Tentar de novo" |
| `inicio-vazio-1440` | Painel sem críticos, rupturas, baixo giro nem transferências |
| `ficha-carregando-1440` | Skeleton da ficha |
| `ficha-erro-1440` | Falha da ficha (500) |
| `ficha-nao-encontrada-1440`, `ficha-nao-encontrada-390` | Código inexistente (404), com o lembrete dos zeros à esquerda |
| `ficha-busca-inicial-1440` | `/Estoque/Produto` sem código: só a busca |
| `ficha-sem-dados-1440` e `ficha-sem-dados-consumo`, `-estoque`, `-compras`, `-familia` | Produto sem consumo, estoque, compras nem família, aba por aba |
| `itens-vazio-1440` | Itens em estoque sem consumo importado |
| `analise-erro-1440` | Falha da consulta de consumo (500) |
| `pedidos-vazio-1440` | Nenhum pedido em revisão |
| `pedidos-erro-1440` | Falha da consulta de pedidos (500) |

## Teclado (1440 px)

| Arquivo | Interação |
| --- | --- |
| `teclado-inicio-kpi-1440` | Tab chega aos cartões de KPI; Enter leva o foco ao título do bloco |
| `teclado-ficha-busca-1440` | Busca com setas (`aria-activedescendant`); o primeiro Escape fecha a lista e o segundo limpa o campo |
| `teclado-ficha-grafico-1440` | Abas trocam com as setas; no gráfico de consumo, End e as setas movem o cursor com dica, e Escape esconde a dica |
| `teclado-ficha-dialogo-1440` | Diálogo de desvínculo aberto com Enter; Escape fecha e devolve o foco ao botão |

Também foi conferido o foco em Itens em estoque: ao trocar para "Posição de estoque" com a seta, o foco permanece na aba.
