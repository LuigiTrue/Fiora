# Fiora

Aplicação hospitalar de gestão de estoque, consumo, compras e notas fiscais. O backend ASP.NET Core serve a API e os arquivos compilados do React no mesmo endereço. O frontend inicial permite entrar, navegar pelos módulos e sair.

| Para | Consulte |
| --- | --- |
| Instalar, executar, testar, gerar tipos e publicar | [Guia para desenvolvimento e hospedagem](docs/guia.md) |
| Localizar serviços e entender permissões | [Arquitetura e módulos](docs/arquitetura.md) |
| Entender ou mudar usuários e permissões | [Usuários e acesso](docs/acesso.md) |
| Integrar um cliente | [Contratos HTTP](docs/api.md) |
| Alterar leitura de relatórios | [Importações e regras](docs/importacoes.md) |
| Ver evidências, limitações e pendências | [Relatório da migração](docs/migracao.md) |

A especificação OpenAPI pode ser explorada em `/swagger` no ambiente Development. Os registros técnicos anteriores à migração estão em [docs/historico](docs/historico/).

## Nome do projeto

O projeto usa **Fiora** nos namespaces, na solução `Fiora.sln`, no assembly `Fiora.dll` e nos pacotes npm. Os testes opcionais de PostgreSQL usam `FIORA_RUN_POSTGRES_TESTS`.

A renomeação não altera bancos existentes nem credenciais. O banco de desenvolvimento padrão agora é `fiora`; para usar outro banco, ajuste `ConnectionStrings:LocalConnection` nos User Secrets ou nas variáveis de ambiente. O identificador dos User Secrets foi preservado.
