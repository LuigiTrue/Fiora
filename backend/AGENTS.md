# Backend

- Use `Program.cs` para DI e middleware. `Api/` adapta HTTP a serviços. `Domain/` contém entidades e classificadores, `Models/` reúne modelos de aplicação, `Data/` contém o contexto e a resolução da conexão, `Infrastructure/` integra Identity e persistência do espelho.
- Nos serviços, preserve nullable, async/await, cancelamento e transações existentes. Obtenha um contexto por operação via `IDbContextFactory<AppDbContext>`. Preserve o assembly Fiora, os namespaces dos mapeamentos e os arquivos em `Migrations/`. A inicialização não deve tocar no banco.
- Controllers usam autorização no servidor, DTOs, validação e códigos HTTP documentados. Toda ação mutável exige CSRF. Obtenha usuário, roles e autor de auditoria da sessão Identity. Confira autorização específica para escrita, XYZ e administração. Nunca retorne entidades EF ou detalhes internos de exceções.
- Mantenha os parsers individuais e os fluxos de prévia, confirmação e descarte. Dicionários de prévias sobrevivem entre requisições de um processo. A API vincula o ticket ao usuário e ao relatório. O cliente não envia linhas recalculadas na confirmação.
- Bloqueie regressões com arquivos sintéticos, mocks ou Identity em memória. Rode a solução a partir da raiz. A suíte PostgreSQL legada é opt-in e opera com DDL. Deixe-a desligada durante esta migração.
- Atualize [contratos](../docs/api.md), [módulos](../docs/arquitetura.md) ou [importações](../docs/importacoes.md) e regenere os tipos TypeScript após mudanças relevantes.
