# Decisões da tarefa noturna

Registro das escolhas feitas sem consulta, conforme o [prompt](../PROMPT_FIORA_NOITE.md). Cada uma é reversível e indica o que precisa de validação.

## Execução

- **Branch.** O prompt pede `feat/bi-familias-ficha`; o ambiente desta sessão exige `claude/eloquent-goldberg-b4famq`. O trabalho fica nela, com o prompt incorporado por fast-forward da branch `prompt-noite`.
- **Skill Impeccable.** Não está instalada no Claude Code deste ambiente. Como prevê a `fiora-ui` (passo 10), o `SKILL.md` e as referências `operate`, `craft-floor`, `polish`, `shape`, `layout`, `colorize` e `audit` foram lidos como consulta, sem executar scripts. O modo é **Operate**: dashboard de trabalho, com precisão e contenção, e a identidade Terracota fixada vence os padrões genéricos da skill (serifa, bordas de 2 px e sombras rígidas são intencionais).
- **Fiora-Design ausente.** Vale `docs/design/DESIGN_SYSTEM.md` e `docs/design/references/`.
- **Testes de integração.** Rodados também contra um PostgreSQL local descartável, com dados sintéticos e o opt-in ligado só no terminal. A configuração padrão da suíte continua desligada.

## Fase 1 — Famílias Mestre/Filho

- **Tabela própria.** O vínculo fica em `item_family_links` (filho, mestre, situação, sugestão, autor e data), com chave filho+mestre e índice único filtrado para um só mestre confirmado por filho. `items` não muda, e a migration `LinkProductFamilies` é aditiva. Reverter é remover a tabela.
- **Só decisões são gravadas.** As sugestões são recalculadas a cada leitura; confirmar grava `Confirmed`, recusar ou desfazer grava `Rejected` (o par não volta a ser sugerido). Desfazer não apaga o histórico de quem decidiu.
- **Unidade incompatível nunca vincula**, nem no vínculo manual: somar AMP com CX misturaria quantidades. Também não há cadeia (mestre que é filho, filho que é mestre) nem filho em duas famílias.
- **Dose em três dimensões.** A primeira versão aceitava "15 mg/3 mL" como irmão de "10 mg/2 mL" pela concentração em comum. A regra final confere quantidade, volume e concentração separadamente e completa o trio quando a descrição traz duas partes ("5 mg/mL 2 mL" = 10 mg/2 mL). Mestre com dose exige ao menos uma dimensão em comum; filho sem dose não é sugerido.
- **Forma em duas classes.** Embalagem (AMP, FA, FR, BOLSA, ENV) não contradiz forma farmacêutica (INJ, SOL, CP…): "ampola" não conflita com "injetável", mas a sugestão fica de confiança média com "forma a conferir".
- **"(M)" também é tamanho médio.** Filho com tamanho (P, M, G, GG…) não é sugerido para um mestre sem tamanho, para que "LUVA PROCEDIMENTO (M)" não junte luvas P, M e G.
- **Físico no filho.** Reposição do Operacional, composição de carrinhos, lotes, validade, contagens e notas continuam por filho. `StockTransferQueryService` (lista por lote, sem rota exposta) continua físico; as sugestões de transferência por mestre entram no dashboard (Fase 3).
- **Pedidos antigos.** Pedidos criados antes do vínculo podem manter linhas de filhos, que ficam sem consumo ao recalcular. Pedidos novos já nascem sem filhos.
- **Criticidade XYZ só no mestre.** A fila esconde filhos e a gravação num filho é recusada com mensagem que nomeia o mestre (400), em vez de redirecionar sem avisar.
- **Crítico em 15 dias.** `StockRules.CriticalCoverageDays = 15` substitui o `CriticalDays = 7` do painel legado e é o único lugar a mudar. A faixa de perigo (< 7 dias) é `StockRules.UrgentCoverageDays`.
- **Tipos do frontend.** Gerar `schema.d.ts` inteiro com `npm run api:types` reescreve 1.400 linhas e quebra o typecheck: a versão versionada não corresponde à geração atual (o arquivo já estava defasado). Para não misturar escopos, os caminhos e schemas novos foram copiados da geração (API rodando em Development sem banco real) para o arquivo versionado, sem tocar no restante. Regerar o arquivo inteiro fica como pendência para quem cuida dos contratos.

## Fase 2 — Formatação numérica

