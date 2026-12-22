---
name: design-system
description: Padrões visuais obrigatórios do Fiora (identidade Terracota, vinda do repositório do Lovable) - tokens, cabeçalho de página, botões, abas, tabelas, filtros, formatação de números e siglas de unidade. Use em toda tela, componente ou texto numérico criado ou alterado em frontend/, inclusive em pedidos pequenos como "adiciona um botão", "coloca um filtro", "mostra a quantidade" ou "arruma o título", mesmo que não citem design. Tem prioridade sobre qualquer outra skill de design.
---

# Design system do Fiora

O Fiora é usado o dia inteiro por quem compra, separa e confere estoque de hospital. Cada tela precisa responder rápido, com o mesmo título, os mesmos botões e os mesmos números da anterior. Por isso a regra central é **reutilizar**: antes de criar uma peça, procure em `frontend/src/components/` e no catálogo `/design-system` (`npm run dev`).

Caminhos relativos a `frontend/src/`, salvo indicação.

## Prioridade

1. Esta skill.
2. `docs/design/DESIGN_SYSTEM.md` e `frontend/DESIGN_SYSTEM.md`: detalhe de cada componente e gráfico.
3. `fiora-ui`: fluxo de trabalho e validação no navegador.
4. `frontend-design`: só hierarquia e layout. Ignore as sugestões dela de fonte, cor ou estilo novo.

Textos seguem a skill `microcopy-fiora`. Ao terminar, revise os arquivos alterados com `web-design-guidelines`.

Um componente pode ganhar variante ou mudar de desenho quando a tarefa pedir, desde que use os tokens abaixo. Mudar token, fonte ou paleta exige autorização do usuário.

## 1. Tokens

Fonte: `styles/tokens.css`. Use sempre o nome semântico (`bg-card`, `var(--border)`), nunca o hexadecimal: a cor muda em um lugar só.

| Token | Cor | Uso |
| --- | --- | --- |
| `primary` | #853D29 | Identidade, seleção, links, gráficos de uma série |
| `accent` | #F4C98C | Ação principal |
| `background` / `card` | #FAF4EB / #FFFCF6 | Fundo da página / superfície de leitura |
| `foreground` | #362821 | Texto, borda estrutural, sombra |
| `muted` / `muted-foreground` | #F2E4D4 / #705748 | Cabeçalho de tabela e abas / texto secundário |
| `border` / `input` | #DCCAB9 / #947D6A | Divisória interna / contorno de campo |
| `destructive` | #9A2347 | Excluir, cancelar, erro |
| `status-critical` | #DC2626 em #FEE2E2 | Crítico |
| `status-warning` | #D97706 em #FEF3C7 | Atenção |
| `status-regular` | #059669 em #D1FAE5 | Regular |

As cores de status só aparecem em estado real do dado e sempre com texto ou ícone, porque nem todo mundo distingue vermelho de verde.

**Tipografia.** Georgia em tudo; Courier New (`font-mono`) só em código técnico.

| Papel | Tamanho |
| --- | --- |
| Título da página (`h1`) | 34px (36 em tela larga, 29 no celular) |
| Título de painel (`h2`) | 21px (19 abaixo de 1100px) |
| Número de card | 36px |
| Leitura e tabela | 13 a 15px |
| Apoio | 11 a 12px |
| Sobretítulo (`eyebrow`) | 10px, caixa alta, espaçamento de 1,7px |

Números em tabela e card usam algarismos tabulares (`.numeric`, `.stat-value`).

**Espaço e forma**

| Item | Medida |
| --- | --- |
| Margem do conteúdo | 32px, largura máxima de 1660px |
| Abaixo do cabeçalho / das abas | 27px / 24px |
| Entre cards | 17px |
| Interior de painel e de célula | 20px na horizontal, 12px na vertical da célula |
| Borda e raio estruturais | 2px e 2px |
| Raio de campo | 7px |
| Sombra rígida | `--shadow-brutal-sm`, `-md`, `-lg` (2, 4 e 6px) |
| Transição | `--transition-fast` (140ms), com `prefers-reduced-motion` |
| Quebras | 1500, 1100, 850 e 640px |

