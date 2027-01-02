# Contratos HTTP

Em Development, abra `/swagger` ou leia `/openapi/v1.json`. O schema é gerado dos controllers e DTOs. O arquivo `frontend/src/api/schema.d.ts` é gerado por `npm --prefix frontend run api:types`. A publicação inclui o frontend compilado, e o prefixo `/api` está reservado para HTTP.

## Permissões

A segunda coluna começa pela funcionalidade exigida ([lista e regras](acesso.md)). **Acesso completo** pede também todos os estoques e todos os tipos. Administrador passa em todas.

- Sem sessão: 401. Funcionalidade não liberada, ou senha provisória ainda não trocada: 403.
- Produto, estoque, SC, contagem ou separação fora do acesso: 404, como se não existisse. Listas, buscas e totais trazem só o que está liberado.
- Mudança de permissão vale na requisição seguinte.
- Produto que também está em estoque não liberado vem com `shared` ou situação `SaldoParcial`: saldo só dos estoques liberados, consumo do hospital inteiro, e cobertura, ruptura e sugestões vazias.

| Método e caminho | Entrada e resultado |
| --- | --- |
| GET /api/auth/csrf | Anônimo ou autenticado. Emite cookie antiforgery e devolve `token` |
| POST /api/auth/login | JSON com `username`, `password`, `rememberMe`. Aceita nome ou e-mail. 204 com cookie, 401, ou 429 com `Retry-After` depois de tentativas demais |
| GET /api/auth/me | 200 com `username`, `name`, `admin`, `mustChangePassword`, `complete` (acesso completo), `features` (as que valem agora), `seesProducts` (há estoque e tipo liberados) e `stocks` (códigos liberados; nulo para administrador). 401 sem sessão |
| POST /api/auth/senha | Sessão e CSRF. `current` e `password`. Troca a própria senha e encerra as outras sessões. 204; 400 com a regra violada; 401; 429 |
| POST /api/auth/logout | Sessão autenticada e CSRF. 204 |
| GET /api/inicio/painel | OverviewView ou AnalysisView. `HomePanel` do Início, calculado no servidor numa transação de leitura repetível: `today`; `freshness` (hora do espelho, último dia do consumo diário e dias com registro nos últimos 90, se a média caiu para a base mensal, período do consumo por setor, quantos produtos ficaram fora por unidade divergente e o período do consumo da média da cobertura em `coverageFrom` e `coverageTo`); `rules` (limites de `StockRules`, com a janela dessa média em `coverageDays`, 90, e o corte do uso recorrente em `recurringWeeks`, 3); `kpis`; `critical` (uso recorrente com menos de 15 dias e o esporádico que não pode faltar; cada linha traz `reason`, `urgent`, `activePeriods` de `periods`, `lastConsumption`, o mínimo, `type` (nome do tipo em vigor, vazio sem tipo) e `kind` (natureza desse tipo; separa o PDF em medicamentos e materiais) e `ruptureOn` só com o estoque de hoje, sem SC); `onDemand` (mesmo formato, `reason` nulo: uso esporádico com pouco estoque, fora das contagens); `dismissed` (retirados); `rupture` e `ruptureWindows` (projeção diária FEFO de 90 dias com pedidos no prazo, em três janelas de 30 dias); `slow` (baixo giro, com valor e lotes que vencem em 90 dias); e `transfers` (destino sugerido, regra e motivo). Produtos de família aparecem pelo mestre. 401 sem sessão, 403 sem leitura dos módulos. Regras em [Visão geral](dashboard-bi.md) |
| GET /api/inicio/areas | OverviewView. `AreaIndicators` da Visão geral: `today`; `purchases` (`open` SCs, `items` a receber, `late` itens atrasados, `withoutTerm` itens sem data); `invoices` (`listed` notas na lista do Trello, `pending` com pendência, `readAt`), cada área é nula para quem não a consulta; e `replenishment`, com `site` (997 e 998) e `products` sem saldo ou críticos. 401 sem sessão, 403 sem leitura dos módulos |
| GET /api/estoque/classificacao | Qualquer funcionalidade de consulta com tabela de produtos (OverviewView, StockView, AnalysisView, CriticalityView, ReplenishmentView, CountsView, PurchasingView, SolicitationsView ou ImportsView). `ProductClasses` para o [filtro geral](itens-em-estoque.md#filtro-geral-por-tipo-e-espécie): `products` (código, `typeId` e `species` em vigor, só dos produtos que o usuário vê) e os `types`, `species` e `groups` usados por eles |
| GET /api/estoque/itens | StockView. Lista de produtos por família com filtros combináveis e paginação no servidor. `StockItemsPage`: `rows`, `page`, `pages`, `summary` (totais do resultado e contagem por situação), `options` (valores existentes para os filtros), `rules` e `freshness`. Parâmetros e regras em [itens em estoque](itens-em-estoque.md) |
| GET /api/estoque/atencao | AnalysisView. `AttentionReport`: um produto por família com `kinds` (ocorrências), `delivery` (SC que explica) e `price` (compra atual contra a média corrigida), `counts` por ocorrência, `limits`, `ipcaThrough`, `rules` e `freshness`. Regras em [análise de estoque](analise-estoque.md) |
| GET e POST /api/estoque/atencao/limites | Leitura com AnalysisView ou CatalogView; gravação com CatalogEdit e acesso completo, com CSRF. `coverageDays` de 1 a 3.650 e `priceIncrease` de 0 a 1.000 |
| GET /api/estoque/criticos/sem-entrada | InvoicesView. `AwaitingEntryList` para o PDF de críticos: `readAt` (última leitura completa do Trello) e `rows`, um por produto e nota, com `itemId` do mestre da família, código, nome e unidade do produto registrado, `invoice`, `supplier`, `quantity` (soma das SCs) e `receivedOn` (a mais recente). Só notas da lista do acompanhamento com a entrada no sistema pendente no checklist. 403 para Consulta |
| POST /api/estoque/criticos/{itemId}/retirada e /retorno | AnalysisEdit, com CSRF. Retira o produto da lista de críticos por 15 dias, para todos, com `reason` opcional (até 200 caracteres), ou devolve. 204; repetir não muda nada. Produto inexistente devolve 404 na retirada |
| GET /api/estoque/produtos | StockView, InvoicesEdit ou CatalogView. `busca` (até 100 caracteres). Até 12 `ProductHit` (`itemId`, `code`, `name`, `unit`, `active` e, no filho, `masterCode` e `masterName`): código exato, código que começa ou contém os dígitos, ou nome em que cada palavra digitada começa uma palavra, sem acento. Ativos e mestres primeiro. Busca vazia devolve lista vazia |
| GET /api/estoque/produtos/{codigo} | StockView. `ProductSheet` do mestre da família do código, numa transação de leitura repetível: `product`, `highlight` (código do filho aberto), `status`, `rules` do cadastro, `kpis`, `family` (membros, participação e sugestões), `locations`, `lots`, `consumption` (12 meses com `null` para mês sem relatório, média, tendência, 60 dias e setores), `projection` (90 pontos de saldo no fim do dia, nível de 15 dias e eventos), `purchases` (pedidos em aberto, solicitações, entradas com nota e preços), `alerts` estruturados, `thresholds`, `freshness` e `editable` (perfil de edição). 404 para código inexistente. Regras em [ficha do produto](ficha-produto.md) |
| GET /api/estoque/familias | StockView. `FamilyOverview`: mestres "(M)" ativos (`masters`), filhos vinculados (`linked`), sugestões pendentes do vinculador (`suggestions`, com `high` para alta confiança e `evidence` com princípio, dose, forma e unidade conferidos) e famílias confirmadas (`families`, com último autor e data). Regras em [arquitetura](arquitetura.md#famílias-mestrefilho) |
| POST /api/estoque/familias/vinculos | StockEdit, com CSRF. `FamilyLinkInput` (`itemId` do filho, `masterItemId`). Confirma a sugestão ou cria o vínculo manual. 204; 400 com ids inválidos; 404 sem produto; 409 com o motivo em `title` (unidade incompatível, mestre que já é filho, filho que já é mestre ou filho em outra família) |
| POST /api/estoque/familias/recusas | StockEdit, com CSRF. Recusa a sugestão ou desfaz o vínculo confirmado; o par não volta a ser sugerido. 204, 400 ou 404 |
| GET /api/estoque/configuracoes/estoques | CatalogView. `StockSites`: estoques ativos (`sites`) e permissão de edição (`editable`). Cada estoque (`StockSite`) traz o papel gravado no pedido de compras (`purchaseRole`: 0 incluído, 4 carrinho/maleta/kit, 5 outro estoque; 1 Nutrição, 2 CME e 3 Hemodiálise só em dados anteriores a 17/12/2026; `null` pendente), se o papel foi gravado (`roleSaved`), quantos produtos têm saldo nele (`products`), quantos estão vinculados (`linked`) e quantos o setor pede (`sectorOrders`). Estoque pendente traz a sugestão (`suggestedRole`, `suggestionReason` e, para carrinho, `similar`). |
| GET /api/estoque/configuracoes/classificacao | CatalogView. `CatalogTerms`: tipos (`types`), espécies (`species`) e grupos em ordem (`groups`), com quantos produtos usam cada um; `counts` (produtos, a confirmar, sem tipo e com alerta), `editable`, `termsEditable` (tipos, espécies e grupos), `criticalityEditable` e `typeRequired` (só administrador pode deixar um produto sem tipo gravado). `system` marca os registros que as sugestões usam. |
| GET /api/estoque/configuracoes/produtos?busca=&tipo=&especie=&semEspecie=&criticidade=&semCriticidade=&reposicao=&estoque=&situacao=&limite= | CatalogView. `CatalogPage`: produtos em ordem de nome, com o tipo, as espécies e a origem em vigor. `especie` se repete: no mesmo grupo vale qualquer uma; entre grupos, o produto precisa atender a todos. `criticidade` é 0 (X), 1 (Y) ou 2 (Z). `reposicao`: `Automatic`, `Always` ou `OnDemand`. `estoque=reposicao` junta 997, 998 e 1059. `situacao`: `Review` (a confirmar), `NoType`, `Alert`, `Excluded` (fora da Reposição) ou `Saved`. `limite` de 1 a 1.000 (padrão 40). `total`, `codes` e `itemIds` cobrem todo o filtro. |
| GET /api/estoque/configuracoes/produtos/{codigo} | CatalogView. `CatalogProductDetail` do código exato, com os zeros à esquerda: produto, saldo, valor, regras (`settings`), alertas, sugestão do Fiora, autor e data do tipo, versão da criticidade e mestre da família. 404 para código inexistente. |
| POST /api/estoque/configuracoes/produtos/{itemId} | CatalogEdit, com CSRF. `CatalogProductInput`: regras, tipo, espécies, forma de reposição, `classifiedAt` lido e, se mudou, a criticidade (com CriticalityEdit). Grava tudo ou nada. Tipo vazio apaga o gravado e o produto volta à sugestão. 204; 400, 403, 404, 409 (mudou em outra sessão) ou 422. |
| POST /api/estoque/configuracoes/produtos/lote/previa e /produtos/lote | CatalogEdit, com CSRF. `BulkInput`: `itemIds` (1 a 20.000) e `action` (`SetType`, `AddSpecies`, `RemoveSpecies`, `SetRestock` ou `Confirm`). A prévia só calcula. 200 com `BulkResult`: `changed`, `same`, `noType` (fora, por falta de tipo), `confirmed` (sugestões gravadas junto) e, ao gravar, `undo`. |
| POST /api/estoque/configuracoes/produtos/lote/desfazer | CatalogEdit, com CSRF. Recebe o `undo` do lote e volta os produtos ao que eram. Quem foi alterado depois fica como está. 200 com `{ restored, kept }`. |
| GET /api/estoque/configuracoes/carrinhos | AnalysisView ou CatalogView. `KitOverview`: data de hoje, janela da troca (90 dias), tipos confirmados com estoques e composição, grupos sugeridos com o núcleo, lotes que vencem na janela e permissão de edição. Requer acesso aos módulos. |
| POST /api/estoque/configuracoes/carrinhos e /carrinhos/{id} | CatalogEdit com acesso completo, com CSRF. Cria ou atualiza um tipo (`KitTypeInput`: nome único, estoques classificados como carrinho e produtos com quantidade positiva de até 3 casas). 200 com `{ id }`, 400 com o motivo, 404 para tipo inexistente. |
| POST /api/estoque/configuracoes/carrinhos/{id}/exclusao | CatalogEdit com acesso completo, com CSRF. Exclui o tipo e solta os estoques. 204 ou 404. |
| POST /api/estoque/configuracoes/estoques/{id}/pedido | CatalogEdit, com CSRF. Grava se o estoque entra no pedido (`{ "role": 0 | 4 | 5 }`); `null` deixa o estoque pendente, fora do saldo. 1, 2 e 3 (setores antigos) e papel desconhecido dão 400; estoque inexistente, 404. Pedidos já gerados mudam só ao recalcular. |
| POST /api/estoque/configuracoes/estoques/{id}/nome | CatalogEdit, com CSRF. `{ "name": "..." }`, de 1 a 120 caracteres, sem quebra de linha. Nome mostrado nas telas; o código continua o do espelho. 204, 400 ou 404. |
| GET /api/estoque/configuracoes/estoques/{id}/produtos?busca=&limite=&soltos= | CatalogView. `StockProducts`: código, nome, papel e produtos do estoque. Vinculados (o estoque padrão do produto conta como vínculo), com `sectorOrder` (pedido pelo setor, só em estoque incluído) e `inherited` (marcação vinda da antiga aba Quem pede). Sem vínculo, os que têm saldo nele e os que a aba Quem pede mandava para o setor dele, com `hint`. `busca` filtra os vinculados por nome ou código; `limite` e `soltos` (1 a 1.000, padrão 40) cortam as duas listas. `linked`, `sectorOrders`, `found` (vinculados que passam na busca) e `looseIds` (todos os sem vínculo, para o "Vincular todos") não dependem do corte. 404 para estoque inexistente. |
| POST /api/estoque/configuracoes/estoques/{id}/produtos/{itemId} | CatalogEdit, com CSRF. `StockProductInput` (`linked`, `sectorOrder` opcional). Vincula, desvincula ou marca o produto como pedido pelo setor; muda a versão do catálogo do produto quando algo muda. 204; 400 em estoque desativado sem vínculo; 404; 422 ao desvincular o estoque padrão ou marcar setor em estoque fora do pedido. |
| POST /api/estoque/configuracoes/estoques/{id}/produtos/vinculos | CatalogEdit, com CSRF. `StockLinksInput` (`itemIds`, de 1 a 5.000). Vincula de uma vez, numa transação, os produtos informados (o "Vincular todos" da lista sem vínculo). Já vinculados e códigos inexistentes são ignorados; a marcação de setor não muda. A versão do catálogo muda em cada produto que ganha vínculo. 200 com `{ linked }` (quantos ganharam vínculo agora); 400 sem produtos, acima do limite ou em estoque desativado; 404 para estoque inexistente. |
| POST /api/estoque/configuracoes/tipos, /especies e /grupos (e /{id}) | CatalogEdit com acesso completo; criar tipo, só administrador, com CSRF. Cria ou altera. Tipo: `name`, `warehouse` (abastecido pelo Almoxarifado; senão, CAF) e `active`. Espécie: `name`, `groupId`, `inReplenishment` e `active`. Grupo: `name`. 200 com `{ id }`; 400 para mudança proibida em registro do sistema; 404; 409 para nome repetido. |
| POST /api/estoque/configuracoes/{tipos,especies,grupos}/{id}/exclusao | CatalogEdit com acesso completo, com CSRF. Exclui o que não está em uso. 204; 400 para registro do sistema; 404; 409 em uso. |
| POST /api/estoque/configuracoes/grupos/ordem | CatalogEdit com acesso completo, com CSRF. `{ "ids": [...] }` com todos os grupos, na ordem nova. 204 ou 409. |
| GET /api/importacoes/historico | ImportsView ou PurchasingView. Histórico mensal dos três relatórios por registro decrescente e ID. `pagina` iniciada em 1, 25 registros |
| POST /api/importacoes/{kind}/previa | ImportsEdit, com CSRF. Multipart com `arquivo` e `competencia` no formato AAAA-MM-01. Retorna prévia, issues e ticket quando confirmável |
| POST /api/importacoes/{kind}/confirmacao | ImportsEdit, com CSRF. JSON com `ticket`. Retorna resultado do serviço, 200 ao concluir ou 422 com issues |
| POST /api/importacoes/{kind}/descarte | ImportsEdit, com CSRF. JSON com `ticket`. Descarta a prévia e retorna 204 |
| POST /api/importacoes/estoque/pdf | ImportsEdit, com CSRF. Multipart com `arquivo`, o espelho R_CONF_LOTE em `.csv` (recomendado) ou `.pdf`; o caminho mantém `pdf` por compatibilidade. 200 com nome, quantidade de itens e `differences` (produtos com estoque atual até 2 unidades ou 1% acima da soma dos lotes, aceitos com aviso) após gravação. Também grava a fotografia diária por lote em `stock_snapshots` |
| GET /api/inteligencia/saude-dados | ImportsView. Somente leitura. `DataHealthReport` com `asOf` (data de Brasília), `sources` (atualidade de consumo, espelho, entradas e preços, com `status` EmDia, Atencao, Atrasado ou SemDados) e `checks` (verificações de qualidade com contagem, severidade, impacto e até 10 exemplos) e `units` (unidades distintas do cadastro ativo e das entradas dos últimos 90 dias, como estão gravadas, com quantidade de produtos e um exemplo). Regras em [Fase 2](intelligence/phase-02-data-health.md) |
| GET /api/inteligencia/abc-xyz | AnalysisView ou CriticalityView. `de` e `ate` opcionais (AAAA-MM-01). `AbcXyzReport` com período, competências disponíveis, classes ABC e, por produto, valor, participação, regularidade do consumo, padrão de demanda semanal (`pattern`: tipo, semanas, ADI e CV², P4) e criticidade atual. `canEditCriticality` indica CriticalityEdit. Regras em [S10](intelligence/phase-03-abc-xyz.md) |
| GET /api/compras/pedidos | PurchasingView com acesso completo. `concluidos` opcional: sem ele, vêm todos. Resumo com a situação (`status`: `Aprovado`, `ProdutosPendentes` ou `AguardandoSc`), os produtos com compra que já estão numa SC vinculada (`approved`) e os que faltam (`pending`), tipos concluídos (`finishedStages`), total de tipos do pedido (`stages`), valor e indicação de preço parcial |
| POST /api/compras/pedidos | PurchasingEdit com acesso completo, com CSRF. `id` (GUID do formulário, torna a criação idempotente), `description`, `reference`, `notes` e `transfersCheckedAt` (obrigatório: quando as transferências em aberto foram conferidas no Soul MV; não pode estar no futuro). Cria e calcula uma etapa para cada tipo de produto em uso: `section` é o id em `product_types`, e `name`, o nome do tipo quando foi calculada. Pedidos anteriores a 28/12/2026 mantêm as etapas da época, com `section` a partir de 1.000.000; retorna `OrderDto` |
| GET /api/compras/pedidos/{id} | PurchasingView com acesso completo. `OrderDto`: cabeçalho, versão, etapas com parâmetros e pendências, linhas para revisão com consumo dos 3 meses anteriores, conferência das transferências e hora do espelho em uso (`transfersCheckedAt`, `transfersCheckedBy`, `mirrorImportedAt`, `mirrorBeforeTransfers`), produtos sem tipo (`unclassified`), tipos do cadastro (`types`: `id`, `name`, `active`) e se o usuário pode mudar o tipo por aqui (`canClassify`), estoques que pedem algum produto do pedido (`sectors`: `code`, `name`), produtos pedidos pelo setor (`sectorItems`, fora da sugestão; `section` −5, ou −2 a −4 em pedidos antigos; `stocks` com os códigos dos estoques e `sector` com os nomes), estoques pendentes de classificação com saldo (`pendingStocks`, fora do saldo), mudanças de tipo e de Configurações → Estoques ainda não aplicadas (`configChanges`: produto, seção atual `from`, seção pela configuração `to` e estoques), `status`, SCs vinculadas (`solicitations`: `id`, `number`, `issuedOn`) e `canEdit`. Cada linha traz `confirmed`, verdadeiro quando o produto está numa SC vinculada |
| GET /api/compras/pedidos/{id}/itens/{itemId}/contexto | PurchasingView com acesso completo. `ItemContext` dos detalhes do produto, somando a família: `stock` e `stocks` (estoque, quantidade e `counts`, falso quando fica fora do saldo do pedido), `entries` (últimas entradas de compra, com nota, código da entrada e SCs do comprovante), `pending` e `solicitations` (SCs em aberto com a quantidade pendente) |
| POST /api/compras/pedidos/{id}/solicitacoes | PurchasingEdit com acesso completo **e** SolicitationsEdit, com CSRF. Multipart com `pdf` e `quotation` opcional. Guarda a SC como em `/api/compras/solicitacoes/arquivo` e a vincula ao pedido, mesmo com a revisão concluída. Retorna o `OrderDto`; 400 quando o PDF não é uma SC |
| POST /api/compras/pedidos/{id}/solicitacoes/{solicitationId}/exclusao | PurchasingEdit com acesso completo, com CSRF. Desfaz o vínculo; a SC continua guardada. Retorna o `OrderDto` |
| POST /api/compras/pedidos/{id}/exclusao | PurchasingEdit com acesso completo, com CSRF. Apaga o pedido com cálculos, ajustes e vínculos. As SCs e as entregas não mudam. 204, ou 404 sem pedido |
| GET /api/compras/pedidos/{id}/itens/{itemId}?versao= | PurchasingView com acesso completo. Memória do cálculo do produto (`PurchaseCalculation`). Inclui `protection` (padrão de demanda, nível, método e reserva estatística), `kits` e `position` (espécie, classe e subclasse e mínimo/máximo do CAF na posição mensal mais recente, lidos na hora). 409 se a versão mudou |
| POST /api/compras/pedidos/{id}/recalcular · /etapas/{s} · /etapas/{s}/conclusao · /revisao · /itens/{itemId}/ajuste · /itens/{itemId}/conferencia | PurchasingEdit com acesso completo, com CSRF. `version` do pedido. Retornam o `OrderDto` atualizado; 409 em versão desatualizada ou regra violada, 404 sem pedido. `/etapas/{s}` aceita só etapas do pedido; `serviceLevel` verdadeiro troca a segurança manual pelo nível de serviço de cada produto (P5). |
| POST /api/compras/pedidos/{id}/itens/{itemId}/tipo | PurchasingEdit com acesso completo **e** CatalogEdit, com CSRF. `version` do pedido e `typeId` (tipo ativo). Grava o tipo no cadastro do produto, com as espécies mantidas e o histórico de sempre, e leva o produto à etapa desse tipo, calculado na hora; a etapa nasce se ainda não existir. 409 em versão desatualizada, produto que já está nesse tipo ou tipo desativado |
| POST /api/compras/pedidos/{id}/configuracao | PurchasingEdit com acesso completo, com CSRF. `version` do pedido. Aplica as `configChanges`: quem mudou de tipo vai para a etapa do tipo novo e leva a quantidade ajustada, para conferir; produtos marcados vão para o pedido do setor (−5) e os desmarcados voltam ao tipo deles, calculados na hora. Etapa que esvazia sai do pedido. 409 quando não há mudança ou a versão mudou |
| GET /api/importacoes/posicao | ImportsView. Posição mensal mais recente (`latest`): data, arquivo, total, produtos, códigos fora do cadastro (`unknown`), produtos com tipo pela espécie (`withType`), dia do espelho comparado (`mirrorDay`, nulo sem espelho do mesmo dia), estoques, diferenças por produto e estoque e mínimos e máximos do CAF (`references`); datas importadas (`dates`) e `editable` |
| POST /api/importacoes/posicao | ImportsEdit, com CSRF. Multipart com `arquivo` (R_POS_EST em CSV, até 10 MB) e `data` (aaaa-mm-dd, não futura). Substitui a posição da mesma data. 200 com o resumo; 400 sem arquivo ou data; 422 com a linha e a regra violada |
| GET /api/compras/solicitacoes?de=&ate=&todas= | SolicitationsView. SCs do Soul MV emitidas no período (sem datas, os últimos 3 meses; acima de 3 meses ou fim antes do início, 400). Sem `todas`, só as em aberto, parciais e a confirmar. Traz `solicitations`, `total`, `scan`, `editable`, `from` e `to` ([regras](solicitacoes-compra.md)) |
| GET /api/compras/entregas?de=&ate= | SolicitationsView. Uma linha por item das SCs do período, com o mesmo limite: `requested`, `received`, `missing`, `status` (`Pendente`, `EntregaParcial`, `AConfirmar`, `Recebido`, `Cancelado`), `marked` (situação marcada à mão), `expected` e `expectedFrom` ("Comprador" ou "Cotação"), `deadline`, `daysLate`, `supplier`, `destination`, `note`, `version`, `arrivals` e `others` (entradas de outro fornecedor, que não contam) ([regras](acompanhamento-entregas.md)) |
| POST /api/compras/entregas | SolicitationsEdit, com CSRF. `solicitationId`, `code`, `unit`, `version` e os campos anotados: `expected`, `status`, `supplier` (até 255), `note` (até 300). Campo vazio volta para a cotação ou para o cálculo. 200 com a linha atualizada; 400 com a regra violada; 404 se o item saiu da SC; 409 se outra pessoa alterou antes ou a SC está encerrada |
| GET /api/compras/entregas/historico?solicitacao=&codigo=&unidade= | SolicitationsView. Alterações do item, da mais recente para a mais antiga, com usuário, data e hora |
| GET /api/inteligencia/acuracia | AnalysisView. Avaliação retrospectiva desde 01/2026: pontos (`origins`), período (`from`, `to`), horizonte de 30 dias, produtos sem preço (`unpriced`), WAPE e viés do Fiora e da planilha (`overall`, `byPattern`, `byAbc`, `byType`, com `fioraBetter`), cobertura e giro por tipo (`stocks`), perda por validade dos últimos 6 meses (`losses`) e disponibilidade nos dias com espelho (`availability`) |
| GET /api/inteligencia/criticidade/{itemId}/historico | CriticalityView. Últimas 20 alterações, com autor e justificativa |
| POST /api/inteligencia/criticidade/{itemId} | CriticalityEdit, com CSRF. `criticality` (0 = X, 1 = Y, 2 = Z; omitido retira), `expectedVersion` e `reason` opcional. 200 com a nova versão, 403, 404 ou 409 em decisão concorrente |

Use `Consumo`, `Financeiro` ou `Entradas` em `{kind}`. Envie o ticket protegido ao confirmar. O identificador interno do relatório sozinho não autoriza a operação. Permissões e CSRF também são verificados na confirmação.

Em toda escrita, obtenha o token de `/api/auth/csrf` na mesma sessão e envie-o em `X-CSRF-TOKEN`, inclusive no login e logout. O cliente usa URLs relativas e cookies HttpOnly. O cookie exige Secure em produção. Nenhum token de sessão é armazenado em localStorage. A interface de login pode voltar à rota privada originalmente solicitada.

Erros de transporte e de validação usam códigos HTTP e ProblemDetails. A prévia usa `canConfirm` e as issues de negócio do serviço. O status 401 sinaliza sessão ausente ou login recusado, 403 indica funcionalidade não liberada, 404 inclui o que está fora do acesso do usuário, 400 indica entrada ou CSRF inválido e 413 indica excesso do limite de transporte. Rotas de API inexistentes retornam 404. Em operações longas propague o CancellationToken até o ponto em que o serviço aceita cancelamento. Para a relação de contratos ainda internos consulte o [inventário](arquitetura.md).

## Reposição

| Operação | Contrato |
| --- | --- |
| `GET /api/reposicao/diaria` | Requer acesso aos módulos. `DailyPlan`: data de hoje, hora do espelho (`mirrorAt`, nula sem espelho), meta em dias (`coverageDays`), janela de consumo (`consumption`: primeiro e último mês, meses usados, meses recentes e meses parciais), contagem dos controlados e dos de abastecimento direto fora da lista, `editable` e, para 997 e 998, os produtos (`sites[].products`). Cada produto traz tipo (`kind`, nulo sem tipo), `review` (tipo sugerido pelo nome ou sem sugestão), saldo utilizável, consumo diário, anual e recente, mínimo, meta, necessidade, cobertura em dias, `status` (`Replenish`, `Partial`, `NoStock`, `Separated`, `Stocked`, `NoConsumption` ou `UnitMismatch`), `lines` por origem (`source` 1059, 999, 996 ou nulo sem tipo; quantidade; lotes FEFO com validade; `pick` com id, hora e autor quando marcada), `shortfall`, `unitMismatch` e `expiresBy` (validade do primeiro lote do destino que vence em até 2 dias). Regras em [Reposição](reposicao.md#sugestão-diária-do-997-e-do-998). |
| `GET /api/reposicao/fracionamento?dias=` | Requer acesso aos módulos. `HubPlan`: pedido do 1059 à CAF e ao Almoxarifado para cobrir o 997 e o 998 por `dias` (de 1 a 30; padrão 7; fora disso, 400). Traz data de hoje, `mirrorAt`, `coverageDays`, `consumption`, as contagens fora da lista, `editable` e `products` no formato de `DailyProduct`: `usable` e `coverage` são do 1059, `daily`, `annual` e `recent` somam os dois destinos, `target` é o que o 1059 entrega na cobertura mais o mínimo dele, `need` é o pedido, `lines` vêm da CAF (999), do Almoxarifado (996) ou sem origem (sem tipo) e `expiresBy` é a validade do primeiro lote do 1059 que vence na cobertura. Regras em [Reposição](reposicao.md#pedido-do-1059). |
| `GET /api/reposicao/indicadores` | Requer acesso aos módulos. `ReplenishmentIndicators`: data de hoje, `mirrorAt`, `historyDays` (14), `stocks` (997, 998 e 1059, cada um com `criticalBelow` e `regularFrom` em dias e, por tipo, quantos produtos estão em `empty`, `critical`, `attention`, `regular` e `noConsumption`; `kind` nulo só aparece com produto sem tipo), `history` (por dia e destino, `products` com meta e `stocked` com saldo para ela no espelho do dia, os dois nulos sem espelho, e os produtos marcados no dia vindos do 1059, `fromHub`, e da CAF ou do Almoxarifado, `fromSuppliers`) e `priorities` (todos os produtos a repor no 997 e no 998, da menor para a maior cobertura; a tela mostra os 8 primeiros, depois do filtro geral). Regras em [Reposição](reposicao.md#indicadores). |
| `POST /api/reposicao/separacoes` | Requer edição operacional e CSRF. `PickInput`: `id` (UUID gerado pelo cliente), `destination` (997, 998 ou 1059), `source` (1059, 999 ou 996; para o 1059, só 999 ou 996), `itemId`, `unit` e `lots` (de 1 a 20, com `batch` de até 100 caracteres e `quantity` positiva com até três casas, sem lote repetido). 204 ao gravar ou repetir o mesmo envio; 400 com entrada inválida ou produto fora da reposição; 404 para produto inexistente; 409 quando a unidade mudou, o produto não está vinculado ao destino, outra pessoa já marcou a mesma origem e destino ou o mesmo `id` chega com outros dados. |
| `POST /api/reposicao/separacoes/{id}/exclusao` | Requer edição operacional e CSRF. Desfaz a marcação. 204 também quando ela não existe; 409 quando um espelho foi importado depois dela. |
| `GET /api/reposicao/avisos` | Requer acesso aos módulos. `ReplenishmentAlerts`: data de hoje, `mirrorAt`, as janelas (`usageDays`, 7, das saídas de lote; `expiryDays`, 30, dos vencimentos; `accuracyDays`, 28, e `accuracyTarget`, 95, das contagens), `mirrorDays` (espelhos diários na janela das saídas; com menos de 2, não há saída para comparar), `review` (produtos com tipo a confirmar) e `alerts`, do mais grave ao informativo. Cada aviso traz `kind` (`Expired`, `FefoOrder`, `ExpiresUnused`, `NegativeBalance`, `LowAccuracy`, `ControlledInHub`, `DirectInHub`, `UnlinkedBalance` ou `UnitMismatch`), `level` (`Critical`, `Warning` ou `Info`), `site` (997, 998 ou 1059), produto (`itemId`, `code`, `name`, `unit`) e `lots` (`batch`, `expiry`, nula sem validade, `quantity` e, no vencimento, `left`, o que sobra). No FEFO, `first` é o lote que devia sair, com o saldo do último espelho, e `day` é o espelho da saída. `amount` é o saldo fora do lugar ou a sobra no vencimento, `rate` é o consumo diário da projeção, e `checks` e `matches` são as contagens e os acertos. Regras em [Reposição](reposicao.md#avisos). |
| `GET /api/reposicao/{estoque}/contagens` | Requer acesso aos módulos. Para 997, 998 ou 1059 (outro código retorna 400), `StockCheckSheet`: `stock`, `from` e `today` (a janela de 28 dias) e `items`, os produtos que podem ser contados no estoque, por nome, com `balance` (saldo do sistema em todos os lotes), `checks` (contagens na janela) e `matches` (as que bateram). Regras em [Reposição](reposicao.md#contagens). |
| `POST /api/reposicao/{estoque}/contagens` | Requer edição operacional e CSRF. `PhysicalCheck`: `id` (UUID da conferência), `itemId`, `expected` (saldo total exibido), `counted` e `unit`. Registra data e autor da sessão. Sucesso ou repetição idêntica retorna 204. Código de estoque inválido ou entrada inválida retornam 400; produto inexistente ou que não pode ser contado no estoque, 404; conflito de saldo, unidade ou identificador, 409. |

A leitura de configurações de produtos expõe `settings.defaultStock` (código), `settings.stocks` (códigos de todos os estoques vinculados, padrão primeiro), `catalogVersion` e `directTo997`. Para editar esses campos, devolva as versões do catálogo e da regra de exportação. O padrão e os vínculos aceitam qualquer estoque ativo; 997, 998 e 1059 são criados se faltarem, e estoque desativado só permanece se já estava vinculado. Código desconhecido retorna 400. O padrão precisa estar em `stocks`, e lista não vazia exige padrão. Estoque padrão nulo com `stocks` vazio remove os vínculos. Sem `stocks`, os vínculos salvos não mudam. A opção de abastecimento direto exige 997. Clientes antigos que não enviam a versão do catálogo preservam o vínculo e a regra de abastecimento. Produtos anteriores aos vínculos tratam o estoque padrão como vinculado.

A contagem física é aceita nos estoques de reposição vinculados ao produto com estoque padrão e, no 1059, quando há algum deles vinculado. Na ficha do produto, `rules.stocks` lista código e nome de cada estoque vinculado.

### Indicadores do Dashboard

`GET /api/estoque/indicadores?mes=2026-11-01` exige a política de leitura de módulos. A competência é opcional e inicia no mês anterior ao atual em Brasília. Informe o primeiro dia de um mês até a competência corrente. A leitura usa uma única transação PostgreSQL com isolamento de leitura repetível. O retorno inclui seis competências de conferências, giro institucional e por tipo (`types`), data do espelho e exposição atual ao vencimento (uso projetado pelo consumo da família, lotes de todos os membros por validade).

### Captura de NF-e

`POST /api/notas-fiscais/captura` exige HTTPS, sessão Identity, `InvoicesEdit` e `X-CSRF-TOKEN`. Envie JSON com o campo `chave` de 44 dígitos, sem formatação. O limite do corpo é 1 KiB. O backend consulta exclusivamente o [Portal Danfe](https://portaldanfe.com/api-danfe) pelo endpoint gratuito de consulta.

O sucesso HTTP 200 indica que o backend processou os documentos. O navegador ainda precisa gravá-los. A resposta `CapturedInvoice` contém `fornecedor`, `cnpj`, `numero`, `serie`, `emissao` (AAAA-MM-DD), `valorTotal`, `situacao`, `irregular`, `originalFiscalVerificado` (sempre falso nesta versão), `pdf` e `xml` em Base64 e `tracked`, que indica o registro na central de acompanhamento. A resposta usa `Cache-Control: no-store`. O destinatário e a chave completa não são campos do DTO de saída.

| HTTP | Tratamento |
| --- | --- |
| 400 | Confira HTTPS, CSRF, chave, modelo 55, dígito verificador e período de emissão. |
| 401 ou 403 | Verifique a sessão e a autorização operacional. |
| 404 | A nota não foi encontrada. |
| 429 | Respeite os segundos indicados por `Retry-After`. Inclui consulta repetida e limites locais ou do Portal. |
| 502 | O retorno é inválido ou diverge da identificação solicitada. |
| 503 | A integração está desligada ou o serviço está indisponível. |
| 504 | O tempo da consulta se esgotou. |

`POST /api/notas-fiscais/arquivo` lê a NF de um PDF escolhido pela pessoa, com as mesmas exigências, sem consultar o Portal. Multipart com `Pdf` (até 20 MiB) e `Chave` opcional, para o PDF sem texto. Retorna `InvoicePdf` com `chave`, `fornecedor`, `cnpj`, `numero`, `serie`, `emissao`, `valorTotal`, `vencimentos`, `informacoes` e `tracked`. O que o PDF não traz vem nulo; `chave` nula pede a digitação. Retorna 400 para PDF inválido ou chave digitada diferente da que está no PDF. `tracked` só é verdadeiro com fornecedor, emissão e total.

Não registre corpos de requisição ou resposta desta rota em proxies, rastreamento ou serviços de telemetria. Consulte a [descrição do módulo](captura-nfe.md).

## Notas Fiscais de OPME

Prefixo `/api/opme`, com `InvoicesEdit`, CSRF nos POST e respostas sem cache. A chave da NF vai sempre no corpo. Os lotes de PDF são multipart com o campo `Pdfs`. Regras em [OPME](opme.md).

| Método e caminho | Entrada e resultado |
| --- | --- |
| POST `/notas` | Lote de DANFEs. `OpmeInvoice[]`, na mesma ordem: chave, valores, vencimentos, paciente, cirurgia e `warning` |
| POST `/boletos` | Lote de boletos. `OpmeSlip[]`: documento, valor, vencimento e beneficiário |
| POST `/vinculos` | `invoices` e `slips` já lidos. `OpmeSlipLink[]` com `level`: `nota`, `unico` ou `ordem` |
| POST `/relatorios` | Lote e `Metadata` com o tipo e os dados da nota. `OpmeReport[]` com `matches` e `evidence`. Na saída, `matches` exige `NF` e o número da nota nas Observações, e `number` traz as notas citadas |
| GET `/processos?ano=` | Processos do ano, com documentos, o que falta e a situação |
| POST `/processos` | Grava o andamento. Campo ausente mantém o valor; `payment` vazio apaga |
| POST `/registro` | O que já existe da nota: processo e avisos |
| POST `/cartao/preparar` | Quadro, listas, etiquetas e modelos (o do OPME primeiro, mesmo oculto), com `status` `pronto`, `registro`, `encontrado` ou `criado` |
| POST `/cartao` | Cria o cartão. 202 com `registro` ou `encontrado` se faltar `confirmed`; `useCard` aproveita o cartão existente |
| POST `/anexos` | Um PDF, com `Key`, `Kind` e `Name`. Troca o anexo anterior do mesmo tipo |
| POST `/sincronizar` | Busca as versões assinadas e atualiza o cartão. Devolve o que gravar na pasta |
| GET · POST `/fornecedores` | Nome curto e dados para pagamento por CNPJ. O POST substitui o cadastro inteiro do CNPJ |

Trate 400 para dado inválido ou falta de HTTPS, 409 para operação em andamento ou resultado incerto e 502 a 504 para Trello e Autentique.

## Usuários

Prefixo `/api/usuarios`, só administrador (403 para os demais), com CSRF nos POST. Regras em [acesso](acesso.md).

| Método e caminho | Entrada e resultado |
| --- | --- |
| GET `/` | `UserDirectory`: `users`, `features` (lista com área, texto, dependência e se pede acesso completo), `stocks`, `types`, e os produtos ativos que só administradores veem (`withoutType`, `withoutStock`) |
| POST `/` | `NewUserInput` (`username`, `name`, `email`, `admin`, `features`, `stocks`, `types`). 200 com `id` e a senha provisória, mostrada só aqui; 400 com a regra violada; 409 para usuário ou e-mail repetido |
| POST `/{id}` | `UserInput`, com a `version` lida. 204; 400; 404; 409 se mudou em outra sessão ou se é o último administrador ativo |
| POST `/{id}/desativacao` · `/{id}/reativacao` | 204; 404; 409 para o último administrador ativo |
| POST `/{id}/senha` | 200 com a nova senha provisória. Encerra as sessões e tira o bloqueio |
| GET `/auditoria?usuario=&pagina=` | `AuditPage`, 25 por página: `at`, `actor`, `target`, `action`, `before` e `after` |

## Assinaturas no Autentique

As rotas exigem `InvoicesEdit`, HTTPS, sessão Identity e respostas sem cache. Todos os POST exigem o token CSRF da sessão. Os endereços não incluem chaves fiscais ou links.

| Método e rota | Contrato |
| --- | --- |
| GET `/api/autentique/configuracao` | Retorna Enabled, Configured, Sandbox e signatários padrão. Configured indica presença de credencial, sem verificar a autenticação externa. |
| POST `/api/autentique/configuracao` | Somente Admin. Recebe SigningDefaults com três responsáveis, cada um com field, name, email e role. Retorna 204. |
| POST `/api/autentique/envios` | Multipart com um único pdf processado de até 20 MiB e metadata em JSON com key, title, sandbox, signers e regions. O servidor define o ambiente e recusa divergências. |
| POST `/api/autentique/registro` | Recebe `chave` da NF-e. Lê somente o registro local do autor no ambiente ativo. Retorna 204 sem reserva ativa, 200 com recibo ou 409 em caso de conflito. Somente `status=sent` permite avançar ao cartão. |
| POST `/api/autentique/conferir` | Recebe key e sandbox. Consulta o registro do autor. Somente uma reserva inconclusiva permite consultar o provedor sob demanda. |

O envio e a conferência retornam SigningReceipt, com 200 para solicitações registradas e 202 para resultado indeterminado. Um resultado indeterminado mantém o bloqueio de reenvio. A conferência retorna 404 se não houver reserva ativa. O envio retorna 422 se a NF já tiver registro para outro PDF. A API usa ProblemDetails para entradas inválidas, falta de autorização, conflitos e indisponibilidade. Os tipos gerados estão em `frontend/src/api/schema.d.ts`. Detalhes no [relatório do Autentique](autentique.md).

## Descoberta do Trello

A [descoberta administrativa do Trello](trello.md) exige HTTPS, sessão Identity e administrador. As respostas usam `no-store`. As consultas GET abaixo são somente leitura.

| Método e caminho | Resultado |
| --- | --- |
| GET /api/trello/status | Indicadores de configuração e último teste em memória, quando válido. Sem chamada externa |
| GET /api/trello/conexao | Teste da conta e do quadro, com horário de verificação |
| GET /api/trello/conta | Identificador, usuário e nome da conta do token |
| GET /api/trello/quadros | Quadros da conta, IDs completos, nomes, shortLinks e estado de arquivamento |
| GET /api/trello/quadro | Quadro configurado, listas com IDs, etiquetas, membros e campos personalizados com opções |
| GET /api/trello/cartoes | Cartões do quadro, incluindo arquivados, com lista e metadados de anexos |
| GET /api/trello/cartoes/{cardId}/comentarios | Comentários do cartão após conferir o quadro de origem |

Cartões e comentários retornam `items` e `nextBefore`. Se houver cursor, passe-o em `?before=` para continuar. Com uma página cheia, a página seguinte pode estar vazia. Use o ID completo do cartão.

Os códigos 401 e 403 indicam problemas na sessão ou nas permissões do Fiora. A recusa das credenciais ou da permissão externa retorna 502 com mensagem específica. Outros retornos incluem 400 para parâmetros inválidos ou HTTP sem TLS, 404 para recurso indisponível, 429 com `Retry-After`, 502 para resposta inválida, 503 para configuração ausente ou indisponibilidade e 504 para timeout.

## Cartão de pagamento da NF-e

Os quatro endpoints usam POST com JSON, HTTPS, sessão, CSRF e respostas sem cache. Exigem `InvoicesEdit`. O envio ao Autentique não é pré-requisito. O Fiora recebe a chave para localizar o recibo e o cartão. O Trello recebe somente os dados do cartão.

| Rota | Comportamento |
| --- | --- |
| `/api/trello/notas/preparar` | Recebe `key` e `sandbox`. Retorna quadro, listas ativas, etiquetas e modelos com itens. Com cartão da nota já aberto, traz `status` `existing`, `card` e `notice`; com registro sem cartão aberto, `registered` e `notice`. Não grava no Trello. |
| `/api/trello/notas/cartao` | Recebe também `templateId`, `listId`, `title`, `description`, `due` (AAAA-MM-DD), `labelIds`, `taskIds`, `checkedIds`, `quotation` e `confirmed`. Revalida a seleção e cria a cópia. Se a nota já tem cartão ou registro, só cria com `confirmed` verdadeiro; sem ele, retorna `existing` ou `registered`. |
| `/api/trello/notas/cartao/existente` | Recebe `key`, `sandbox` e `cardId`. Vincula à nota o cartão que a preparação encontrou. Retorna 409 se o cartão encontrado mudou. |
| `/api/trello/notas/checklist` | Recebe `key` e `sandbox`. Retoma apenas a conferência e o preenchimento dos itens da cópia registrada. |

O retorno 200 indica prévia disponível (`ready`), aviso a confirmar (`existing` ou `registered`) ou cartão conferido (`created`). O retorno 202 indica criação incerta (`unknown`) ou checklist pendente (`partial`). Em caso de 409, confira a conta, o ambiente e o modelo. Uma recusa explícita da criação retorna 422. Consulte [operação e recuperação](trello.md#cartao-de-pagamento).

### Acompanhamento de Notas Fiscais

Prefixo `/api/acompanhamento`. Todos os recursos exigem HTTPS e sessão. Leitura pede `InvoicesView`; gravação, `InvoicesEdit`. Todos os POST exigem `X-CSRF-TOKEN`. Respostas sem cache HTTP. Tipos gerados em `frontend/src/api/schema.d.ts`.

| Método e caminho | Entrada e resultado |
| --- | --- |
| GET `/cartoes` | `CardPanel`: cartões de nota fiscal da lista (`cards`), quantos ficaram de fora (`opme` e `others`), `readAt`, `verifiedAt` e `verifiedBy` da última verificação da lista inteira e `failure` quando o Trello não respondeu e a lista é a da última leitura. Não consulta o Autentique. |
| GET `/cartoes/{cardId}` | `InvoiceCardPage`: o cartão com documentos e signatários, checklist (`tasks`), etiquetas, `invoiceId`, série, emissão e `source` (`xml`, `pdf` ou `registro`). 404 se o cartão saiu da lista. |
| POST `/cartoes/{cardId}/checklist` | `itemId` e `complete`. Marca ou desmarca o item no Trello e retorna `InvoiceCardPage`. |
| POST `/cartoes/verificar` | `cardId` opcional e `run`. Identifica a NF pelo XML ou PDF do cartão, consulta o Autentique e anexa as versões assinadas por todos. Sem `cardId`, segue em lotes: repita com o `run` devolvido enquanto `remaining` for maior que zero. 409 com outra verificação em andamento. |
| POST `/cartoes/links` | `cards` e `signer` opcional. Links pendentes por signatário, só de quem está na vez, com `waiting` e `missing`. Exige `InvoicesEdit`. |
| POST `/painel` | `TrackingFilter` com filtros, métrica, período, ordenação e página. Retorna `TrackingResult` com 25 itens por página, indicadores e gráficos. `text=true` inclui o texto de todas as pendências filtradas. Cada linha traz `problems` (rótulo curto do que falta e `unverified` quando o Fiora não conseguiu conferir) e `cardUrl`; `issues` mantém as categorias para filtros e gráficos. `total` é nulo nas fichas criadas por cartão do Trello sem valor conhecido. |
| GET `/{id}` | `InvoiceDetail` com evidências, dados complementares, vínculos, parcelas e histórico. Cada pendência traz `label`, o mesmo rótulo curto do painel. `total` segue a mesma regra do painel. `drive` traz o vínculo da cotação com a pasta do Google Drive, quando houver. |
| POST `/xml` | Multipart com um campo `xml` de até 8 MiB e `cardId` opcional. Com `cardId`, o XML só completa a ficha criada por esse cartão e retorna 409 se a NF não corresponder. Retorna `Registration` com `id` e `existing`. |
| POST `/manual` | `ManualInvoice` com fornecedor, CNPJ, número, série, emissão e total. Retorna `Registration`. |
| POST `/referencia` | Chave e nome do PDF local, sem caminho. HTTP 204. |
| GET `/{id}/produtos` | `InvoiceProductList`: `today`, emissão da NF (`issued`) e `rows` do Registro de Produtos (produto, quantidade, `receivedOn`, `solicitation`, autor e hora). Quando a SC foi lida pelo Fiora e tem o produto, traz `solicitationId`, `solicitationSupplier`, `solicitationQuantity` e `expected`. 404 sem nota. |
| POST `/{id}/produtos` | `InvoiceProductInput` com `itemId`, `quantity` (> 0, até 3 casas), `receivedOn` (não pode estar no futuro) e `solicitation` opcional (só números, até 20). Retorna a lista atualizada. 400 para entrada inválida, 404 sem nota. |
| POST `/{id}/produtos/{productId}/exclusao` | Remove um registro da própria nota e retorna a lista. 404 se o registro já saiu ou é de outra nota. |
| GET `/solicitacoes/{itemId}` | `SolicitationOption[]`: SCs do produto emitidas nos últimos 12 meses, não encerradas nem canceladas, com `quantity`, `missing`, `supplier`, `issuedOn` e `expected`; as que ainda esperam entrega primeiro. |
| POST `/{id}/revisar` | `ReviewInvoice` com revisão atual, ação, justificativa e dados específicos da operação. HTTP 204. Ações manuais de pagamento, pagamento de parcela, devolução e encaminhamento retornam 400. |
| POST `/anexos/substituir` | `ReplaceInput` com `cardId`, `key` e `name` do PDF assinado já anexado (`<base> - ASSINADA <hash>.pdf`). Remove do cartão `<base>.pdf` e as assinaturas anteriores do mesmo documento. Retorna `ReplaceResult` com `removed` e `kept` (anexos mantidos porque o Trello recusou a exclusão). 409 se o cartão mudou ou a versão assinada ainda não está anexada. |
| POST `/pagamento/dados` | `PaymentText` com o texto das informações complementares (até 20 mil caracteres). Retorna `PaymentDetailsView` com `lines` reconhecidas (banco, agência, conta, operação, favorecido, Pix) e `block`. Não grava nada. |
| GET `/{id}/pagamento` | `CardPayment` do cartão vinculado: `current` (bloco entre os marcadores na descrição) e `suggested` (leitura das informações complementares). 409 para nota sem cartão, encaminhada ou paga. |
| POST `/{id}/pagamento` | `PaymentBlock` com `block` (até 600 caracteres, sem os marcadores). Troca só o trecho entre `--- Dados para pagamento ---` e `--- Fim dos dados para pagamento ---`; vazio remove o trecho. Retorna `CardPayment`. |
| POST `/sincronizar` | Objeto com `id` opcional. Sem `id`, também cria fichas para os cartões da lista de origem que ainda não têm nota. Retorna contadores `updated`, `failed` e `message`. Verifique falhas mesmo em HTTP 200. |
| GET `/listas` | Apenas Admin. Lista de IDs e nomes do quadro configurado. |
| POST `/opcoes` | Apenas Admin. `TrackingOptions` com limites, uma única entrada em `lists` com ID da lista e valor `Origem`, e revisão. HTTP 204. |

Trate 400 para entrada inválida, 401/403 para sessão e acesso, 404 para ficha ausente, 409 para revisão desatualizada, conflito ou duplicidade e 503 para indisponibilidade. Leituras diretas do Trello também podem retornar 429, 502 e 504. Veja [fontes, critérios e operação](acompanhamento.md).

## Arquivos da nota fiscal

Os três POSTs exigem HTTPS, usuário de operações e antifalsificação. As respostas não usam cache.

| Endpoint | Operação |
| --- | --- |
| `/api/acompanhamento/pastas` | Com corpo vazio em JSON ou filtro por id da nota ou cardId, lista os vínculos ativos e os metadados dos anexos. A nota sem ficha entra pelo cartão feito na Captura. `key` é nulo nas fichas criadas pelo cartão que aguardam o XML. |
| `/api/acompanhamento/anexo` | Multipart com CardId, Key e File. Confere vínculo, lista, formato e duplicidade antes do envio. Retorna verdadeiro para um novo anexo. |
| `/api/autentique/versao` | Recebe chave. Recupera, para a conta autora, o PDF assinado por todos. Retorna 204 enquanto faltar alguma assinatura. |

## Google Drive

Prefixo `/api/google-drive`, funcionalidade `InvoicesEdit` e respostas sem cache. Rotas marcadas com Admin são só do administrador. Os POST exigem o token CSRF. Veja [configuração e operação](google-drive.md).

| Método e rota | Contrato |
| --- | --- |
| GET `/status` | `DriveStatus`: cliente e pasta configurados, conexão, origem do token, conta, data da conexão, URI de redirecionamento e situação do índice (`DriveIndexStatus`). Sem chamada ao Google. |
| GET `/conectar` | Admin. Redireciona (302) ao consentimento do Google com PKCE e `state`. Exige HTTPS fora do desenvolvimento. |
| GET `/retorno` | Admin. Recebe o código do Google, guarda o refresh token criptografado e volta para `/Configuracoes?aba=drive&drive=conectado`, ou `drive=erro&motivo=<código>`. |
| POST `/teste` | Admin. Renova o acesso e lê a pasta raiz. Retorna `DriveConnection`. |
| POST `/desconectar` | Admin. Revoga o token no Google e apaga o registro local. 204. |
| POST `/indice` | Reconstrói o índice de pastas (uma vez por minuto). Retorna `DriveIndexStatus`. |
| POST `/cotacoes/busca` | `DriveSearch` com `quotation` (7 dígitos). Retorna `DriveQuotationResult` com as pastas candidatas (`strong` para "ID <número>") e o vínculo salvo. |
| POST `/cotacoes/arquivos` | `DriveFolderQuery` com `folderId` e `quotation` opcional. Lista os arquivos da pasta e das subpastas (`DriveFileView` com tipo do documento e `signable` para o relatório de produtos confirmados). A pasta precisa estar no índice. |
| POST `/cotacoes/vinculo` | `QuotationLinkInput` com `quotation` e `folderId`. Grava o vínculo manual e marca a cotação como Localizada nas notas pendentes. Retorna `QuotationLinkView`. |
| POST `/arquivo` | `DriveFileQuery` com `fileId` de uma pasta indexada. Retorna o conteúdo (até 20 MiB; documentos do Google em PDF) e o nome em `X-Drive-Name`, codificado como URI. |

Erros: 400 para entrada inválida, 401/403 para sessão, funcionalidade ou acesso recusado pelo Google, 404 para pasta ou arquivo fora do índice, 409 para índice ainda não montado ou em construção, 413 para arquivo grande demais, 429 para limite do Google ou nova reconstrução manual antes de um minuto, 502 para resposta inválida do Google, 503 para configuração ausente ou Drive desconectado e 504 para tempo esgotado.

## Solicitações de compra

Prefixo `/api/compras/solicitacoes`, respostas sem cache. Leitura exige `SolicitationsView`; escrita, `SolicitationsEdit` e o token CSRF; conferir com a nota, `InvoicesEdit` ou `SolicitationsEdit`. SC com itens fora do acesso mostra só os liberados e não pode ser encerrada nem reaberta (409). Veja [solicitações de compra](solicitacoes-compra.md).

| Método e rota | Contrato |
| --- | --- |
| GET `/` | `SolicitationOverview`: solicitações abertas e parciais (com `?todas=true`, também entregues e encerradas), total guardado, situação da leitura do Drive (`SolicitationScanStatus`) e `editable`. Cada `SolicitationView` traz itens com solicitado, recebido (`delivered`), falta, `requestedValue` (quantidade × último preço), `receivedValue`, `lastArrival`, `daysLate`, `lateOpen` e `arrivals` (origem, data, nota, fornecedor, quantidade e valor), os totais `requestedValue`, `receivedValue`, `partialValue`, `lateItems` e `daysLate`, e as NFs conferidas, e `quotations` (todas as cotações em que a solicitação foi encontrada; a mesma solicitação reaproveitada não se repete). `missing` traz as SCs citadas em entradas de NF e ainda não importadas, com nota, fornecedor, código da entrada e usuário do Soul MV. |
| GET `/acompanhamento?solicitacao={id}&todas=true` | `SolicitationTracking`: `today`, `solicitations` (resumos `SolicitationSummary`, abertas e parciais ou todas, das mais atrasadas para as outras) e `selected` (a escolhida ou a primeira da lista; nula sem nenhuma). |
| GET `/produtos?q={texto}` ou `?codigo={código}&codigo=…` | `SolicitationProductSearch`: itens das solicitações com o produto, com o resumo da solicitação, abertas primeiro e da emissão mais recente. `q` casa o código (com ou sem zeros à esquerda) ou todos os termos da descrição; `codigo` casa só o código. Até 200 itens (`total` diz quantos havia). 400 para busca acima de 120 caracteres ou mais de 50 códigos. |
| POST `/drive` | Lê agora as pastas de cotação pendentes (até 40), cada PDF até aparecer a solicitação, até 25 PDFs por pasta. Uma leitura manual por minuto (429). Retorna `SolicitationImport`. |
| POST `/drive/periodo` | `SolicitationPeriodInput` com `from` e `to` (datas, até 93 dias, sem futuro; 400 fora disso). Procura no Drive os PDFs criados ou alterados no período, fica com os que estão numa pasta de cotação indexada (ou em até duas subpastas), qualquer que seja o nome, e lê até 60 pastas sem solicitação com PDF novo ou alterado (ou com o arquivo da solicitação alterado). Cada PDF é lido até aparecer a solicitação, pelo número do cabeçalho. Divide com `/drive` a leitura manual por minuto (429). 413 quando o período tem arquivos demais. Retorna `SolicitationImport`. |
| POST `/arquivo` | Multipart com `pdf` (até 20 MiB) e `quotation` (7 dígitos) opcional: o relatório do Soul MV não traz a cotação, e a SC pode ser guardada sem ela. Guarda as solicitações reconhecidas. 422 quando o PDF não tem solicitação. Retorna `SolicitationImport`. |
| POST `/{id}/encerramento` e `/{id}/reabertura` | Tira ou devolve a solicitação à lista de abertas. 204 ou 404. |
| POST `/conferencia` | `SolicitationCheckInput` com `key`, `quotation` e o texto do `xml` da NF. Confere com as solicitações da cotação, grava a entrega (substituindo uma conferência anterior da mesma chave) e retorna `SolicitationCheckResult` com `status` (`confere`, `divergente`, `sem-cotacao`, `sem-solicitacao`), divergências e o `block` para a descrição do cartão. 400 para chave ou XML inválido ou de outra NF. |

## Documentos de apoio

Prefixo `/api/documentos-apoio`, funcionalidade `InvoicesEdit`, respostas sem cache e CSRF nos POST. A análise e a separação de páginas funcionam sem HTTPS; envio, registro, conferência e versão exigem HTTPS, como o Autentique.

| Rota | Contrato |
| --- | --- |
| `/cotacao/analise` | Multipart com `pdf` (até 20 MiB) e `metadata` JSON com `cnpj`, `supplier` e `quotation`. Retorna `QuotationAnalysis`: páginas, páginas sugeridas, critério (`CNPJ`, `Nome` ou `Nenhuma`), dados de cada página e a área sugerida da assinatura (`SupportingBox`, em pontos a partir do canto superior esquerdo). |
| `/entrada/analise` | Multipart com `pdf` e `metadata` com `number` e `cnpj`. Retorna `EntryAnalysis` com número, fornecedor, CNPJ, total, conferência com a NF e a área acima de "Responsável pela entrada" na última página, e, quando encontrados, `entryCode`, `solicitations` e `registeredBy` (usuário do Soul MV). |
| `/entrada` | `InvoiceEntryInput` em JSON com `key` (chave da NF), `solicitations` (até 10), `withoutSolicitation`, `entryCode` e `registeredBy`. Grava a entrada no lugar da anterior da mesma chave e retorna `InvoiceEntryView`. 400 sem SC e sem `withoutSolicitation`, ou com os dois. |
| `/entrada/consulta` | `InvoiceEntryKey` com `key`. `InvoiceEntryView` ou 204. |
| `/paginas` | Multipart com `pdf` e `metadata` com `pages` (1 a 50 páginas). Retorna um PDF só com essas páginas, em ordem crescente. |
| `/envios` | Multipart com `pdf` e `metadata` com `kind` (`cotacao` ou `entrada`), `key` (chave da NF), `title`, `sandbox`, `signer` (campo RECEBIMENTO) e `box`. Envia ao Autentique com um só signatário. Retorna `SigningReceipt` (200 registrado, 202 incerto); 422 se o documento já tem outro envio. |
| `/registro` | `SupportingKey` com `kind` e `key`. Recibo local ou 204. |
| `/conferir` | `SupportingLookup` com `kind`, `key` e `sandbox`. Confere um envio incerto. |
| `/versao` | `SupportingKey`. PDF assinado ou 204 enquanto não houver assinatura. |