- **Um só módulo.** `frontend/src/lib/format.ts` concentra quantidade, média, dinheiro, dinheiro compacto, dias, percentual e contagem. `brl` e `qty` continuam com esses nomes (reexportados por `features/stock/presentation.tsx`) para não reescrever cerca de cem chamadas; a implementação é a do módulo. Nenhuma precisão do backend ou do banco mudou.
- **Quantidade.** Unidade contável (UN, AMP, FR, CP, CX…) aparece inteira a partir de 1; abaixo de 1 mantém 1 casa, para que 0,4 CX não vire "0". Demais unidades: até 1 casa.
- **Dinheiro.** Sempre 2 casas. Exceção: preço unitário positivo abaixo de meio centavo mostra 2 algarismos significativos (R$ 0,0045), porque "R$ 0,00" esconderia um preço que existe. A prévia do relatório financeiro passou de 6 para 2 casas na tela; o valor gravado continua com 6.
- **Dias de cobertura truncados.** 14,6 dias aparece como "14 dias": arredondar para "15 dias" mostraria na tabela de críticos (< 15) um número igual ao limite.
- **Datas fora do escopo.** Os formatadores de data e hora não mudaram.

## Fase 3 — Dashboard de BI do Início

- **Um endpoint, cálculo no servidor.** `GET /api/inicio/painel` (`HomeDashboardService`) devolve KPIs, os quatro blocos e as regras usadas, numa transação de leitura repetível. O cálculo é puro (`Build` e `Project`), testado sem banco. O frontend só filtra, pagina e exporta o que recebeu. Regras completas em [dashboard de BI](dashboard-bi.md).
- **Estoque da cobertura (revisto em 19/12/2026).** Lotes com validade a partir de hoje em **todos os locais**, onde quer que estejam guardados. Lotes vencidos ficam fora. Antes só os estoques do pedido de compras (`PurchaseScope`) contavam, e produto guardado em setor ou em estoque sem marcação aparecia com cobertura zero mesmo com saldo. O saldo nos estoques do pedido continua exposto como "utilizável", só para referência e para as transferências.
- **Média de 90 dias por dia coberto.** Divide pela quantidade de datas importadas na janela (dia sem linha do produto conta como zero). Com menos de 30 dias de diário, usa os últimos 6 meses fechados e marca a linha. A média de 30 dias só entra com 15 dias de registro.
- **Ruptura conservadora.** Projeção diária FEFO por 180 dias com o maior entre as médias de 30 e de 90 dias: o histórico começa em 2026 e não sustenta sazonalidade, e subestimar a ruptura custa mais que antecipar uma compra. Pedido com entrega vencida não entra (aparece como "com entrega vencida"); pedido no prazo entra na data prevista. Crítico não se repete no bloco de ruptura. A janela do mês é `dias ÷ 30 + 1`, limitada a 6.
- **Baixo giro em todos os locais.** Como a cobertura, o saldo parado soma todos os locais com lote válido, porque é dinheiro parado onde quer que esteja. O valor usa o preço de cada filho; falta de preço deixa o valor parcial (ou nulo), nunca zero. O alerta de validade olha 90 dias.
- **Transferência: uma regra por produto.** Prioridade controlado → abastecimento direto no 997 → consumo concentrado (90% em 6 meses) → espécie do Soul MV (até 28/12/2026, a categoria antiga). A origem é cada estoque do pedido com saldo que não é o destino. Setor sem estoque correspondente não gera sugestão. `StockTransferQueryService` (lista física por lote) continua sem rota e sem mudança.
- **Unidade divergente fica fora.** Se a unidade do relatório de consumo de algum membro difere da do mestre, o produto sai de críticos e ruptura e entra na contagem do aviso do topo, em vez de mostrar cobertura com unidades misturadas.
- **Consumo por setor passa a ser gravado.** Tabela `sector_consumptions` (migration aditiva `PersistSectorConsumption`), preenchida na confirmação do R_SAI_SETOR_ESP_CONSO e substituída por competência na mesma transação. Os meses já importados não têm o dado: a regra de consumo concentrado só funciona depois de reimportar o relatório financeiro, e a tela avisa enquanto não houver período. Reverter é remover a tabela.
- **O que saiu do Início.** Consumo valorizado e histórico já existiam na Análise (aba Consumo); a acurácia também, com mais detalhe (aba Acurácia), então não houve mudança de lugar. A grade "Estoque por item e local" não existia em outra tela e foi para a nova aba **Cobertura por local** da Análise, com a competência da curva ABC. A aba **Transferências**, que dizia "indisponível", passou a mostrar as sugestões do painel.
- **Link para a ficha.** O nome do produto ainda não é link: a rota da ficha nasce na Fase 4, e o link entra em `ItemName`, valendo para todas as tabelas de uma vez.
- **Componentes.** Extensões opcionais e compatíveis: `StatCard` ganhou `href`, `unit` e `tone` (o cartão vira atalho para o bloco); `SectionPanel` ganhou `id` (região nomeada e título que recebe foco); `Table` ganhou `numeric` (colunas à direita). Componente novo: `components/shared/BarList` (barras de uma série com valor na ponta e filtro opcional por linha). Todos no catálogo `/design-system`.
- **Sem token novo.** As barras usam `--chart-1` (primária); as faixas de cobertura usam os tokens de status com ícone diferente, legenda e texto para leitor de tela, nunca só cor. Como nada foi estendido, não há proposta em `SUGESTOES_DESIGN.md` (o Fiora-Design também não está neste ambiente).
- **PDF exportado em Terracota.** O cabeçalho da tabela no PDF usava o azul-petróleo da identidade anterior; o exportador genérico (`exportTable`, extraído de `exportGrid.ts`) usa a primária `#853D29`. A grade antiga continua usando o mesmo exportador.
- **Impeccable × identidade.** A skill desaconselha sobretítulo e sombra rígida; os dois são da identidade Terracota e ficaram. Títulos dos blocos são perguntas, sem números de seção.
- **Microcopy.** Sem humor em críticos, ruptura, valores e acesso (regra da skill de microcopy). "Aiiiim luiginho" só no erro de carregamento e no erro de exportação.
- **Filtro numérico pt-BR.** "1.000" é mil (ponto seguido de três dígitos é milhar), "1.500,50" e "1500.5" também funcionam; valor inválido avisa e o filtro fica de fora.
- **Baselines visuais não atualizadas.** As capturas `dashboard-*.png` mudam de propósito e aguardam aceite. `library.png` e as do dashboard já falhavam no commit anterior neste ambiente (conferido num worktree do HEAD): o Chromium disponível aqui não é o do Playwright 1.66 fixado no projeto. Os testes rodaram com uma configuração temporária fora do repositório que aponta para o Chromium pré-instalado. As asserções de estrutura do `visual.spec.mjs` foram trocadas para o novo Início e ganharam um teste de atalhos e filtros.
- **Tipos.** O OpenAPI perde o nulo do enum opcional (`xyz`); o cliente `api/dashboard.ts` declara o campo como anulável.