## 2. Cabeçalho de página

Toda tela principal usa `PageHeader` (`components/fiora/shared.tsx`) e tem um único `h1`.

```tsx
// O Shell já escreve o PageHeader das telas do menu. A tela só preenche o espaço dos botões:
import { PageActions } from '@/components/layout/PageActions'

<PageActions>
  <Button onClick={novo}><Plus aria-hidden="true" />Novo pedido</Button>
</PageActions>
```

Só a Visão Geral e a Ficha do Produto (`ownHeader` no `Shell`) escrevem o próprio `<PageHeader eyebrow title description>`.

O componente e as medidas são os do repositório do Lovable: não mude um sem o outro.

- **Os três textos são obrigatórios** e ficam em `modules.ts`, junto da rota.
- **`eyebrow`**: a área, em caixa alta ("CONTROLE DE SUPRIMENTOS"). **`title`**: o mesmo nome do menu; em página de detalhe, o nome do registro.
- **`description`**: uma linha, com até 12 palavras, sobre o que se resolve na tela. Em página de detalhe, o que identifica o registro ("Código 01234 · CP · Antibiótico"). Instrução de uso não entra ali.
- **Ações** (`children`): à direita do título, uma embaixo da outra, com no máximo uma principal.
- `components/layout/Shell.tsx` já monta o cabeçalho das telas sem cabeçalho próprio. Confira antes de adicionar outro, para não duplicar o `h1`.

### Banner com contraste

A Visão geral abre com o banner terracota do Lovable, `PageBanner` (`components/fiora/page-banner.tsx`), logo abaixo do `PageHeader`. Ele faz parte da identidade: não o remova para ganhar espaço. O `h1` continua no `PageHeader`; o título do banner é `h2`, e cabe no máximo um botão. Em tela de trabalho (tabela, separação, formulário) não use banner, a não ser que o usuário peça.

Dentro da página, cada bloco é um `SectionPanel`, e cada indicador é um `StatCard`.

## 3. Botões

`components/ui/button.tsx`. Todo botão sólido tem borda escura de 2px: é parte da identidade.

| Variante | Aparência | Quando usar |
| --- | --- | --- |
| `default` (**primária**) | Âmbar | A ação principal da tela ou do diálogo. Uma por área: "Novo pedido", "Salvar" |
| `outline` | Fundo claro | Ações secundárias: exportar, limpar filtros, paginação, cancelar |
| `secondary` | Terracota | Filtro ou opção ligada, com `aria-pressed` |
| `ghost` | Sem borda | Ação repetida em linha de tabela e botão só de ícone |
| `destructive` | Vinho | Confirmar algo que não se desfaz, dentro de diálogo |
| `link` | Texto | Navegação no meio de um texto |

- **Tamanho:** `default` (36px) no cabeçalho e em formulários; `sm` (32px) em tabelas e barras de filtro.
- **Texto:** verbo + objeto, até 3 palavras. Botão só de ícone precisa de `aria-label`.
- **Navegação é link:** use `<Button asChild><Link …/></Button>`, para abrir em nova aba e aparecer certo no leitor de tela.
- **Durante o envio:** desabilite o botão e mantenha o texto dizendo o que acontece ("Salvando…").

## 4. Abas

Modelo: Ficha do Produto (`features/product/ProductSheetPage.tsx`). Use `PageTabList` dentro de `Tabs.Root`; não crie outra lista de abas.

```tsx
<Tabs.Root value={tab} onValueChange={change}>
  <PageTabList label="Seções da ficha do produto" tabs={tabs} />
  <Tabs.Content value="resumo">…</Tabs.Content>
</Tabs.Root>
```

- **Rótulo** de 1 a 3 palavras, sem ícone. A primeira aba é a mais usada e abre por padrão.
- **Estado na URL** (`?aba=`), para o link, o "voltar" e o recarregar caírem na mesma aba. A aba padrão fica sem parâmetro; valor desconhecido abre a padrão.
- **Carregamento** na primeira visita à aba, para a tela abrir rápido.
- Aba separa assuntos. Para recortar a mesma lista, use filtro.

