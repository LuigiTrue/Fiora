> **Histórico de Fiora Vital.** Para a interface atual siga o [Design System Terracota](../../../docs/design/DESIGN_SYSTEM.md).

# Identidade visual Fiora Vital

Fiora Vital é uma plataforma de **Inteligência Logística Hospitalar**. O slogan é **Precisão em cada operação.** O tom institucional é sóbrio, organizado e direto. Use o descritor nas apresentações da marca e o slogan na entrada do sistema. Nas áreas operacionais, priorize o nome da tarefa, os dados e a ação disponível.

A [prancha de aplicação](aplicacoes.png) orienta as versões positiva e negativa. O [manual visual fornecido](manual.png) é a referência de forma, proporções e redução.

## Cor e tipografia

| Token CSS institucional | Cor | Função |
| --- | --- | --- |
| `--brand-primary` | `#0B2E3B` | Petróleo, fundo institucional e tinta principal |
| `--brand-secondary` | `#0FA9A3` | Turquesa, módulos e ações em destaque |
| `--brand-accent` | `#5ED3C5` | Luz do símbolo e destaque em fundo escuro |
| `--brand-neutral` | `#D6E6EA` | Divisórias claras |
| `--brand-base` | `#F6FAFB` | Fundo claro e tinta da marca negativa |

A fonte dos valores é [palette.json](../../src/brand/palette.json). [appearance.ts](../../src/brand/appearance.ts) disponibiliza essas cores institucionais. [tokens.css](../../src/styles/tokens.css) expõe as variáveis aos componentes. Escolha fundo, texto, superfície, borda, ação e foco pelo papel semântico. Crítico, atenção e regular conservam a codificação operacional e o rótulo textual.

| Uso | Família e peso |
| --- | --- |
| Logotipo, títulos, navegação e slogan | Montserrat Semibold 600 |
| Indicador e valor de destaque | Inter Semibold 600 |
| Subtítulo e rótulo | Inter Medium 500 |
| Corpo, tabela, descrição | Inter Regular 400 |

As duas fontes variáveis usam o subconjunto latino hospedado no frontend. A assinatura SVG possui lettering em contornos. Aplique `font-variant-numeric: tabular-nums` a quantidades, indicadores e valores financeiros alinhados.

## Assinaturas e redução

A matriz oficial do símbolo é o [SVG fornecido da Fiora Vital](../../public/brand/fiora-vital-icon.svg). Seus quatro módulos compartilham o mesmo contorno, rotacionado em torno do centro. O favicon e o ícone do aplicativo usam o original com fundo transparente. Use as [artes vetoriais](../../public/brand/) na proporção nativa. Preserve contornos, orientações, intervalos e gradientes. Use a arte positiva em fundo claro e a negativa em fundo escuro. Para impressão em uma cor, escolha uma variante `mono`. Mantenha a marca sobre uma área uniforme, inclusive nas paletas alternativas.

A prancha define **X como a altura do símbolo**. Na composição horizontal, a margem lateral de proteção ilustrada é aproximadamente ½ X e a vertical aproximadamente ⅓ X. Meça a partir do contorno visível da assinatura. Reserve essa área em peças institucionais e mantenha controles e texto fora dela.

| Aplicação | Variante | Mínimo do manual |
| --- | --- | --- |
| Cabeçalho impresso e navegação expandida | Horizontal compacta, sem descritor | 120 px de largura digital |
| Login e apresentação | Horizontal com descritor | Ampliar até que o descritor seja legível |
| Impresso | Assinatura vertical | 35 mm de largura |
| Navegação recolhida, favicon | Símbolo isolado | 16 px de largura |

Em [Brand.tsx](../../src/brand/Brand.tsx), `<Brand />` seleciona a assinatura compacta positiva, `<Brand symbol />` seleciona o símbolo e `<Brand full inverse />` seleciona a assinatura completa para um fundo institucional escuro. A tela de sessão usa a assinatura compacta sobre a base clara. A apresentação impressa usa a versão positiva. Os SVGs podem ser utilizados fora do navegador.

No login, o painel de partículas usa as cores institucionais e atenua o efeito atrás da assinatura. O menu lateral usa fundo sólido, sem partículas. Login e sidebar usam a versão negativa da assinatura sobre o petróleo `#06303E` do template. As superfícies de dados e os formulários usam o tema claro. Com movimento reduzido, as partículas ficam estáticas.

O [gerador](../../scripts/brand/generate.mjs) combina o SVG oficial com os contornos do lettering e a paleta institucional. Execute `node scripts/brand/generate.mjs` em `frontend/` após atualizar a arte-matriz. As referências PNG são documentos de conferência.

## Iconografia e acessibilidade

Use os ícones lineares Lucide nas ações e nos módulos, com traço consistente e rótulo visível quando houver espaço. O símbolo Fiora Vital identifica a marca. Controles com apenas um ícone precisam de nome acessível e foco visível. Dê nome à marca uma vez por composição e oculte ilustrações puramente decorativas dos leitores de tela.

Teste contraste de texto normal de pelo menos 4,5:1, texto grande de 3:1 e contornos relevantes de 3:1. O turquesa claro deve ser combinado com texto petróleo. Sinalize status também por texto. Valide navegação por teclado, movimento reduzido, largura de 320 px e o modo claro com o Playwright MCP. O sistema oferece somente o tema claro.