## Fase 4 — Ficha do produto

- **Um endpoint, as mesmas regras do Início.** `GET /api/estoque/produtos/{codigo}` (`ProductSheetService`) reaproveita `HomeDashboardService.Evaluate` e `Simulate`. Cobertura, ruptura, baixo giro e transferência saem idênticos nas duas telas, e a ficha não tem uma segunda versão das regras. A montagem (`Build`) é pura e testada sem banco.
- **Código do filho abre o mestre.** A rota aceita qualquer código da família. Com o código de um filho, a resposta é a ficha do mestre com `highlight`, e a tela avisa "filho deste mestre" e destaca a linha na aba Família. Assim não existe uma ficha do filho com números que contradizem os do mestre. Código desconhecido devolve 404 e a tela lembra dos zeros à esquerda.
- **Regras do mestre.** Estoque padrão, mínimo e regras de exportação mostrados são os do mestre, que valem para a família na agregação.
- **Projeção.** Cada ponto é o estoque no fim do dia, depois de chegadas, vencimentos e consumo, pela mesma simulação FEFO do Início (180 dias, maior média entre 30 e 90 dias). O nível de referência é a média × 15 dias (`CriticalCoverageDays`), rotulado "15 dias de consumo". Pedido com entrega vencida fica fora, como no Início, e aparece nos alertas.
- **Consumo.** Mostra 12 competências: mês sem importação fica vazio (nunca zero), mês importado sem consumo é zero, e o mês corrente aparece como parcial. A média usa só competências completas. A tendência é a reta de mínimos quadrados dessas competências; exige 6 e é "estável" dentro de 3% da média por mês. O diário mostra 60 dias, e o dia sem importação fica vazio.
- **Preço.** O preço médio é ponderado pela quantidade, nos últimos 12 meses, só com entradas na unidade do produto. Entrada em outra unidade (CX contra UN) aparece na lista com "por CX", mas não entra na média nem no último preço; nos últimos 90 dias, gera também o alerta de dado. A variação compara o último preço com a média.
- **Entradas.** Valem só as entradas com nota fiscal dos últimos 24 meses, e a tela lista as 10 mais recentes da família.
- **Busca.** Casa o código (exato, início ou trecho, então "123" acha 000123) ou o começo de cada palavra digitada no nome, sem acento ("dipi sod" acha DIPIRONA SÓDICA). A ordem é: código exato, início do código, trecho do código, nome que começa pela primeira palavra, demais nomes; em cada grupo, ativos antes de inativos e mestres antes de filhos. O limite é 12 resultados. O resultado traz `itemId` para o vínculo manual da aba Família, que usa a mesma rota de confirmação da Fase 1 (CSRF + perfil de edição, sinalizado por `editable`).
- **Alertas estruturados.** O servidor devolve tipo, nível e números; a frase em português fica no cliente (`Alerts.tsx`), assim mudar o texto não exige mudar contrato. São três níveis: crítico (cobertura abaixo de 15 dias), atenção (ruptura, entrega vencida, unidade de consumo, transferência, baixo giro, validade, lote vencido, saldo negativo) e dado (validade implausível, unidade de entrada, preço ausente, valor parcial, tipo pendente, média mensal, sugestões de família).
- **Cor dos estados.** "Crítico" (7 a 14 dias) usa o tom de atenção, como a faixa do Início; "Urgente" (< 7 dias) usa o vermelho; "Excesso", "Sem consumo" e "Sem movimento" são neutros. Todo estado tem ícone e rótulo, e a cor nunca aparece sozinha.
- **Nome do produto vira link em todas as tabelas.** O link entra em `ItemName`, que as telas já usavam. `PendingProducts` (produto de nota sem cadastro) e `StockItems` (catálogo de demonstração) usam `link={false}` porque seus códigos não existem no cadastro. A ficha fica fora do menu lateral e aparece no caminho de navegação em Estoque.
- **Gráfico de colunas reutilizável.** `components/shared/ColumnChart` (uma série na cor primária, um eixo, linhas de referência com rótulo direto, tooltip, teclado e tabela de valores) entrou no catálogo `/design-system`. A projeção é específica da ficha e fica em `features/product`.
- **Rolagem.** Trocar de produto volta ao topo; abrir uma aba por atalho (família, sugestões) rola até as abas e põe o foco na aba ativa.
- **Fiora-Design ausente.** Valeu `docs/design/DESIGN_SYSTEM.md`. Sem token novo; nada foi proposto em `SUGESTOES_DESIGN.md`.
- **Baselines.** O link em `ItemName` e as seções novas do catálogo mudam `dashboard-*.png` e `library.png`; continuam aguardando aceite, sem baseline atualizada.

