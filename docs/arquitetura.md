# Arquitetura e módulos

## Decisões

Um projeto web em .NET 8 mantém a identidade do assembly, o contexto EF e os serviços existentes. A divisão física entre `backend/` e `frontend/` permite desenvolver o cliente e a API separadamente. Em produção o Kestrel atende ambos. O sistema continua usando um único PostgreSQL. Os limites lógicos são suficientes para testar parsers, cálculos e HTTP separadamente.

| Diretório | Responsabilidade |
| --- | --- |
| backend/Api | HTTP, DTOs de sessão e transporte, autorização, CSRF, validação, OpenAPI |
| backend/Domain | Entidades e classificação de tipos de item |
| backend/Models | Projeções, filtros, resultados de análise e memória de cálculo |
| backend/Services/Import | Leitores e validação por formato, consolidação, prévias e confirmação transacional |
| backend/Services/Purchasing | Cálculo, simulação, geração por tipo de produto, revisão, evidências e aprovação de pedidos |
| backend/Services/Implementations e Interfaces | Consultas, cadastros e contratos. O namespace histórico `Implementatios` foi mantido |
| backend/Data e Migrations | Modelo relacional, fábrica, resolução da conexão, migrations e snapshot históricos |
| backend/Infrastructure | Identity e persistência do espelho de estoque. O seeder histórico está sem chamada no host |
| frontend/src | Cliente HTTP, tipos gerados, sessão, rotas, shell e telas provisórias |
| tests | Regressões de domínio, parsers, modelo relacional, autenticação e fronteira HTTP |

## Inventário confirmado

