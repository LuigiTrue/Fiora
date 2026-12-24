# Relatório da migração

## Referência e escopo

A árvore Git estava limpa na branch específica `feature/react_migration`, no commit `ec42f9817b42121695a6390f798ad188fbf4ac5c`. O trabalho usa essa mesma branch. Nenhuma publicação foi feita. O shell React contém autenticação e navegação. Os módulos operacionais têm páginas provisórias.

O inventário partiu de Program.cs, projeto/solução, serviços, entidades, modelos de transporte, componentes e code-behind Razor, recursos estáticos, testes, Dockerfile e documentação. O código revelou funcionalidades mais recentes que algumas descrições do README anterior, especialmente nos pedidos de compra, ABC/XYZ e entradas mensais.

## Preservação e adaptação

| Origem | Destino e decisão |
| --- | --- |
| Data, Domain, Migrations | Transferidos para o backend. Comparação byte a byte com o commit de referência: 3/3 arquivos de Data, 23/23 de Domain e 41/41 do histórico EF idênticos, incluindo o snapshot |
| Services/Import | 25 dos 26 arquivos anteriores idênticos, inclusive todos os leitores CSV, prévias, validações, confirmação e histórico. Em JsonImportService foi removida a notificação de atualização visual. StockJsonService mantém as consultas de estoque |
| Services/Purchasing | Os três arquivos originais de cálculo, persistência e geração são idênticos. PurchaseWorkflow recupera a criação da minuta, a data de Brasília, a geração sequencial das categorias com releitura de versão e os totais da conferência |
| Services/Implementations | 13 das 19 implementações anteriores são idênticas. DanfeService e SupplierService incorporam validações/normalização dos formulários. ItemCatalogService, XyzCriticalityService e UserSettingsService obtêm o usuário no contexto HTTP. AuthService foi substituído pelo Identity na API |
| Infrastructure/Json | PdfStorageService mantém a transação e a captura da posição. Foi removida a notificação ao circuito após o commit |
| Autenticação | As regras de senha, bloqueio, cookie, validação de conta ativa e roles continuam no Identity. Login por nome/e-mail e logout usam JSON/HTTP e CSRF. A mensagem de credenciais recusadas é genérica. As permissões dos módulos são verificadas no servidor |
| Apresentação excluída | Componentes, layouts, CSS e scripts da interface anterior, pacotes Fluent UI, Bootstrap e geração Tailwind. ThemeState, LoadingOperationState e StockDataState tratavam tema, bloqueio visual e atualização de telas. IAuthService e os modelos de sessão de circuito perderam os consumidores após a adaptação dos serviços mistos |
| Endpoint de desenvolvimento | A antiga ação que importava um caminho fixo de JSON foi retirada da superfície pública. O serviço de importação continua registrado e disponível internamente |

### Responsabilidades extraídas das telas

- **Relatórios.** ReportCalendar e MonthlyReports mantêm fuso, alcance dos anos, histórico por tipo e cobertura que determina se uma competência importada continua atual. A API valida quantidade, extensão, limite e nome dos arquivos. StockMirrorImport copia para arquivo temporário, valida, lê, grava e limpa o arquivo inclusive em falha.
- **Análises.** A seleção inicial da competência ABC prioriza mês completo com preço. Foram recuperadas a matriz por grupo, quantidade por produto, contagem XYZ, ocorrências de consumo e a comparação anual condicionada à completude dos dois meses. Para o painel executivo foram extraídas a variação com base positiva, a distribuição de valor por categoria e a distribuição de disponibilidade por criticidade. Mantêm-se as cinco faixas de categoria quando há mais de cinco grupos.
- **Compras.** O custo considera apenas quantidades positivas e distingue total parcial de custo totalmente desconhecido. O histórico anual inclui o ano de referência até a data selecionada e preserva dias sem registro. A lista de pendências e o status de conferência permanecem no backend. Nas futuras telas, alterações de quantidade em edição devem ser salvas antes de recalcular, classificar, verificar, ajustar ou sair do pedido, como no fluxo anterior.
- **Cadastros.** Validação de valor, quantidade, ordem das datas e normalização do recebedor da DANFE, observações do fornecedor e limite de avatar de 1 MiB acompanham os serviços. O catálogo conserva validações de unidade, volume por embalagem, localização e versão. As situações demonstrativas de pagamento e emergência estão discriminadas no inventário.

O [mapa de módulos](arquitetura.md) separa o que existe no código, contratos incompletos e questões de permissão a validar. A [lista de endpoints](api.md) identifica as funcionalidades já integráveis. As telas temporárias não fazem leitura ou gravação operacional.

## Banco e segurança

O startup anterior chamava IdentitySeedData.SeedAsync, inclusive fora de Development. A chamada foi removida. Os caminhos de inicialização do backend não invocam Migrate, EnsureCreated, EnsureDeleted nem métodos de seed. O arquivo do seeder é histórico e não está registrado no pipeline. O nome do assembly, o modelo, a fábrica EF, o resolvedor de conexão e o UserSecretsId foram mantidos. A configuração local versionada passou a depender de variáveis ou User Secrets para a credencial.