## Fase 5 — Revisão final

- **Navegador sem o MCP do Playwright.** O servidor do `.mcp.json` (`@playwright/mcp` 0.0.86) procura um Chrome for Testing que não está instalado, e este ambiente proíbe instalar navegador. Como prevê a `fiora-ui`, a validação usou um script Playwright temporário fora do repositório, com o Chromium pré-instalado, a API interceptada pelo `frontend/tests/fixtures.mjs` e dados sintéticos complementares. Nenhuma tela foi aberta com API ou banco reais.
- **Capturas.** As capturas ficam em `docs/auditoria-visual-fiora/noite/`, com índice no [README da pasta](auditoria-visual-fiora/noite/README.md). A captura `fullPage` do Chromium apaga o menu lateral fixo, então a janela é esticada até a altura do documento. Os PNGs foram recomprimidos sem perda (pixels conferidos), de 7,2 MB para 5,5 MB.
- **Zero sem sinal.** O `Intl` escreve "-0" quando um negativo pequeno arredonda para zero, e uma variação de −0,03% aparecia como "-0%". O módulo de formatação passou a tirar o sinal do zero em quantidade, média, percentual e dinheiro. O percentual com sinal não põe mais "+" num zero. Abaixo de mil, `moneyCompact` passou a usar `money`, com a mesma regra do meio centavo.
- **Cobertura por local em dias inteiros.** A grade da Análise e o PDF exportado mostravam "8,1 dias", porque usavam o formatador de quantidade. Agora usam `days()`, como o Início e a ficha: inteiro truncado, "> 1 ano" acima de 365 e "—" sem consumo.
- **Vencimento pela família.** `StockExpiryRiskService` alimenta o alerta de validade do Início e do painel de estoque. O serviço projetava o uso de cada lote só com o consumo do próprio código. Assim, o lote de um filho sem consumo próprio parecia todo perdido, e o mestre não dividia o consumo com os lotes dos filhos. Agora o uso vem do consumo da família, pela média por dia com registro de qualquer membro. Os lotes de todos os membros são gastos juntos por validade (FEFO), e cada lote continua no código em que está. O teste de integração é `FamilyConsumptionUsesChildAndMasterLotsTogetherInExpiryOrder`.
- **Foco em Itens em estoque.** Ao trocar para a aba "Posição de estoque" com a seta, `DataUpdates` era carregado sob demanda e suspendia a página inteira, e o foco caía no `body`. A aba ganhou um `Suspense` próprio, com o Skeleton de importação.
- **Erros simulados sem corpo.** A primeira rodada simulava o erro com um título igual ao prefixo da tela, e a frase aparecia duplicada. Era artefato da simulação: as capturas usam 500 sem corpo e mostram a mensagem padrão do cliente. Em produção, porém, um erro não tratado devolve o ProblemDetails padrão do ASP.NET, com título em inglês, e o cliente mostra esse título no lugar da mensagem padrão. O ponto ficou registrado como pendência, porque muda o contrato de erro de todas as rotas.
- **Busca no código.** Nenhum formatador numérico local sobrou: os `toFixed` restantes são geometria de SVG e CSS, não há `toLocaleString` numérico, e `CountUp` só aparece no catálogo. Entre os serviços que leem consumo, estoque ou compras, estes usam o resolvedor de família:
  - ABC/XYZ, consumo e acurácia;
  - painel de estoque e inventário executivo;
  - geração e recálculo do pedido de compras;
  - Início, ficha e, agora, o risco de vencimento.

  Ficam no código físico, por decisão: importadores, reposição do Operacional, kits, transferências físicas por lote, custo de inventário, configurações do produto, saúde dos dados e ordens de compra, listadas pelo código comprado.