## 5. Tabelas e filtros

| Peça | Componente |
| --- | --- |
| Painel | `SectionPanel` |
| Tabela | `Table` (`features/stock/presentation.tsx`); `numeric` alinha colunas de número à direita |
| Nome do produto | `ItemName`: nome com link para a Ficha e código abaixo |
| Busca | `SearchField` (`features/home-dashboard/parts.tsx`) |
| Seleção | `StockSelect` (`features/stock/StockSelect.tsx`) |
| Rodapé | `TableFooter`: total, paginação e exportação |
| Escolha de 2 a 4 opções | `SegmentedChoice` |
| Situação do estoque | `StockStatus` (`features/product/status.tsx`); `size="sm"` em tabela |

**Tabela**
- A primeira coluna identifica a linha (`<th scope="row">`). Sem colunas repetidas: código vai sob o nome e unidade vai junto da quantidade.
- 15 linhas por página. Se a lista pode ser o catálogo inteiro, busca, filtro e paginação acontecem no servidor.
- Lista de cadastro em Configurações chega de 40 em 40, com `More` (`features/settings/SettingsParts.tsx`): "Mostrando 40 de 1.234." e **Mostrar mais**. Contagens e ações em lote valem para a lista toda, não só para o que está na tela. Para abrir um produto direto, use `ProductSearch`.
- No celular, a linha vira cartão ou a tabela rola de lado. Não esconda coluna operacional.
- Código de produto é texto: `01234` nunca perde o zero.

**Filtros**
- Ordem: busca, seleções, "Limpar filtros" (só com filtro ativo). Ficam entre o título do painel e a tabela.
- Todos se combinam. Mudar um deles volta para a página 1.
- O estado fica na URL, para sobreviver à ida à Ficha e ao recarregar. Modelo: Itens em estoque (`lib/stockFilters.ts` e `features/stock-items/`). O caminho de navegação mostra os filtros ligados, e `ItemName` já leva a volta para a lista.
- Período: `components/shared/PeriodFilter`, com o limite conferido também na API (`lib/period.ts`).
- Muitos filtros: deixe à vista os quatro mais usados e guarde o resto em "Mais filtros". Os ligados viram etiquetas que se tiram com um clique.
- A primeira opção é sempre "Todos" ou "Todas as…", e cada filtro tem rótulo acessível.
- Link "Ver tudo" abre a tela de destino já filtrada.

**Estados.** Toda tela trata os quatro:
- **Carregando:** `Skeleton` no formato do conteúdo.
- **Vazio:** diz por que está vazio e o próximo passo. Vazio por filtro é diferente de vazio de verdade.
- **Erro:** o que houve e um botão para tentar de novo, mantendo os últimos dados se existirem.
- **Sem dado:** "—" ou "Sem registro", nunca zero. Zero é uma informação; ausência é outra.

Sem humor quando o texto trata de estoque crítico, validade, dinheiro, nota fiscal, exclusão ou acesso.

## 6. Números

Use `lib/format.ts`. Não chame `toLocaleString`, `toFixed` ou `Intl.NumberFormat` na tela: foi assim que surgiram formatos diferentes para o mesmo número. Formatar é só exibição; o valor enviado à API e o exportado para planilha mantêm a precisão.

| Dado | Regra | Exemplo | Função |
| --- | --- | --- | --- |
| Quantidade | Inteiro com milhar | 1.250 CP | `quantity` |
| Quantidade em ML, L ou KG abaixo de 10 | Até 1 casa | 0,5 L | `quantity` |
| Fração de unidade contável abaixo de 1 | Até 1 casa, para não virar zero | 0,5 CP | `quantity` |
| Média por dia ou mês | Até 1 casa; positivo mínimo vira "< 0,1" | 12,4 CP | `rate` |
| Dinheiro | 2 casas | R$ 1.234,50 | `money` |
| Preço unitário abaixo de R$ 0,10 | Até 4 casas | R$ 0,0375 | `unitPrice` |
| Percentual | Até 1 casa | 12,5% | `percent` |
| Dias de cobertura | Inteiro, sem arredondar para cima; acima de 365, "> 1 ano" | 14 dias | `days` |
| Contagem de registros | Inteiro com milhar | 1.250 · 3 lotes | `count` · `plural` |
| Quantidade em card, a partir de 10 mil | Abreviado, até 1 casa | 12,4 mil · 1,2 mi | `countCompact` |
| Dinheiro em card, a partir de 10 mil | Abreviado, até 1 casa | R$ 12,4 mil | `moneyCompact` |

