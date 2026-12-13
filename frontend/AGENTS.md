# Frontend

- React, TypeScript estrito, Vite e React Router. `src/pages/` contém telas, `src/components/layout/` contém o shell, `src/auth/` mantém a sessão e expõe o hook `useSession`. `src/modules.ts` associa os módulos às rotas e aos aliases.
- Centralize HTTP em `src/api/` com URLs relativas, cookies same-origin e token CSRF atual para escrita. Reutilize `schema.d.ts` gerado do OpenAPI. Execute `npm run api:types` com a API local rodando após mudanças de contrato.
- Separe carregamento, sessão anônima, falta de permissão e falha de rede. Use estado local para interações da página e contexto para a sessão. A API decide as permissões. Evite armazenar credenciais ou tokens de sessão no navegador.
- Mantenha cálculos, projeções, interpretação de relatórios, validação de negócio e persistência no backend. As telas provisórias usam apenas autenticação e navegação.
- Use shadcn/ui como base funcional e Tailwind CSS para estilização. Preserve os estados do Fiora-Design. Priorize componentes existentes em `src/components/` e na funcionalidade. Quando faltar uma peça, pesquise nos registries via CLI ou MCP, revise as dependências e adicione apenas o necessário. Para React Bits prefira TypeScript + Tailwind (`-TS-TW`).
- Separe primitivos em `components/ui/`, efeitos em `components/effects/`, composições próprias em `components/shared/`, layout em `components/layout/` e componentes específicos em `features/<funcionalidade>/`, todos sob `src/`. Centralize os tokens em `src/styles/tokens.css`.
- Experimente na página de desenvolvimento `/design-system` com dados fictícios. Animações devem ser discretas e funcionais, respeitar movimento reduzido e preservar a informação para leitores de tela. Preserve rótulos, foco de teclado, legibilidade e comportamento móvel.
- A identidade visual oficial é Fiora Terracota. Consulte o [guia do Design System](docs/design-system.md) para personalização, registries, MCP e acesso ao laboratório.
- Neste diretório use `npm ci`, `npm run dev`, `npm run typecheck` e `npm run build`. Atualize os documentos de rotas e contratos quando mudar o fluxo. Consulte o [guia](../docs/guia.md).

## Criação e refatoração de interfaces

Siga esta sequência em toda alteração de UI.

1. Consulte o [Design System](DESIGN_SYSTEM.md) e os padrões aprovados para a tela.
2. Identifique os componentes reutilizáveis em `src/components/` e na funcionalidade.
3. Quando houver uma lacuna, consulte os registries do shadcn/ui e do React Bits.
4. Aplique as diretrizes da skill Impeccable à tarefa, respeitando os tokens, os componentes e a identidade aprovados.
5. Implemente a interface.
6. Abra a rota alterada no Vite local com Playwright ou o MCP de navegador. Inspecione as capturas em desktop e celular e teste as interações.
7. Corrija os problemas de apresentação, acessibilidade e usabilidade identificados no escopo da alteração.
8. Valide novamente a interface no navegador. Registre rota, dimensões, interações, capturas e eventuais pendências.
9. Atualize o Design System quando houver um novo padrão aprovado.

A conclusão de uma interface exige validação visual e funcional no navegador, além das verificações de tipos e compilação.

## Skeleton obrigatório nas telas

Todo componente de tela deve prever um Skeleton que represente sua estrutura durante o carregamento. A regra inclui cabeçalhos, indicadores, gráficos, filtros, tabelas, conteúdos de abas e painéis de detalhe. Preserve a navegação e o fechamento de painéis enquanto os dados carregam. Sinalize o estado para leitores de tela e respeite a preferência por movimento reduzido.

Os tempos simulados nas telas destinam-se exclusivamente à inspeção no ambiente de desenvolvimento. Em produção, exiba o Skeleton somente enquanto o componente ou os dados estiverem realmente pendentes e apresente o conteúdo assim que estiver disponível. A prévia local de 2,5 segundos está centralizada em `src/lib/usePreviewLoading.ts`.

## Abas de página

Toda tela com abas deve reutilizar `src/components/ui/PageTabList.tsx`, incluindo telas novas e o laboratório. Forneça o nome acessível do grupo e os identificadores e rótulos das abas. Vincule os painéis pelo mesmo identificador usando Radix Tabs. As regras visuais estão na seção **Abas de página** do [Design System](DESIGN_SYSTEM.md).

## Identidade visual do Fiora

1. Inicie toda tarefa de frontend pelo [Design System](../docs/design/DESIGN_SYSTEM.md) e pelo guia do frontend.
2. Consulte o catálogo em `/design-system`, os componentes de `src/components` e os módulos antes de criar uma peça.
3. Reutilize o componente oficial sempre que ele atender à necessidade.
4. Use os tokens semânticos de `src/styles/tokens.css`. Não use cores arbitrárias.
5. Altere a identidade somente mediante solicitação explícita do usuário.
6. Preserve tipografia, sombras, bordas e espaçamentos. Justifique qualquer extensão necessária.
7. Confira as [referências aprovadas](../docs/design/references/) do Fiora-Design.
8. Após alterações visuais, valide no navegador sempre que possível, incluindo desktop, celular, teclado e estados interativos.
9. Use a skill Impeccable quando disponível para avaliar usabilidade, consistência, responsividade e acessibilidade, preservando a direção de arte.
10. Inclua cada novo componente reutilizável e suas variantes em `/design-system` usando a implementação real.
11. A identidade Terracota aprovada prevalece sobre as preferências estéticas do agente.
12. Informe explicitamente toda validação visual que não tiver sido possível realizar.

## Fonte da identidade e orquestração

- O Fiora-Design (`../../../Fiora-Design/`) é a fonte absoluta da identidade; `../docs/design/DESIGN_SYSTEM.md` registra sua aplicação neste app. Consulte ambos antes de alterar a interface.
- Siga `../.claude/skills/fiora-ui/SKILL.md` (no Claude Code, skill `fiora-ui`).
