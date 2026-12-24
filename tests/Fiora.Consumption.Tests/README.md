# Regressões

Execute as instruções de [testes](../../docs/guia.md) na raiz da solução. Os leitores usam CSV e PDF sintéticos. Os testes de cálculo, calendário e geração de contrato não precisam de PostgreSQL. ApiSessionTests usa a aplicação ASP.NET e o Identity com EF InMemory e contas sintéticas.

A fixture PostgreSQL histórica só lê CONSUMPTION_TEST_CONNECTION quando FIORA_RUN_POSTGRES_TESTS vale 1. Cria bancos com nome aleatório, executa DDL e os remove. PriceMigrationTests aplica migrations no banco temporário. A suíte padrão não habilita esse modo. Durante a migração mantenha o opt-in desligado.

Os testes de acesso usam `ApiTestApp` (API com contas sintéticas) e `AccessHospital`, um hospital fictício em que tudo o que a nutrição não pode ver leva SEGREDO ou SIGILO no nome. `AccessRouteTests` falha se uma rota nova não declarar a funcionalidade, e `AccessFilterTests`, se uma tabela nova com produto ou estoque ficar sem filtro. Regras em [acesso](../../docs/acesso.md).

Consulte [importações](../../docs/importacoes.md) para cobertura, arredondamentos e casos de reimportação e [o relatório](../../docs/migracao.md) para o resultado efetivamente executado.
