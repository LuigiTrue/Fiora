# Fiora

Sistema hospitalar de estoque, consumo, compras e acompanhamento de notas fiscais. A aplicação é um monólito ASP.NET Core com frontend React distribuído na mesma origem. O repositório Git começa neste diretório.

- Em `backend/`, leia o contexto de C#, domínio, importadores, EF Core, PostgreSQL e Identity. Em `frontend/`, leia o contexto de apresentação, navegação e contratos gerados. Os testes da API e dos serviços ficam em `tests/`.
- Preserve as regras observadas no código e nos testes, inclusive precisão decimal, códigos de produto com zeros iniciais e valores indisponíveis. Documente incertezas antes de mudar o significado de um dado.
- Mantenha contas, hashes, roles, modelo relacional e histórico de migrations. Não realize mudanças de banco, seed ou testes contra dados reais para esta migração. Use fixtures sintéticas. Não publique relatórios, segredos, uploads, dumps ou dados do hospital.
- Verifique `git status` antes de editar. Preserve trabalho local. Push, merge e deploy exigem autorização. Atualize o documento do módulo e os testes de regressão quando mudar contratos, regras, comandos ou hospedagem.
- Na raiz, `dotnet build Fiora.sln` e `dotnet test Fiora.sln` verificam o lado .NET. Use `npm --prefix frontend ci` e `npm --prefix frontend run build` para o cliente. O Dockerfile reúne as duas publicações; `render.yaml` publica a imagem e um PostgreSQL em Docker no Render, e `docker-compose.yml` reproduz o conjunto localmente.
- Comece pelo [guia de uso](docs/guia.md). Consulte [arquitetura e módulos](docs/arquitetura.md), [usuários e acesso](docs/acesso.md), [contratos HTTP](docs/api.md), [importações](docs/importacoes.md), [reposição](docs/reposicao.md) e [relatório da migração](docs/migracao.md) conforme a tarefa. `docs/historico/` reúne fontes de versões anteriores.

- Toda criação ou refatoração de abas do frontend deve usar o padrão de **Análise de estoque** por meio de `frontend/src/components/ui/PageTabList.tsx`. Consulte a seção **Abas de página** em [Design System](frontend/DESIGN_SYSTEM.md).

## Identidade visual do Fiora

1. Inicie toda tarefa de frontend pelo [Design System](docs/design/DESIGN_SYSTEM.md) e pelo guia do frontend.
2. Consulte o catálogo em `/design-system`, os componentes de `src/components` e os módulos antes de criar uma peça.
3. Reutilize o componente oficial sempre que ele atender à necessidade.
4. Use os tokens semânticos de `src/styles/tokens.css`. Não use cores arbitrárias.
5. Altere a identidade somente mediante solicitação explícita do usuário.
6. Preserve tipografia, sombras, bordas e espaçamentos. Justifique qualquer extensão necessária.
7. Confira as [referências aprovadas](docs/design/references/) do Fiora-Design.
8. Após alterações visuais, valide no navegador sempre que possível, incluindo desktop, celular, teclado e estados interativos.
9. Use a skill Impeccable quando disponível para avaliar usabilidade, consistência, responsividade e acessibilidade, preservando a direção de arte.
10. Inclua cada novo componente reutilizável e suas variantes em `/design-system` usando a implementação real.
11. A identidade Terracota aprovada prevalece sobre as preferências estéticas do agente.
12. Informe explicitamente toda validação visual que não tiver sido possível realizar.
