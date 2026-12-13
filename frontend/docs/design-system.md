# Guia técnico do Fiora Terracota

Consulte o [Design System oficial](../../docs/design/DESIGN_SYSTEM.md). Execute `npm run dev` e abra `/design-system` ou o alias `/dev/design-system`. A implementação fica em `src/features/design-system/Terracota.tsx`. As experiências anteriores de temas e gráficos estão fora da entrada do catálogo.

## Escolher e adicionar um componente

Comece procurando em `src/components/` e na funcionalidade. Confira se uma composição ou variante existente atende ao caso. Havendo uma lacuna, execute os comandos a seguir **a partir de frontend/**. O `npx shadcn` usa o CLI instalado pelo lockfile.

```bash
npx shadcn info
npx shadcn search @shadcn -q separator
npx shadcn view @shadcn/separator
npx shadcn search @react-bits -q FadeContent-TS-TW
npx shadcn view @react-bits/FadeContent-TS-TW
```

Depois de avaliar a API, a acessibilidade e as dependências, instale somente o item escolhido. Exemplos para necessidades futuras:

```bash
npx shadcn add separator
npx shadcn add @react-bits/FadeContent-TS-TW --path src/components/effects
```

Prefira o sufixo `-TS-TW` (TypeScript + Tailwind). O CLI copia código para o projeto. Revise o diff dos arquivos, dependências e tokens antes de usar a nova peça. Preserve adaptações locais ao atualizar um componente.

## Conectar o MCP ao Codex

O servidor lê o mesmo `components.json` usado pelo CLI. Depois do `npm ci`, execute uma vez a partir de **frontend/** para cadastrar o MCP na configuração local do Codex:

```bash
codex mcp add shadcn -- npm --prefix "$PWD" run --silent shadcn:mcp
codex mcp list
```

O caminho absoluto expandido pelo shell faz o npm iniciar o servidor no frontend mesmo quando o Codex é aberto na raiz do repositório. Se mover o checkout, ajuste esse caminho. Ao reabrir o cliente, confira o servidor `shadcn` em `/mcp`. Experimente pedir “Liste os registries deste projeto e encontre CountUp no React Bits em TypeScript + Tailwind. Mostre as dependências.” Ambos os registries públicos aceitam consultas sem token. [MCP do shadcn](https://ui.shadcn.com/docs/mcp) · [Registry React Bits](https://reactbits.dev/get-started/mcp) · [MCP no Codex](https://developers.openai.com/codex/mcp/)

