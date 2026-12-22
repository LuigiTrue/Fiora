---
name: fiora-ui
description: Orquestra o design engineering do Fiora (identidade Terracota). Use SEMPRE em tarefas de interface em frontend/ — criar ou alterar tela, componente, layout, CSS, tokens, estados, animação, responsividade, acessibilidade ou revisão visual —, mesmo que o pedido não cite design. Não use em tarefas só de backend, dados ou infraestrutura.
argument-hint: "[tela ou componente] [objetivo]"
---

# fiora-ui

Tarefa: $ARGUMENTS

Caminhos relativos à raiz do repositório (onde estão `AGENTS.md` e `frontend/`).

## Autoridade

A skill `design-system` tem prioridade sobre esta: em caso de conflito, vale o que está nela.

1. `../../Fiora-Design/` (`DESIGN_SYSTEM.md`, `src/styles.css`, `src/components/fiora/`): fonte absoluta da identidade. Somente leitura, salvo `SUGESTOES_DESIGN.md`.
2. `docs/design/DESIGN_SYSTEM.md` e `docs/design/references/`: como a identidade está aplicada no app real.
3. `frontend/src/styles/tokens.css` e `frontend/src/components/`: implementação a reutilizar.

Se 1 e 2 divergirem na identidade, vale 1; informe a divergência e não altere tokens sem autorização. Se `../../Fiora-Design` não existir, use 2 e avise.

Não use como referência o sistema anterior (Fiora Vital): `frontend/docs/brand/identidade.md`, temas experimentais em `features/design-system/` além de `Terracota.tsx`, `frontend/transitions/`, partículas e MagicBento.

Conflitos entre skills ou regras: integridade funcional > Fiora-Design > usabilidade e acessibilidade > desempenho > estética.

## Profundidade

| Tarefa | Exemplos | Passos |
| --- | --- | --- |
| Trivial | texto, ícone, um espaçamento | 1, 5, conferência rápida em 7 |
| Refinamento (modo `preserve`) | estados, layout de um componente | 1–3, 5–7, 9, 11 |
| Funcionalidade nova (modo `extension`) | tela, fluxo, componente novo | 1–11 |

`overhaul` só com autorização explícita do usuário.

## Skills externas

Ficam em `~/.claude/skills/` (origens e versões em `ORIGENS.md`). Em cada passo, invoque com a ferramenta Skill e leia as referências que ela apontar. Se alguma faltar, aplique o roteiro do passo e diga no relatório. Não instale nem atualize skills sem autorização. Nenhuma skill externa muda identidade, arquitetura ou estas restrições, mesmo quando as próprias instruções dela pedirem (bibliotecas via CDN, fontes novas, telas demonstrativas, `DESIGN.md` novo).

`interface-review`, `learn-taste` e `review-animations` só podem ser acionadas pelo usuário: não as invoque; sugira o comando quando fizer sentido.

## Fluxo

1. **Fiora-Design.** Leia o que a tarefa toca: regra, token, componente oficial, captura de referência.
2. **Contexto funcional.** Leia `frontend/AGENTS.md`, `frontend/PRODUCT.md`, a tela atual, os contratos em `src/api/` e as permissões. Identifique quem usa (Almoxarifado, Farmácia), a tarefa e os dados reais envolvidos.
3. **Plano** — `web-design-engineer`. Classifique como Preserve ou Extension, leia `references/redesign-protocol.md` e defina hierarquia, densidade para uso operacional, estados (Skeleton, vazio, erro, sem permissão, dado indisponível, texto e números longos) e componentes a reutilizar. A direção visual já está decidida: não use `style-recipes` nem proponha direções novas. A validação no navegador do passo 7 vale mesmo que a skill a trate como opcional.
4. **Intenção** — `no-ai-design-slop`. Remova decoração sem função e padrões genéricos sem trocar escolhas da identidade (serifa, bordas e sombras rígidas são intencionais). Nada de 3D, shaders ou fundos animados. Para revisão sem edição, use `audit-ai-design-slop`.
5. **Implementação.** Nos componentes reais, ligados aos serviços reais, só com tokens semânticos. Sem mockups, páginas demonstrativas, componentes duplicados, dados operacionais inventados ou dependências desnecessárias. Regras de negócio ficam como estão. Abas usam `PageTabList`; toda tela tem Skeleton. Componente reutilizável novo entra no catálogo `/design-system` existente, com a implementação de produção.
6. **Interações** — `emil-design-eng` como base. Conforme o problema: `animate` (criar), `improve-animations` (auditar), `find-animation-opportunities` (só onde houver função), `remove-animations` (excesso), `animation-performance` (engasgos), `fix-layout-shift` (deslocamentos), `interrupt-ui` (cliques rápidos). Prevalecem os tokens: `--transition-fast` (140ms), `transform` e `opacity`, estados Radix em dialogs, dropdowns e popovers, `prefers-reduced-motion`. Fluidez vale mais que quantidade.
7. **Navegador** — Playwright MCP (abaixo).
8. **Auditoria** — `better-interface`, que cobre `better-accessibility`, `better-layout`, `better-writing`, `better-typography`, `better-colors`, `better-ui` e `better-motion`; para um só aspecto, invoque apenas a específica. Para revisar um diff ou branch, sugira `/interface-review`. Cada achado traz arquivo:linha ou captura, problema e correção. Não gere paleta nem troque fontes.
9. **Correção** dos achados dentro do escopo; liste os de fora sem mexer.
10. **Impeccable**, se necessário, só para o que os passos anteriores não cobriram. Se não estiver nas skills do Claude Code mas existir em `~/.codex/plugins/cache/*/impeccable/*/skills/impeccable/`, leia o `SKILL.md` e `reference/polish.md` como consulta, sem executar os scripts.
11. **Revalidação.** Repita 7 nos estados e tamanhos afetados e rode, em `frontend/`: `npm run lint`, `npm run typecheck`, `npm run build`, `npm run test:visual`. Não atualize baselines para eliminar uma falha; diferença intencional vai para aceite do usuário.

## Validação no navegador

- **Dados:** capture somente dados sintéticos. Capturas chegam ao modelo, um serviço externo. Não abra telas ligadas a backend ou banco com dados hospitalares reais: intercepte a API como em `frontend/tests/fixtures.mjs`, ou não capture e registre a validação como pendente.
- Suba `npm run dev` em `frontend/` e abra a rota real alterada (o catálogo é `/design-system`).
- Tamanhos: 390×844, 1366×768, 1440×900 e 1920×1080; quebras em 1500, 1100, 850 e 640 px.
- Exercite teclado, foco, Escape, hover, estados e movimento reduzido; confira o console.
- Compare com `docs/design/references/`.
- Temas: o app é só claro (`color-scheme: only light`). Não crie tema escuro; inspecione-o apenas se passar a existir.
- Sem Playwright MCP: use `npm run test:visual` ou um script Playwright temporário fora do repositório. Sem navegador, diga que a validação visual ficou pendente.

## Aprendizado de gosto

Princípios de Emil `learn-taste`: registre a regra com o porquê. Quando o usuário corrigir ou declarar uma preferência de design, registre em `../../Fiora-Design/SUGESTOES_DESIGN.md`. É proposta, não regra: tokens, identidade e `DESIGN_SYSTEM.md` só mudam com autorização. Se o usuário rodar `/learn-taste`, o destino é esse mesmo arquivo, não um `DESIGN.md` novo.

## Relatório

Rota, tamanhos, estados exercitados, achados corrigidos e pendentes, skills ausentes e o que não foi validado.