| Módulo navegável | Implementação preservada | Próxima interface ou contrato |
| --- | --- | --- |
| Visão geral | AreaIndicatorsService (`/api/inicio/areas`) para compras, notas e reposição; HomeDashboardService (`/api/inicio/painel`) com ProductFamilies, PurchaseOrderService (pedidos em aberto), StockExpiryRiskService, AbcXyzService e InventoryCosts | Indicadores das áreas e abas de críticos em 15 dias, ruptura em 3 meses, baixo giro e transferências sugeridas ([Visão geral](dashboard-bi.md)) |
| Filtro geral por tipo e espécie | ProductClasses (`/api/estoque/classificacao`) e SpeciesChoice, sobre ProductTypeService | Barra ProductScope nas telas com tabela de produtos ([regras](itens-em-estoque.md#filtro-geral-por-tipo-e-espécie)) |
| Itens em estoque | StockItemsService (`/api/estoque/itens`) sobre HomeDashboardService, ProductFamilies, StockLinks e OpenSolicitations | Lista por família com filtros no endereço ([itens em estoque](itens-em-estoque.md)) |
| Análise de estoque | HomeDashboardService (abas Críticos e Transferências), CriticalDismissals, StockAttentionService, IpcaService, AbcConsumptionDashboard, XyzCriticalityService, StockDashboard e StockExpiryRiskService (aba Vencimentos) | Críticos com retirada, atenção, ABC, XYZ auditado, validade e transferências ([análise de estoque](analise-estoque.md)) |
| Ficha do produto | ProductSheetService (`/api/estoque/produtos` e `/api/estoque/produtos/{codigo}`) com as regras de HomeDashboardService, ProductFamilies, OpenSolicitations (SCs em aberto) e FamilyMatching | Tela `/Estoque/Produto/:codigo` fora do menu, aberta pelo nome do produto em qualquer tabela ([ficha do produto](ficha-produto.md)) |
| Famílias de produto | ProductFamilyService, FamilyMatching e o resolvedor ProductFamilies (`/api/estoque/familias`) | Vínculos Mestre/Filho confirmados aplicados em consumo, cobertura, ABC/XYZ e pedido |
| Atualização de dados | Consumo diário, preço setorial, entradas mensais, espelho de lotes, prévias e históricos independentes. `DataHealthService` (S9) informa a atualidade das fontes e a qualidade dos dados na aba Situação dos dados | Seleção de arquivos, prévia, confirmação e histórico em React |
| Pedidos de compras | PurchaseCalculator e PurchaseRequestService mantêm histórico, projeção, evidências do comprador, ajustes, travas por versão e aprovação. DeliveryTracking (`/api/compras/entregas`) guarda prazo, situação e observação de cada item de SC, com histórico, e SolicitationDelivery junta SC, cotação (QuotationReportService) e chegadas num saldo único ([acompanhamento de entregas](acompanhamento-entregas.md)). PurchaseSolicitationService (`/api/compras/solicitacoes`) lê as solicitações de compra do Soul MV nas pastas de cotação do Drive e confere as NFs contra elas ([solicitações de compra](solicitacoes-compra.md)) | Contratos de pedido sem expor PurchaseRequest ou PurchaseLine do EF |
| Notas fiscais | DanfeService, QuotationService e SupplierService mantêm consultas e cadastros reais | [Acompanhamento](acompanhamento.md) pelos cartões da lista do Trello (`CardTracking`), com assinaturas, checklist e produtos de cada nota. A tela `/FollowingDanfe/Following` foi removida. |
| Reposição | ReplenishmentPlanService (`/api/reposicao/diaria`, `/fracionamento`, `/indicadores`, `/avisos` e `/separacoes`) monta a sugestão diária do 997 e do 998 com `ConsumptionSectors` (setor → farmácia), `ConsumptionRates` (médias de 12 e 3 meses) e `DailyPlanner` (meta, origens e lotes FEFO), sobre o consumo por setor, o espelho por lote, os vínculos e os tipos de produto. `HubPlanner` simula a cobertura escolhida para o pedido do 1059, e `ReplenishmentIndicatorRules` calcula as faixas por tipo, os últimos 14 dias (com `stock_snapshots`) e as prioridades. `ReplenishmentAlertRules` confere os lotes e saldos do 997, do 998 e do 1059 (vencidos, FEFO fora de ordem entre espelhos, vencimento antes de acabar, saldo negativo, contagens com erro e saldo fora do lugar). `replenishment_picks` guarda o que foi separado ou solicitado até o próximo espelho | Tela `/Reposicao`, com as abas Separar (celular), Solicitar (Soul MV), Fracionamento, Indicadores e Avisos. Regras em [reposição](reposicao.md) |
| Reposição: contagens | StockCheckService (`/api/reposicao/{estoque}/contagens`) lista os produtos que podem ser contados no 997, no 998 e no 1059, pelos vínculos de `item_stock_links`, e grava as contagens físicas em `location_stock_checks` | Aba **Contagens** de `/Reposicao`, com registro e acurácia |
| Configurações | ItemCatalogService e UserSettingsService preservam catálogo, parâmetros, solicitações de senha e perfil. UserAdministration (`/api/usuarios`) cria e edita usuários, com auditoria. ProductCatalogService (`/api/estoque/configuracoes/produtos`, `/tipos`, `/especies` e `/grupos`) filtra e grava o cadastro dos produtos, um a um ou em lote, nas [tabelas de tipos e espécies](reposicao.md#tabelas-de-tipos-e-espécies); ProductTypeService só lê o tipo em vigor | Edição por permissão e aba [Usuários](acesso.md) |

Os contratos ConsumptionAnalysisService, ConsumptionForecastService, ConsumptionDataQualityService, InventoryAnalysisService, AbcClassificationService, PurchasePlanningService e ConsumptionAggregationService ainda contêm métodos com `NotImplementedException` na referência. O cálculo de compras e o painel ABC concretos têm implementações próprias. Consulte [compras](historico/pedido-de-compras.md), [indicadores](historico/painel-executivo.md) e [contratos analíticos](historico/contratos-servicos-analiticos.md) para as regras especializadas e a evolução histórica.

## Famílias Mestre/Filho

No Soul MV, o produto mestre tem a descrição terminada em `(M)` e cada filho é um fabricante ou apresentação comercial do mesmo item. Nenhum relatório traz o código do mestre. O vínculo fica em `item_family_links` (migration `LinkProductFamilies`): filho, mestre, situação (1 confirmado, 2 recusado), se veio de sugestão, autor e data. Um filho tem no máximo um vínculo confirmado (índice único filtrado), não há cadeia (mestre que é filho ou filho que é mestre) e a tabela `items` não muda.

- **Vinculador sugerido** (`Models/Analytics/FamilyMatching.cs`, único lugar que interpreta o `(M)`): detecta o mestre pelo sufixo, tolerante a espaços e caixa; normaliza a descrição (sem acentos, pontuação e espaços duplos); exige o mesmo princípio ativo, a mesma dose (quantidade, volume e concentração conferidos separadamente: 10 mg/2 mL e 5 mg/mL 2 mL são a mesma apresentação; 15 mg/3 mL não é), forma sem conflito e a mesma unidade de estoque. Unidade incompatível nunca vincula, nem manualmente. Como `(M)` também é o tamanho médio, filho com tamanho (P, M, G…) não é sugerido. Sugestões são calculadas na leitura e ficam pendentes; só os pares decididos são gravados.
- **Resolvedor único** (`Services/Intelligence/ProductFamilies.cs`): `ProductFamilies.LoadAsync` lê os vínculos confirmados e responde `MasterOf`, `MembersOf`, `IsChild` e `Expand`. Produto sem família é o próprio mestre. Os serviços agregam pelo mestre **antes** de calcular cobertura, médias, classes e sugestões: `AbcConsumptionDashboard` (e, por ele, `StockDashboard`, `ExecutiveInventory`, `AbcXyzService` e o pedido), padrão semanal do `AbcXyzService`, `AccuracyService`, `StockDashboard`, `ExecutiveInventory`, `XyzCriticalityService` (filhos fora da fila e criticidade só no mestre), `PurchaseRequestService` (filho não vira linha; consumo, lotes, SCs, kits e preço dos filhos somam no mestre), `StockExpiryRiskService` (o lote fica no código do filho, mas o uso projetado vem do consumo da família, gastando os lotes de todos os membros por validade) e, pelo mesmo resolvedor, `HomeDashboardService` e `ProductSheetService`.
- **Físico continua no filho**: lote, validade, local, contagem, espelho, nota, entrada, reposição e composição de carrinhos. Por isso não usam o resolvedor os importadores, `ReplenishmentPlanService` (consumo por setor, saldo, separação e avisos no código de cada produto), `StockCheckService` (contagem física), `KitService`, `StockTransferQueryService` (lista por lote), `InventoryCosts` (preço de cada código) e `DataHealthService` (a divergência é de um código específico); `OpenSolicitations` guarda cada SC no código comprado, e quem agrega (painel e ficha) expande a família.
- **Estoque do mestre** = saldo próprio + saldo dos filhos. **Consumo do mestre** = soma do consumo dos filhos (diário, mensal, por setor e valorizado; o valor de cada filho usa o preço do próprio filho antes da soma).
- Pedidos de compra criados antes do vínculo podem manter linhas de filhos; ao recalcular, elas ficam sem consumo e o mestre concentra a família. Pedidos novos já nascem sem filhos.

## Acesso

A sessão vem do ASP.NET Core Identity e das tabelas existentes. A API usa nome ou e-mail, verifica `IsActive`, bloqueia após cinco falhas por 15 minutos e mantém um cookie de oito horas com renovação deslizante.

O administrador define, por usuário, estoques, tipos de produto e funcionalidades. `AccessScopeLoader` lê isso do banco a cada requisição, e o filtro global de `AppDbContext` (`backend/Data/AppDbContext.Access.cs`) vale para todas as consultas e gravações. Cada rota declara a funcionalidade com `[Requires]`, `[CompleteAccess]` ou `[AdminOnly]`; o que não declara fica negado. Serviço novo não precisa filtrar por usuário, e só deve usar SQL direto ou `IgnoreQueryFilters` com a conferência de acesso ao lado. Regras, migração dos perfis antigos e exceções em [usuários e acesso](acesso.md).

## Fluxos que exigem confirmação funcional

O protótipo de acompanhamento de pagamento usava data fixa, registros em memória e nenhum serviço de notas. Sua simulação aceitava um PDF/XML até 10 MiB, barrava repetição de número por fornecedor e distinguia nota paga, vencida, com vencimento hoje e a vencer. O formulário demonstrativo exigia valor positivo e recebimento/vencimento a partir da emissão. O cadastro real de DANFE permite valor e quantidade zero e valida vencimento contra recebimento. Os dois fluxos tinham critérios diferentes.

A emergência simulada exigia setor, item, quantidade de 1 a 1.000.000, prazo a partir da referência e justificativa de pelo menos dez caracteres. As prioridades eram moderada, alta e crítica, com estados de aprovação, cotação, envio e conclusão. Esses comportamentos são referência para levantamento futuro. A persistência real de pagamentos, anexos ou solicitações emergenciais exigiria uma especificação própria.

## Persistência

A aplicação mantém `AppDbContext`, `IdentityDbContext`, Npgsql e o esquema anterior. O EF lê a configuração existente de conexão. Credenciais locais devem ser fornecidas por ambiente ou User Secrets. Diretórios de dados e relatórios não integram o build. As validações desta migração não dependem de PostgreSQL operacional. Os detalhes do modelo histórico estão em [banco de dados](historico/banco-de-dados.md).

O caminho de navegação não passa pelo servidor. Ele fica em `sessionStorage` (`fiora:caminho`), por aba do navegador e por usuário, com no máximo seis endereços e os nomes das telas. Nunca inclui nome de paciente, e sair da conta apaga tudo. As regras estão em [Caminho de navegação](../frontend/DESIGN_SYSTEM.md#caminho-de-navegação).

## Captura de notas fiscais

A rota React `/NotasFiscais/Captura` fica em Operações. O módulo `features/capture` concentra a abertura da nota pelo Portal ou por um PDF, as quatro etapas, as permissões locais e a gravação. `barcode.ts` e `CameraScanner.tsx` leem a chave pela câmera no navegador (BarcodeDetector ou ZXing sob demanda) pedem foco contínuo e zoom de 2× quando a câmera oferece (e repetem essas restrições ao ligar a lanterna, para a resolução não cair) e repetem a validação do dígito verificador de `PortalDanfeService.ValidateKey`; o backend continua decidindo. O cliente HTTP compartilha sessão e CSRF com as outras telas. O servidor aplica `Access.EditOperations` em `InvoiceCaptureController`.

`IPortalDanfeService` separa a consulta do fluxo existente de acompanhamento de DANFE. O cliente tipado de `HttpClientFactory` usa HTTPS, sem redirecionamento nem cookies, com prazo de 30 segundos e limite de resposta de 20 MiB. `PortalDanfeLimit` é único por processo. Mantém horários e hashes transitórios para limitar o volume e a repetição. O serviço de consulta não grava documentos. Depois da consulta, o controlador chama TrackingBridge para persistir apenas dados de acompanhamento pelo EF Core. A referência do diretório fica no IndexedDB por nome de usuário e origem. Veja [contrato](api.md#captura-de-nf-e) e [relatório](captura-nfe.md).

### Processamento documental no navegador

Em `features/capture/workflow.ts`, o contexto de uma NF reúne origem, arquivos, destino, rascunho, regiões de assinatura, recibo e cartão. `NoteView` mantém as quatro etapas abertas, e cada uma controla o próprio andamento e as falhas. `useNote` e `useCard` guardam o que elas compartilham. `attestation/` separa geometria, renderização e geração local do PDF. `storage.ts` confere os dois originais antes de gravar e verificar o terceiro arquivo. O fluxo mantém os dados fiscais em memória enquanto o resultado está aberto. Para retomar após sair, o operador escolhe a subpasta da NF. Veja [coordenadas e validação](atestos.md).

### Assinaturas

`SigningStep` abre o envio quando o PDF tem atestos. O envio é explícito e transporta apenas o PDF processado, chave, título, responsáveis e coordenadas. O backend usa AutentiqueController, IAutentiqueService, AutentiqueService, SignaturePlacement e SigningStore. O armazenamento de registros e padrões usa arquivos protegidos por ASP.NET Core Data Protection, fora da raiz pública. Não há mudança de esquema, guarda permanente de PDF ou processamento em segundo plano. Consulte [implantação e limites da etapa 3](autentique.md).

### Cartão de pagamento no Trello

`CardStep` cria o cartão ou usa o existente, antes ou depois do envio, e `useCard` procura um cartão da nota uma vez, ao abri-la. O módulo `paymentTemplate.ts` sugere dados do XML e confere arquivos na pasta local. `InvoiceCardService` avisa quando a nota já tem cartão, exige a confirmação para criar outro e mantém a reserva protegida em `SigningStore`. `TrelloService` lê o modelo no quadro configurado e altera somente a cópia criada após confirmação. Na etapa 3, `supporting/SupportingStep.tsx` busca a cotação no Google Drive (`GoogleDriveService`, `DriveIndex`, `QuotationLocator`), separa a página do fornecedor com `SupportingPdf` e envia cotação e comprovante de entrada ao Autentique com um só signatário. `syncDocuments.ts` troca no cartão e na pasta as versões sem assinatura pelas assinadas por todos e, no segundo cartão da nota, deixa de fora as que ainda não têm. Consulte [Google Drive](google-drive.md). Consulte o [contrato](api.md#cartão-de-pagamento-da-nf-e).

## Notas Fiscais de OPME

A rota React `/NotasFiscais/OPME` fica em Operações e usa `features/opme`. A pasta do computador é a fonte dos documentos e o servidor guarda só o andamento, em `OpmeStore`, no mesmo cofre do `SigningStore`. `useProcess` concentra a leitura e a gravação de uma pasta; as quatro etapas chamam `flow.store`, que grava o PDF, registra e anexa ao cartão. O módulo reaproveita da captura o editor de atestos, o envio ao Autentique, a busca de relatórios e a gravação verificada. `InvoiceDocuments` ignora os cartões do OPME, para as duas sincronizações não disputarem os mesmos anexos. Veja [regras e uso](opme.md).