Em célula, card ou texto JSX use `<Quantity value unit />` e `<Rate value unit />` (`components/shared/Quantity.tsx`): já trazem a sigla com tooltip e, quando a tela arredonda, o valor exato em `title`. As funções ficam para `aria-label`, `title` e texto corrido.

- A cobertura é truncada de propósito: 14,6 dias ainda é crítico quando o limite é 15.
- Número abreviado só em card e eixo de gráfico, com o valor exato em `title`. Em tabela, sempre o valor completo.
- Data: `dd/mm/aaaa` (`date`). Data e hora: `stamp`, sempre no horário de Brasília.

## 7. Unidades de medida

O banco traz a mesma unidade escrita de vários jeitos ("COMPRIMIDO", "COMPRIMI DO", "COMPRIDO"). Mostre sempre a sigla, com a descrição completa em tooltip, por meio de `lib/units.ts`, fonte única do mapa: `<Unit unit />` em JSX, `unitLabel(unit)` em texto e na exportação.

| Sigla | Descrição | Sigla | Descrição |
| --- | --- | --- | --- |
| UN | Unidade | PCT | Pacote |
| CP | Comprimido | ENV | Envelope |
| CAPS | Cápsula | BOLSA | Bolsa |
| AMP | Ampola | TB | Tubo ou bisnaga |
| FA | Frasco-ampola | RL | Rolo |
| FR | Frasco | GL | Galão |
| CX | Caixa | PAR | Par |
| PC | Peça | SER | Seringa |
| KIT | Kit | JG, CJ | Jogo, conjunto |
| BL | Blister | SACHE | Sachê |
| LATA, POTE | Lata, pote | FD, RESMA, DZ | Fardo, resma, dúzia |
| ML, L | Mililitro, litro | G, KG, M | Grama, quilograma, metro |

- A comparação ignora caixa, acento, espaço e ponto. Erro de digitação só é tolerado em palavra longa: entre siglas curtas, uma letra separa AMP de CAP. Peso, volume e comprimento só valem na grafia exata.
- Unidade desconhecida aparece como veio e entra na lista de não mapeadas (Atualização de dados → Situação). Não adivinhe: trocar a unidade muda o significado da quantidade.
- É só exibição. O banco, a API e os cálculos continuam com o valor original; a equivalência usada nas contas fica em `backend/Models/Analytics/FamilyMatching.cs`.

## 8. Vocabulário e densidade

- Na interface, a compra se chama **Solicitação de Compras (SC)**: por extenso no título, "SC" no restante. Não escreva "Ordem de Compra" nem "OC".
- Cada informação aparece uma vez por tela. Explicação tem no máximo uma linha; regra de cálculo vai no diálogo "Sobre os dados".
- Antes de incluir texto, coluna ou indicador, pergunte que decisão ele ajuda a tomar. Se nenhuma, deixe fora.

## Conferência final

- [ ] Um `h1`, vindo de `PageHeader`, e no máximo um botão `default` por área
- [ ] Nenhuma cor, fonte, sombra ou raio fora dos tokens
- [ ] Números por `lib/format.ts` e unidades por `lib/units.ts`
- [ ] Aba e filtros na URL; recarregar e voltar mantêm a tela
- [ ] Carregando, vazio, erro e sem dado tratados
- [ ] Teclado, foco visível e 390, 1366, 1440 e 1920px conferidos no navegador, só com dados fictícios
- [ ] Componente reutilizável novo incluído em `/design-system`
- [ ] `npm run lint`, `npm run typecheck` e `npm run build` passam