Nenhuma migration foi criada, removida ou executada nesta sessão. Nenhum banco PostgreSQL foi usado nos builds, smoke tests ou testes automatizados. A checagem de HasPendingModelChanges usa o provedor Npgsql offline e compara modelo e snapshot. Os testes de autenticação escrevem somente no provedor EF InMemory. A verificação cobre a compatibilidade do código com o esquema versionado. O esquema implantado e os registros reais não foram consultados.

## Validação executada em 5 de dezembro de 2026

| Verificação | Resultado |
| --- | --- |
| Referência anterior à remoção da apresentação | 89 testes aprovados, 44 ignorados, zero falhas. A conexão de integração foi removida do ambiente do processo |
| Solução atual | 88 testes aprovados, 43 ignorados, zero falhas. A contagem mudou com a remoção dos testes exclusivos de renderização/estado de circuito e com a inclusão de testes HTTP, de calendário, PDF, cálculos extraídos e compatibilidade do modelo |
| Compilação .NET | Build da solução sem avisos ou erros. Publicação Release para net8.0 executada. SDK local 10.0.301 e runtime ASP.NET Core 8.0.29 |
| Contratos e frontend | Documento OpenAPI 3.0.1 com 10 caminhos. Geração dos tipos, TypeScript estrito e build Vite aprovados. Node 24.18.0, React 19.3.1, TypeScript 5.9.3 e Vite 7.3.8 na validação local |
| Importações | Regressões de leitura de consumo, valores setoriais, datas de entrada e PDF sintético. A API recebeu CSV financeiro multipart, preservou o preço fracionário, rejeitou ticket de outro usuário ou outro relatório e rejeitou a confirmação após descarte |
| Autenticação e autorização | Conta sintética com hash pré-existente em EF InMemory. Login por e-mail, cookie HttpOnly/Secure, opção de persistência, sessão e logout. Rejeições por falta de CSRF, conta inativa, role insuficiente ou removida e bloqueio após cinco falhas |
| Navegador | Chromium com o bundle real, backend local e Identity em memória. Rota privada redirecionou ao login e retornou ao destino original. Validados reload, sete módulos, menu recolhível em desktop e 390 px, logout, acesso negado e página inexistente |
| Hospedagem unificada | Kestrel Release entregou a SPA em /Estoque/Itens e seus arquivos JS/CSS. GET e POST em rotas de API inexistentes retornaram 404 sem HTML. O proxy do Vite encaminhou a consulta de sessão anônima, que retornou 401 |
| Docker | Build multi-stage executado pelo Docker Engine em VM local descartável. O contêiner final iniciou em Production usando PORT, serviu a SPA em rota interna, devolveu 401 para sessão anônima e 404 para API inexistente. Imagem de 235.068.750 bytes, execução com UID 1654 e sem Node instalado |
| Dependências da apresentação | Varredura dos fontes ativos, testes e lista de pacotes do backend sem componentes Razor, Fluent UI ou referências de runtime à antiga apresentação |

O teste HTTP inicial revelou que o filtro antiforgery do MVC escolhido exigia serviços de Views. A correção usa IAntiforgery em um filtro de autorização registrado em todos os controllers. Login e logout com e sem token foram exercitados novamente. O host Ubuntu não tinha Docker instalado. O build e o teste do contêiner ocorreram localmente em uma VM com Docker, sem instalar o daemon no host.

## Limitações e pendências

- Os 43 testes relacionais dependem de uma fixture que cria bancos e executa DDL. Concorrência e locks PostgreSQL, rollback, atualização de saldos e preços, consultas específicas de Npgsql e aplicação de migrations históricas não foram reexecutados. A comparação dos fontes e do snapshot complementa os testes de comportamento em memória.
- O login foi exercitado com o armazenamento Identity em memória. Contas reais, permissões cadastradas no hospital e o esquema efetivamente implantado ficaram fora das validações. Não foi identificada necessidade de mudança estrutural.
- A primeira integração das interfaces operacionais deve seguir os contratos já expostos. Pedidos, XYZ, catálogo, DANFE e demais consultas internas precisam de DTOs e autorização específicos quando ganharem endpoints. Sete serviços já continham métodos ainda não implementados antes da migração.
- Validar a regra de permissão para PDF, os requisitos de pagamentos/emergências e, antes de uma publicação futura, a configuração de chaves de Data Protection do Web Service. A identidade visual e o Design System ficam para uma etapa própria.

## Depois da migração

Em dezembro de 2026, com aprovação do responsável, o acesso deixou de seguir os perfis e passou a ser definido por usuário, e as senhas passaram a bcrypt, convertidas na próxima entrada de cada pessoa. As contas, os hashes e os perfis gravados foram preservados. Regras e forma de voltar atrás em [usuários e acesso](acesso.md).

## Como consultar o contexto

Leia o AGENTS.md da raiz para as restrições comuns. O AGENTS.md de backend ou frontend detalha o fluxo da camada. O guia mantém os comandos reais, inclusive para iniciar Codex em um subdiretório. Os documentos em historico/ são fontes sobre versões anteriores. Para uma alteração de regra ou contrato, atualize o documento técnico correspondente na mesma mudança. [Guia de utilização](guia.md)