- **Achados fora do escopo.** Ficaram listados como pendências no `PROGRESSO-NOITE.md`, sem mudança.

## Preço de produto em mL (19/12/2026)

- **Problema.** Estoque e consumo dos produtos em mL ficam em mililitros, mas a nota de entrada vem por embalagem ("FR 500ML", "BOLSA 1000 ML"). O valor usava o preço do frasco em cada mL: R$ 58 por mL em vez de R$ 0,12. Nenhum produto tinha volume por embalagem cadastrado, e o mês mais recente (só com notas, sem financeiro) era o que valia.
- **Regra.** `PackagePricing` leva todo preço para a unidade do cadastro antes do valor (`InventoryCosts`, ABC e ficha). Unidade igual vale 1 (MILILITROS, ML e mL são a mesma unidade); litro vale 1.000 mL; embalagem vale o volume escrito na unidade da nota, senão o volume cadastrado, senão o único volume da descrição ("... 500ML"). A média do mês pondera pelos mL, não por frascos. Concentração ("2KCAL/ML", "/5ML") não conta como volume.
- **Sem conversão segura, sem preço.** Nota por embalagem sem volume conhecido fica fora da média; o valor cai no financeiro ou aparece como indisponível, nunca como o preço do frasco. Fora do mL o comportamento não mudou.
- **Pendência de dado.** Nota lançada em MILILITROS com preço de frasco (ex.: tinta para carimbo, 40 mL a R$ 12,50) não tem como ser detectada pela unidade: conferir na nota.

## Críticos: uso recorrente e sob demanda (23/12/2026)

