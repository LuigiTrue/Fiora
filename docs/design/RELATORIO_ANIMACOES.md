# Oportunidades de animação no Fiora (13/12/2026)

Análise de código com `find-animation-opportunities`. A tabela descreve o estado anterior; a situação da implementação está no fim. Caminhos relativos a `frontend/src/`.

`EASE` = `cubic-bezier(0.23, 1, 0.32, 1)`; `DRAWER` = `cubic-bezier(0.32, 0.72, 0, 1)`. O projeto só tem `--transition-fast: 140ms ease`; criar tokens de curva depende de autorização.

Em todos os itens, o movimento fica dentro de `@media (prefers-reduced-motion: no-preference)`. A regra global de `styles/globals.css:256` já zera as durações para quem pede movimento reduzido, então não há versão suavizada sem mudar essa regra.

## Opções

| # | Local | Hoje | Objetivo | Frequência | Movimento sugerido |
| --- | --- | --- | --- | --- | --- |
| 1 | Painéis laterais: `features/stock/StockItems.tsx:18`, `features/invoices/InvoicesPage.tsx:104`, `features/purchasing/OrderReview.tsx:25`, `features/settings/SettingsParts.tsx:21` (`.stk-sheet`, `.stk-overlay`) | Painel e fundo surgem e somem de uma vez | Consistência espacial | Dezenas por dia | Entrada: `opacity 0→1`, `translateX(24px)→0`, 180ms `DRAWER`; saída 120ms `EASE`. Fundo: só opacidade, 140ms e 120ms. Via `data-state` do Radix |
| 2 | Menu no celular: `styles/globals.css:212,266`, `components/layout/Sidebar.tsx:81` | O menu desliza ao abrir, mas `visibility: hidden` o esconde na hora ao fechar; o fundo escuro surge de uma vez | Consistência espacial | Ocasional | Fechado: `transition: transform 200ms DRAWER, visibility 0s linear 200ms`; aberto: `visibility 0s`. Fundo: `@starting-style { opacity: 0 }`, `opacity 160ms EASE` (só entrada) |
| 3 | Sucesso da captura: `features/capture/CaptureResult.tsx:47` | “PDF e XML salvos” troca de texto sem destaque | Retorno | Dezenas por dia | Só o ícone: `opacity 0→1`, `scale(0.9)→1`, 140ms `EASE`, apenas quando o estado muda durante o uso, não ao reabrir um resultado |
| 4 | Botões `ghost`: `components/ui/button.tsx:17` (navegação de página, zoom, desfazer no editor de atesto) | Sem resposta ao pressionar, ao contrário dos demais botões | Retorno | Dezenas por dia | `:active:not(:disabled) { transform: translate(1px,1px) }`, `transition: transform 100ms EASE`, igual ao padrão da identidade |
| 5 | Filtros avançados: `features/tracking/TrackingPage.tsx:179` | O cartão aparece e empurra o conteúdo de repente | Evitar mudança brusca | Ocasional | Só entrada, via `@starting-style`: `opacity 0→1`, `translateY(-4px)→0`, 150ms `EASE`. Sem animar altura |
| 6 | Envio para assinatura: `features/capture/signing/SigningDialog.tsx:166` | O formulário é substituído pelo comprovante de uma vez | Indicação de estado | Ocasional | Comprovante: `opacity 0→1`, `scale(0.97)→1`, 200ms `EASE` |
| 7 | Resultado da importação: `features/imports/ImportPanel.tsx:162-165` | Acompanhamento some e mensagens e problemas aparecem de uma vez | Evitar mudança brusca | Rara (mensal) | Mensagem e lista de problemas: só `opacity 0→1`, 150ms `EASE`, via `@starting-style` |

Ressalva do item 1: em `InvoicesPage.tsx:104` o painel é desmontado assim que a nota é desmarcada, então a saída só anima se o conteúdo for mantido até o fim.

## Pacotes para escolher

- **A, o essencial:** itens 1 e 2.
- **B, retorno ao operador:** A mais 3 e 4.
- **C, completo:** todos os sete.

Recomendação: começar por A.

## Descartados

| Candidato | Motivo |
| --- | --- |
| Troca de rotas e de abas | Navegação central, repetida o dia todo |
| Entrada de tabelas, indicadores e gráficos (inclui `HistoryPlot` e contadores) | Dado que a pessoa está lendo |
| Entrada escalonada de linhas e cartões | Telas operacionais de uso frequente; atrasaria a leitura |
| Abrir “Conferir produto” em cada linha (`features/operations/SupplyPanel.tsx:60`) | Uso repetido em lista densa |
| Troca de Skeleton pelo conteúdo | Atrasaria dados já disponíveis |

## Fora do escopo desta busca (vale revisar com `improve-animations`)

- A busca aberta pela tecla `/` (`components/layout/Sidebar.tsx:248`) usa o Dialog animado. Ação de teclado não deveria animar.
- `components/ui/button.tsx:7` declara `transition-all`.
- `styles/globals.css:27,58` anima `width` e `margin-left` ao recolher o menu, o que recalcula o layout.
- `CountUp`, `BranchedMenu`, `MagicBento`, `Particles`, `BrandParticles` e `LogisticsFlow` não são usados pelas telas da aplicação.

## Conclusão

O Fiora precisa de pouca animação e já está perto do adequado: diálogos, seleções, notificações e login têm movimento. A maior lacuna são os painéis laterais, que aparecem sem transição em quatro áreas.

## Implementação (13/12/2026)

Os sete itens foram implementados.

- **Conferidos no navegador com dados sintéticos:** 1 (Estoque, Notas fiscais, Compras, Configurações), 2, 4 (botão de mostrar senha) e 5.
- **Sem conferência no fluxo:** 3, 6 e 7 dependem de captura, assinatura e importação. Passaram por tipos e build, e as regras de estilo aparecem no CSS compilado.

Ajustes em relação à proposta:

- Item 1: `InvoicesPage.tsx` passou a manter a nota até o fim da saída.
- Item 3: a tela monta já concluída depois do editor de atestos, então o ícone anima na montagem, exceto em nota reaberta de uma pasta.
- Item 6: o comprovante anima só quando o envio é confirmado com o diálogo aberto.

## Revisão de movimento (13/12/2026)

Correções da revisão com `better-motion`:

- Aberturas e fechamentos de diálogos, painéis laterais, seletores, histórico recolhível e notificações passaram de keyframes para transições, que retomam do ponto atual quando o usuário inverte no meio. A animação vazia `fv-exit-hold`, em `styles/globals.css`, apenas segura a desmontagem do Radix até a saída terminar.
- Busca aberta por `/` (`fv-dialog-instant`) e seletores de filtro abrem sem animação; só o fechamento anima.
- Diálogo entra de escala 0,98 e sai para 0,99 em 150ms. Saídas usam `ease-out`. Aviso no canto inferior entra por baixo.
- Com movimento reduzido, animações infinitas param após uma repetição e o giro de sincronização é desligado.
- Menu recolhível não anima mais largura e margem. `transition-all` do botão virou uma lista de propriedades.
- Skeletons usam um único pulso linear, em `components/ui/skeleton.css`.

Conferido no navegador com dados sintéticos: painel lateral (com inversão), diálogo, busca por `/`, seletor, central de notificações, skeleton e limite de repetição. Não conferidos: histórico recolhível (sem dados na demonstração), aviso no canto inferior e giro de sincronização.