- **Problema.** A regra anterior olhava só a cobertura pela média de 6 meses. Um produto que saiu uma vez no semestre e zerou virava urgente, e a lista pedia compra do que não precisa.
- **Média de 3 meses, com peso para o recente.** Decisão do usuário. Cobertura e projeção usam a maior média entre 30 e 90 dias, então quem acelerou entra antes na lista. Substitui a janela de 180 dias.
- **Corte de 3 em 13 semanas.** `StockRules.RecurringWeeks`. É uma escolha da implementação, ainda não conferida com os dados do hospital: se sumir da lista algo que deveria estar, é o primeiro número a rever.
- **O zerado olha para trás.** Os 90 dias dele terminam na última saída. Produto de uso constante em falta há algumas semanas continua crítico (o limite está abaixo). O esporádico zerado, que entrava por aquela decisão, agora fica em Sob demanda.
- **Não pode faltar.** Criticidade Z, item de carrinho ou maleta, ou com mínimo no cadastro. Esses entram mesmo com uso esporádico, quando zeram ou ficam abaixo do mínimo.
- **SC fora de Críticos.** Decisão do usuário: ele não tem acesso às solicitações recentes, e o escritório sabe o que já foi pedido. A retirada com motivo cobre esse caso e vale também para o Excel e o PDF. Atenção, Podem faltar, Itens em estoque e a Ficha continuam lendo SC.
- **O que não mudou.** O pedido de compras e a Reposição têm cálculo próprio. Não houve migration.
- **De 6 para 3 meses.** Decisão do usuário, no mesmo dia. **Podem faltar**, o filtro Ruptura prevista e a projeção da Ficha olham 3 meses à frente. Em Críticos e em Sob demanda, o produto zerado só entra se saiu nos últimos 3 meses. O risco aceito: um item de uso constante em falta há mais tempo some das duas listas e fica só em Itens em estoque, como **Sem estoque e sem consumo**.
- **Exceção do limite.** O que não pode faltar continua crítico quando zera, seja qual for a última saída, porque a ausência dele não depende do ritmo de uso.
- **O que segue em 6 meses.** Parados, Transferências sugeridas e a aba Atenção, que precisa alcançar entregas marcadas para depois de 3 meses.
- **PDF de críticos.** Pedido do usuário, no mesmo dia: produtos separados por tipo, sem a coluna Categoria, e uma tabela com os que já chegaram em NF do Acompanhamento de Notas Fiscais e ainda não tiveram a entrada feita. O saldo continua o do banco, e só esta tela usa esse vínculo. O nome do item de entrada é o do cartão no Trello, que o Fiora não controla: vale qualquer item desmarcado que cite "entrada".
- **PDF em duas partes.** Pedido do usuário depois de ver o primeiro PDF, no mesmo dia: só **MEDICAMENTOS** e **MATERIAIS**, no lugar de uma tabela por categoria, e o nome de quem gerou. Usa o tipo que já separa a Reposição; soro conta como medicamento. Produto sem tipo vai para materiais, por escolha da implementação: basta gravar o tipo em Configurações para mudar.

## Tipos e espécies criados pela equipe: banco (23/12/2026)

- **Um tipo, várias espécies.** Decisão do usuário: um medicamento tem mais de uma espécie, como a morfina, controlada e de alta vigilância. A tabela intermediária liga produto e espécie. O tipo fica no produto, porque repetido em cada linha poderia se contradizer.
- **Grupos em tabela própria.** Assim a equipe cria e renomeia grupos sem programação. Os quatro iniciais e a distribuição das espécies atuais entre eles são proposta da implementação.
- **Base do tipo.** Um tipo novo aponta para medicamento, soro ou material. É o que mantém a Reposição e o PDF de críticos funcionando com tipos que ainda não existem.
- **Só acréscimos.** Nenhuma coluna saiu e a leitura não mudou nesta etapa. As colunas antigas saem depois que a tela nova estiver em uso.

## Tipos e espécies criados pela equipe: tela (24/12/2026)

- **Layout do Lovable.** Decisão do usuário: a tela segue `/configuracoes` do repositório de layout. Ficaram de fora a faixa de demonstração e **Criar produto**, porque o catálogo vem do espelho de estoque.
- **Uma aba para as conexões.** Pastas, assinatura, Trello e Drive passaram para **Integrações**. Os endereços antigos continuam abrindo, e `aba=types` leva ao catálogo filtrado em **A confirmar**.
- **Salvar confirma.** O painel grava o tipo e as espécies que estão na tela, mesmo que a pessoa só tenha mudado o estoque. O aviso de sugestão diz isso antes.
- **Lote calculado no servidor.** A prévia e a gravação usam a mesma regra. Desfazer não mexe em produto alterado depois do lote.
- **Forma de reposição sem efeito por enquanto.** A tela grava e avisa que a tabela de Críticos ainda não usa a escolha.
- **Motivo da retirada em Críticos.** Continua opcional, por decisão do usuário.

## Pedido por tipo e fim da categoria antiga (28/12/2026)

- **Um cadastro só.** Decisão do usuário: a categoria deduzida pelo nome (`Item.ItemType`) saiu do projeto, e os pedidos de compras se separam pelo Tipo de Configurações. Regras em [Separação por tipo](intelligence/phase-04-pedido-de-compras.md#separação-por-tipo-28122026).
- **Nada gravado no lugar.** A migration não converte categoria em tipo, porque isso confirmaria palpites e ampliaria o que cada pessoa vê.
