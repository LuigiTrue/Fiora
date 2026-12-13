# Fase 1: auditoria e planejamento de dados

Data da auditoria: 13/12/2026. Escopo: investigação, viabilidade e planejamento. Nenhum serviço foi implementado, alterado ou removido.

## Método e fontes

- O banco PostgreSQL local (`repypharm`, migration mais recente `20261212211916_TrackInvoiceProcessing`) foi consultado em sessão `default_transaction_read_only=on`. Todas as consultas foram agregadas. Este documento não contém registros individuais, nomes de produtos ou dados de fornecedores.
- Também foram consultados as entidades em `backend/Domain`, as importações em `backend/Services/Import`, os serviços analíticos e operacionais, `docs/importacoes.md`, `docs/arquitetura.md`, `docs/acompanhamento.md` e `docs/historico/*`.
- O repositório não contém arquivos originais do Soul MV. Por isso, a semântica dos relatórios foi deduzida do código, da documentação e da forma dos dados. As deduções que ainda dependem de confirmação estão marcadas como **hipótese**.

## Decisões confirmadas em 13/12/2026

| Dúvida | Resposta | Consequência |
| --- | --- | --- |
| Uma saída da 997 para um estoque satélite conta como consumo? | **Não.** | Transferências ficam fora de toda taxa de consumo. O diário institucional só serve de base depois de comprovado que não inclui transferências. A base preferencial passa a ser o consumo por estoque |
| O MV exporta consumo por estoque e transferências? | **Sim.** | S7 (reposição 997/998) e S12 passam de "novos dados" para "novo importador". O dado existe na origem |
| Há relatório de ordens de compra? | **Os pedidos de compra serão gerados no próprio Fiora.** | O Fiora passa a ser o sistema de registro do pedido. S3, S4 e S6 deixam de depender de um relatório do MV e passam a depender do fluxo de pedidos do Fiora, conciliado com as entradas do R_RESUMO_ENTRADA |
| Frequência de importação | **Diária, sob responsabilidade do usuário.** | O monitoramento diário (S2, S3) fica viável. Cada importação diária do espelho pode alimentar o histórico de saldo, o que destrava S11 após algumas semanas |
| Tipos de documento de entrada | **Pendente.** Apenas um tipo é bonificação/doação | Ver a análise abaixo |

### Segunda rodada de respostas (13/12/2026)

| Dúvida | Resposta | Consequência |
| --- | --- | --- |
| Tipos de entrada | **Todos são entradas.** O tipo de bonificação/doação será indicado depois | Todas as linhas do R_RESUMO_ENTRADA contam como recebimento físico. A distinção de bonificação/doação fica parametrizável e não bloqueia nenhum serviço |
| O R_CONS_DIARIO inclui transferências para satélites? | **Não.** Os estoques satélite registram a própria saída no sistema | O diário mede consumo final institucional. **A base de S1, S2 e S10 é válida**, inclusive para os meses já importados |
| Consumo por estoque retroativo | **Disponível.** Os relatórios foram entregues num pacote local | Ver o inventário abaixo |
| Número da OC do MV no Fiora | **Possível.** O Fiora só indica o que comprar e registra o acompanhamento | O número da OC passa a ser a chave de conciliação com as entradas e com o relatório de Pedidos Confirmados. O Fiora não emite a OC |
| Confirmação e previsão do fornecedor | **Relatório padronizado de Pedidos Confirmados, acessível só depois da chegada dos itens** | Esse relatório serve para histórico (lead time e pontualidade), mas não para acompanhar o que está em trânsito. A previsão de entrega precisa ser registrada no Fiora pelo comprador quando o fornecedor confirmar (processo, classe D) |

### Terceira rodada de respostas (13/12/2026)

| Dúvida | Resposta | Consequência |
| --- | --- | --- |
| Estoque e período do R_CONSUMO_ALFABETICA | **997 (Farmácia Central)**, emitido em novembro. A abrangência é desconhecida | O CSV não informa o período. O importador deve exigir estoque e período na seleção, como os cards de competência fazem. É preciso reemitir o relatório com período explícito: mensal, de jan a nov/2026, para 997, 998 e 1059 |
| Relatório de transferências | **Não identificado.** O usuário acredita que o MV consiga gerar | Não bloqueia S7. A reposição da 997/998 precisa do consumo **do próprio estoque** e do seu saldo. As transferências servem para conferir o fluxo 1059 → farmácias e para S12, e entram depois |
| Amostra de Pedidos Confirmados | **Recebida.** Ver a análise abaixo | — |
| Onde ficam mínimo, máximo e ponto de pedido | **No Fiora** | S7 inclui a parametrização por estoque no Fiora. A estrutura parcial já existe em `item_catalog_settings` e `stock_export_rules`. O Fiora sugere os valores a partir do consumo e a farmácia aprova |
| Usar 2025 como histórico? | **Não.** O perfil de consumo mudou no início de 2026 | A base histórica começa em **jan/2026** (11 meses). Os relatórios de 2025 ficam fora. Não há sazonalidade anual a estimar. Médias de 30/60/90 dias e limiares robustos continuam adequados |

**Relatório de Produtos Confirmados (amostra de 1 cotação, 2 páginas).**
- O relatório não vem do Soul MV. É gerado pela **plataforma de cotações** (Apoio Cotações), em PDF, uma cotação por arquivo.
- Cabeçalho: número da cotação, **número da OC**, número da solicitação (dentro do título), categoria, data de lançamento, vencimento da cotação, CNPJ do fornecedor, **prazo de entrega em dias após a confirmação**, validade da proposta, faturamento mínimo, condição de pagamento e frete.
- Linhas: código do produto (o código da amostra existe no cadastro do Fiora, ou seja, é o código Soul MV), descrição, fabricante, embalagem, quantidade, valor unitário, total e **data e hora da confirmação**.
- **Previsão de entrega = confirmação + prazo.** O relatório tem tudo o que é preciso para calcular a previsão de entrega. A limitação está no acesso: hoje ele só chega depois do recebimento. Se o comprador puder baixá-lo no momento da confirmação, S4 deixa de depender de digitação manual.
- Conciliação: OC ↔ cotação ↔ NF. As condições da cotação exigem que a NF informe o número da cotação, e o Fiora já registra cotações por número em `quotations` e `danfes`.
- Riscos do formato: é um PDF por cotação, sem exportação em lote conhecida. A embalagem ("unidade c/ 30") e a quantidade ("120 UNS") exigem regra de conversão. O documento contém dados pessoais e de contato do comprador e do fornecedor, que não devem ser persistidos além do necessário.

### Quarta rodada de respostas (13/12/2026)

| Dúvida | Resposta | Consequência |
| --- | --- | --- |
| Consumo por estoque: frequência | **Reemissão de jan a nov é possível. A rotina é mensal**; a emissão diária é inviável | S7 usa a **taxa mensal por estoque** (último mês fechado e média de 3 meses) e o **saldo diário por estoque** do espelho, importado todo dia. A cobertura em dias da 997/998 é atualizada diariamente, com taxa revista uma vez por mês. Picos dentro do mês, na 997/998, só aparecem pelo diário institucional (S1) |
| Acesso ao PDF de Produtos Confirmados | **Só no envio da nota para pagamento.** O relatório é gerado por outro setor | Não serve para previsão em tempo real. Serve para **histórico**: cada PDF recebido no pagamento registra confirmação, prazo prometido e, cruzado com a entrada, o prazo real por fornecedor. Até haver acesso na confirmação, a previsão de S4 é **estimada** (data da OC + prazo histórico do fornecedor) e substituída quando o comprador informar a data |
| Entrega parcial | **Gera uma nova confirmação** | Uma OC pode ter várias confirmações e várias entradas. O modelo de acompanhamento precisa ser OC → confirmações → entradas, com saldo pendente por item |
| Relatório de transferências | **Amostra prevista para 14/12** | Sem impacto na ordem: S7 não depende dele |
| Criticidade XYZ | **Definida por um farmacêutico** | S10 entrega a sugestão calculada (variabilidade, ABC) e uma fila de classificação. A decisão é do farmacêutico, com histórico em `item_criticality_changes` |
| Escopo dos satélites e papel dos estoques | **Sem resposta** | Escopo inicial: 996, 997, 998, 999 e 1059. Satélites só aparecem no saldo institucional |
| Capacidade de contagem cíclica | **Sem resposta** | S8 permanece na classe D. Proposta inicial a validar: 10 itens por dia na 997, priorizados por A/Z e divergência |

### Quinta rodada de respostas (13/12/2026)

| Dúvida | Resposta | Consequência |
| --- | --- | --- |
| Quem registra a OC no Fiora | **O analista (usuário), assim que o número estiver disponível.** O analista concentra as atualizações de dados | Um único responsável pelas importações diárias, pelas OCs e pelas conversões. As telas de atualização devem ser rápidas e mostrar o que está pendente no dia, com checklist de fontes do dia (S9) |
| Envio do PDF de Produtos Confirmados na confirmação | **Possível** | **S4 passa a usar a previsão informada** (confirmação + prazo). O PDF tem camada de texto (gerado por iText), portanto pode ser lido por parser, um arquivo por cotação, com prévia e confirmação como nos outros importadores. A estimativa pelo prazo histórico fica só como reserva |
| Lista de motivos de emergencial | **Cobre os casos.** O volume recente é atípico: fim de ano (o pedido mensal foi projetado para um único mês por causa do fechamento contábil de dezembro) e um pedido de precaução logística que não se confirmou | Acrescentar os motivos **"fechamento contábil/fim de exercício"** e **"precaução logística"**. Os 46% de emergenciais da amostra de out a dez **não devem ser usados como linha de base**. A taxa real deve ser medida a partir de jan/2027 |
| Capacidade de contagem | **Metade do estoque total.** As divergências já são registradas num grupo a cada plantão de 12 h | Há uma **fonte de dados de acuracidade já existente**: os registros de erro por plantão. S8 pode partir dela em vez de criar a rotina do zero. Falta confirmar o que "metade do estoque" significa (ver as dúvidas abertas) |
| Quem decide as conversões de unidade | **O analista** | A fila de conversões pendentes (811 item-meses com unidade divergente) é atribuída ao analista. A criticidade fica com o farmacêutico |

### Linha de base de acuracidade: grupo da Farmácia Central (problema 7)

**Rotina informada (13/12/2026).** Cada plantão de 12 h conta 1/4 do estoque da 997, o que dá em média 50% do estoque por dia e o estoque inteiro a cada 2 dias. As divergências são publicadas no grupo como foto da lista de conferência, acompanhada de um texto padronizado ("N erros e M ajustes").

**Fonte analisada.**
- Export do grupo da 997, de 17/02 a 13/12/2026: 6.010 mensagens, 27 participantes e 856 mídias (825 fotos).
- Foi lido **somente o texto**. As imagens não foram abertas. Os 7 PDFs anexados sem camada de texto também não foram processados. Os demais PDFs são escalas e editais, sem relação com contagem. A cópia extraída foi apagada após a análise.

| Medida | Resultado |
| --- | --- |
| Relatórios de contagem identificados pelo texto | **282**, de 25/02 a 12/12/2026, após remover as repetições da mesma postagem com várias fotos. 10 mensagens com "erro" e número não seguem o padrão |
| Cobertura dos plantões | Há relatório em 218 de 291 dias. 159 dias têm um relatório e 57 têm dois, mas o esperado é 2 por dia. **Cerca de 48% dos plantões têm relatório em texto**; os demais publicaram só a foto ou não publicaram |
| Erros por relatório (mediana mensal) | De 16 a 26,5. O pior período foi abr a jun (21 a 26,5) e o melhor, ago a nov (16 a 18) |
| Proporção de erros ajustados | De 83% (fev) a **97% (nov)**, tendência de melhora. As notas explicam os erros não ajustados, por exemplo "falta de solicitação para devolução" |
| Causa operacional citada | Solicitações feitas para o 998 e entregues pelo 997, o que gera divergência nos dois estoques |

**Viabilidade.**
- **A série de erros e ajustes por plantão é extraível do texto com confiança alta** e serve de linha de base para S8: erros por contagem, taxa de ajuste e tendência mensal.
- **Ainda não é acuracidade.** O denominador (itens contados em cada plantão) não está no texto, e o texto não identifica os itens. Pela regra de 1/4 do estoque, o denominador seria cerca de 200 itens por plantão (1/4 dos 822 produtos da 997 na R_POS_EST) ou cerca de 90 (1/4 dos 362 com saldo). Com ~18 erros, isso dá **acuracidade estimada entre 80% e 91% por contagem**. É uma faixa indicativa, não um indicador.
- **Ler as fotos por OCR não compensa.** São mais de 800 imagens de listas manuscritas ou impressas, com qualidade variável. O custo e o risco de erro são altos para um dado que pode nascer estruturado.

**Recomendação para S8.**
- Substituir a foto pelo registro no Fiora. O Fiora gera a lista do plantão: 1/4 do estoque, em rodízio, priorizando A/Z e itens com divergência recente. O plantão informa só a quantidade contada e o ajuste. O saldo do sistema já vem do espelho do dia.
- Assim nascem o numerador, o denominador e o item, e a acuracidade passa a ser medida por item, classe e estoque.
- A mensagem "N erros e M ajustes" pode ser gerada pelo Fiora e colada no grupo, para manter o costume da equipe.
- A série histórica de 282 relatórios fica como linha de base de erros por plantão, para comparar antes e depois.

### Análise do grupo de WhatsApp com o setor de compras (problema 4)

Fonte: export do grupo, analisado fora do repositório e apagado após a análise. Período: 16/10 a 11/12/2026, 39 dias com mensagens. Os participantes foram pseudonimizados e nenhum conteúdo individual consta deste documento.

| Medida | Valor |
| --- | --- |
| Mensagens | 1.944, cerca de 50 por dia útil, com picos de 356 e 399 em uma semana |
| Participantes | 8. O comprador responde por 58% das mensagens, e três pessoas do almoxarifado/farmácia por outros 35% |
| Mídias (fotos, PDFs) | 310 (16%) |
| Pedidos dirigidos ao comprador (menção com @) | 246. Primeira resposta: mediana de 6 min, p90 de 1,4 h. **A resposta é rápida; o problema é a falta de registro e de acompanhamento, não a demora** |
| Identificadores citados | 294 números de cotação, 90 de NF, 86 de OC e 56 de solicitação |

**Assuntos por palavra-chave** (uma mensagem pode ter mais de um): cotação/documento 250 · cobrança de entrega 108 · boleto/pagamento 104 · divergência OC × NF (quantidade ou valor) 66 · pedidos de estoque mínimo e solicitações 48 · pedido emergencial 31 · carta de correção/contrato de gestão 24 · estoque crítico/falta 17 · cancelamento 3.

**Compras emergenciais vistas no grupo.**
- 41 solicitações foram citadas com número, e **19 delas (46%) são emergenciais**, em cerca de 8 semanas.
- Motivos declarados: estoque mínimo atingido 4, alto consumo ou demanda 3, diretoria/comitê de crise 3, NPT 2, não cumprimento do fornecedor 1 e **sem motivo, só a categoria, 6**.
- O próprio grupo aponta a causa: um emergencial com quantidade de pedido mensal, seguido de outros pedidos. Também registra uma ruptura com impacto assistencial (paciente sem diálise) por falha de fornecedor.

**Conclusões que revisam as premissas.**
- **O problema 4 é sobretudo acompanhamento de documentos e de OCs, não de demandas de compra.** Cerca de metade do tráfego trata de cotação, boleto, carta de correção e divergência OC × NF. A **Central de Acompanhamento de Notas** já registra essas categorias (`invoice_issues`: Cotação, Boleto, Contrato, NF assinada). O caminho mais eficiente é ampliar essa central com as categorias "divergência OC × NF" e "carta de correção" e com uma relação de pendências copiável para o grupo, em vez de criar um módulo novo.
- **A outra metade é acompanhamento de OCs e emergenciais**: entrega, cobrança e falta. Ela é coberta por S4 e S6 sobre o pedido do Fiora, cujo identificador é o número da solicitação e da OC já usado no grupo.
- **O formato "nº da solicitação – PEDIDO EMERGENCIAL motivo" já é um padrão informal.** S6 pode adotá-lo como registro estruturado: motivo de uma lista fechada, mais o texto livre. Isso torna mensurável a proporção de emergenciais e a parcela evitável (estoque mínimo e alto consumo, detectáveis por S1 e S2). O período da amostra (out a dez) é atípico por causa do fim de exercício, e os 46% não representam a linha de base (resposta de 13/12).
- O grupo continua sendo o canal. O Fiora gera a **mensagem de cobrança e de pendências** para colar no grupo, padrão que a central de notas já adota.

### Inventário dos relatórios do Soul MV (pacote local de 13/12/2026)

O pacote foi extraído só para inspeção, fora do repositório, e nada dele foi importado ao banco. Os números abaixo são agregados.

| Relatório | Arquivos | Grão e conteúdo | Período | Uso |
| --- | --- | --- | --- | --- |
| R_CONS_DIARIO | 17 | Produto × dia, com total, média, **saldo** e **projeção** do próprio MV | Jun/2025 a out/2026. O banco tem 2026 | Somente 2026 é usado: o perfil de consumo mudou (decisão de 13/12) |
| R_CONS_ESTOQUE | 2 (2025, 2026) | Produto × mês, com quantidade e valor movimentados | 2025 e 2026 | Em jan/2026 coincide com o diário em 634 de 691 produtos (92%): é a versão mensal do mesmo escopo e serve para conferência |
| R_CONSUMO_ALFABETICA | 1 | Consumo **por estoque**, com custo unitário, quantidade, valor e curva ABC por estoque | Amostra de 1 estoque (cerca de 160 produtos). O CSV não informa o estoque nem o período | Base para S7, se puder ser emitido por estoque e por período (diário ou mensal) |
| R_SAI_SETOR_ESP_CONSO | 9 | Saídas por **setor de destino** (46 a 57 setores por mês), por espécie, com quantidade, valor e devoluções | Out/2025 e fev a set/2026 | Hoje é usado só para preços. Também mostra consumo por setor, útil para explicar picos (S1). O CAF aparece como setor de destino, o que indica movimento interno a excluir das taxas |
| R_POS_EST | 1 | Produto × estoque, com **mínimo, máximo, ponto de pedido**, saldo atual e custo médio, além da hierarquia espécie → classe → subclasse | Posição única. Oito estoques: 996, 997, 998, 999, 1059, 1103, 1458, 1765 | O mínimo, o máximo e o ponto de pedido estão preenchidos **apenas no CAF (999), em 237 produtos**, e zerados nos demais, inclusive 997 e 998. A hierarquia espécie/classe pode substituir a classificação manual de categorias |
| R_COMPARATIVO_PRECOS | 2 (2025, 2026) | Entradas por produto e espécie, com valor real e valor faturado | 2025 e 2026 | Preço de entrada alternativo para os meses sem R_SAI_SETOR (jan e nov) |
| R_RESUMO_ENTRADA | 15 | Igual ao formato já importado | **Set/2025 a nov/2026**. O banco só tem 2026 | Estende o histórico de recebimentos |
| relatórios.rar | 1 | Cópia dos mesmos relatórios | — | Nenhum uso adicional |

**Ainda não estão no pacote:** transferências entre estoques, Pedidos Confirmados e o consumo por estoque com período identificado.

**Indícios sobre os tipos de entrada (agregados, sem confirmação).** O tipo 1 é compra com nota fiscal: 94% das linhas, 0% sem NF e 0% com preço zero. O tipo 4 não tem NF em 100% das linhas e não tem preço zero, padrão compatível com empréstimo ou devolução. Os únicos tipos com linhas de valor zero são 48 (20%), 142 (33%), 78 (11%), 31 (5%) e 3 (3%). São os candidatos a bonificação/doação, mas nenhum é inequívoco. Até a confirmação, lead time e pontualidade usam somente o tipo 1. Os demais tipos ficam como entrada física: somam ao saldo, mas não contam como compra.

## 1. Catálogo de serviços propostos

| ID | Serviço | Problema | Descrição | Saída operacional |
| --- | --- | --- | --- | --- |
| S1 | Alerta de reativação e de pico de consumo | 1 | Detecta itens sem movimento por N meses que voltam a ser consumidos e itens com consumo recente acima da faixa histórica. O método é robusto: mediana com MAD ou percentil, sem modelo opaco. | Lista diária com o motivo do alerta: "sem consumo por 4 meses e 37 und em 5 dias" ou "consumo 3,2× acima da mediana de 90 dias" |
| S2 | Cobertura e risco de ruptura institucional | 5, 6, 2 | Calcula os dias de cobertura com saldo utilizável (lotes não vencidos) e a taxa de consumo líquido. A data estimada de ruptura considera a validade (FEFO). | Lista diária de estoque crítico, que substitui o monitoramento manual |
| S3 | Conciliação de itens críticos com pedidos em andamento e recebimentos | 6, 3 | Cruza a lista crítica com as OCs abertas e as entradas registradas. Marca o pedido "já recebido", "recebido parcialmente", "atrasado" ou "sem pedido". | A lista crítica exclui o que já chegou e destaca o que não tem pedido |
| S4 | Acompanhamento de entregas | 3 | Fila de OCs por data prevista, com atraso, entrega parcial e lead time real por fornecedor. | Lista de cobrança aos fornecedores e indicador de pontualidade |
| S5 | Registro e acompanhamento de demandas ao setor de compras | 4 | Registro estruturado de cada demanda, com solicitante, item, quantidade, prazo, prioridade e estado, e com histórico e lembretes de cobrança. Substitui o controle por WhatsApp sem tentar interpretar mensagens. | Fila com prazos (SLA) e lista de pendências por solicitante |
| S6 | Registro e análise de compras emergenciais | 2 | Registra a compra emergencial com uma causa-raiz classificada: pico, ruptura não prevista, atraso de entrega, erro de saldo, item novo ou falha de planejamento. Liga a compra aos alertas S1 a S4 que deveriam tê-la evitado. | Justificativa pré-preenchida com a evidência e um Pareto das causas |
| S7 | Reposição da 997 e da 998 a partir do 1059 ou do CAF | 5 | Sugestão de transferência por estoque, baseada em consumo **local** (dispensação da farmácia) e não institucional, com mínimo e máximo por local. | Lista de separação semanal ou diária por farmácia |
| S8 | Acuracidade de estoque por contagem cíclica | 7 | Programa de contagens priorizado por ABC, XYZ e risco. Registra o saldo do sistema e a contagem e calcula acuracidade e divergência valorizada. | Agenda de contagens e indicador de acuracidade por local e por classe |
| S9 | Qualidade e atualidade dos dados (pré-requisito) | Todos | Indica a defasagem de cada fonte, a cobertura de preços, as unidades divergentes, os lotes com validade implausível e os itens sem categoria. | Faixa de confiança mostrada em cada tela analítica |
| S10 | Classificação ABC/XYZ institucional | 5, 7, 2 | ABC por valor consumido, com variabilidade calculada e criticidade definida pela equipe. A classificação alimenta S2, S7 e S8. | Segmentação para priorizar os serviços acima |
| S11 | Demanda reprimida e ruptura observada | 1, 5 | Distingue "não consumiu porque não havia saldo" de "não houve demanda". | Corrige as médias de S2 e S7 e os alertas de S1 |
| S12 | Excesso, validade próxima e remanejamento | Oportunidade | Identifica lotes que vencem antes de serem consumidos no ritmo atual e saldos parados em estoques satélite. | Lista de remanejamento e perda evitável em R$ |

## 2. Auditoria dos dados disponíveis

### Visão geral

| Tabela | Linhas | Grão | Fonte | Período | Atualidade |
| --- | --- | --- | --- | --- | --- |
| `daily_consumptions` | 218.402 | item × dia | R_CONS_DIARIO | 01/01 a 29/11/2026 (333 dias, sem lacunas) | Importado em 29/11, 14 dias de defasagem |
| `monthly_consumptions` | 7.201 | item × mês | Derivada do diário | Jan a nov/2026 | Igual ao diário |
| `monthly_item_prices` | 6.815 | código × mês | R_SAI_SETOR_ESP_CONSO | Fev a out/2026 | Sem jan e sem nov |
| `stock_entries` | 4.912 | linha de entrada | R_RESUMO_ENTRADA | 05/01 a 27/11/2026 | Importado em 30/11 |
| `stock_balances` + `batches` | 3.156 / 1.570 | item × lote × local | Espelho PDF | **Apenas a posição atual** (29/11) | Sem histórico versionado |
| `inventory_positions` | 2.691 | item × local × mês | Captura do espelho | **Um único mês** (nov/2026) | — |
| `locations` | 52 | estoque | Espelho | — | 997, 998, 1059, 996, 999 e 47 estoques satélite |
| `items` | 1.375 | produto | Diário e espelho | Cadastrados de 07 a 11/2026 | 157 unidades distintas |
| `purchase_requests` / `lines` | 3 / 3.074 | pedido × item | Fiora | Pedidos internos de teste/uso inicial | 68 linhas aprovadas |
| `danfes` + `invoice_*` | 4 / 47 eventos | nota | Portal Danfe, XML, Trello | 12 e 13/12/2026 | Módulo recém-implantado |
| `location_stock_checks` | **0** | contagem | Fiora | — | Nunca usado |
| `item_catalog_settings` | **1** | item | Fiora | — | Estoque padrão definido para 0 itens |
| `item_criticality_changes` | **1** | item | Fiora | — | XYZ praticamente vazio |
| `stock_export_rules`, `purchase_products`, `abc_classification_results` | **0** | — | Fiora | — | Parametrização inexistente |

### Perfil por fonte

**Consumo diário (R_CONS_DIARIO).**
- O grão está correto e não há duplicidade em `(ItemId, Date)`. Cada item-mês presente é denso, com 28 a 31 linhas. Dos registros diários, 62% são zeros, 0,7% são negativos (devoluções) e 0,3% são fracionados.
- **O diário não tem dimensão de local ou de setor.** O consumo é registrado por item e dia, sem indicar de qual estoque saiu nem para onde foi.
- **Hipótese:** o relatório cobre o hospital inteiro. Ele contém material de escritório, rouparia, TI e 156 órteses e próteses, itens que não passam pela farmácia. 269 itens consumidos desde outubro não têm saldo em 996, 997, 998, 999 ou 1059, apenas em satélites ou em nenhum local.
- **A ausência de um item num mês não é zero registrado.** Nenhum dos 7.201 item-meses tem total zero, ou seja, o relatório só lista itens com movimento no mês. Em jan a out, 324 itens aparecem em apenas 1 mês e 405 têm meses ausentes entre meses presentes. O consumidor dos dados precisa tratar "mês ausente" como "sem movimento reportado" e não como lacuna de importação. Hoje o código de compras trata essa ausência como lacuna.
- Novembro tem 331 itens, contra cerca de 680 nos demais meses, porque o mês estava parcial (até 29/11).
- Histórico de 11 meses: suficiente para médias de 30/60/90 dias e para detectar desvios. **Insuficiente para sazonalidade anual.**
- Há padrão semanal: sábado e domingo concentram cerca de 11% do consumo cada, contra 14% a 17% nos dias úteis. Médias por dia corrido e médias por dia útil produzem resultados diferentes.
- Intermitência: dos 391 itens presentes nos 10 meses, 190 têm mais de 50% de dias com zero. Para esses itens, a média diária é instável e convém agregar em semanas ou quinzenas.
- ~~Não é possível separar transferência de consumo final no diário.~~ **Resolvido em 13/12/2026:** o R_CONS_DIARIO não inclui transferências, porque os satélites registram a própria saída. Ele mede consumo final institucional. Continua sem local, portanto não serve para a reposição por estoque.

**Preços (R_SAI_SETOR_ESP_CONSO).**
- Entre 2,6% e 19% dos códigos não têm preço, conforme o mês (junho a agosto são os piores).
- Faltam as competências de jan e nov. A tabela `financial_imports` tem cinco competências duplicadas: são reimportações, porque o importador substitui o conjunto. Nenhum preço é zero.
- 6.068 dos 7.201 item-meses de consumo têm preço (84%). Isso basta para a curva ABC (175 itens A, 248 B, 741 C em jan a out), mas não para valorizar o mês corrente.

**Entradas (R_RESUMO_ENTRADA).**
- Registram somente recebimentos no Almoxarifado (996) e no CAF (999). São 166 fornecedores em texto livre, sem CNPJ, por isso não há chave confiável com `suppliers`.
- 5,4% das linhas não têm número de NF. Em 12,5% das linhas a unidade difere da unidade cadastrada.
- Há tipos de documento além da compra: 1 corresponde a 94% das linhas, e também aparecem 4, 3, 31, 48, 78, 142 e 82. **Hipótese:** incluem doação, empréstimo e devolução. Esses tipos precisam ser mapeados antes de calcular lead time ou entradas de compra.
- Não há data do pedido nem número da OC. **As entradas permitem saber quando chegou, mas não quando foi pedido, nem quanto foi pedido.**

**Espelho de estoque (PDF).**
- Contém lote, validade e local para 52 estoques. Não há saldos negativos, e os zeros são raros.
- Validade implausível: 2 lotes têm ano ≥ 2090 ou < 2000 (um deles em 3030). 12 lotes vencidos ainda têm saldo.
- **Não há histórico.** O espelho substitui a posição anterior. `inventory_positions` guarda um único mês, então não é possível reconstruir rupturas passadas nem a evolução do saldo.
- A posição está datada de 29/11, com 14 dias de defasagem em relação à data desta auditoria. Isso inviabiliza o monitoramento diário enquanto a importação continuar manual e esporádica.

**Cadastro.**
- Códigos únicos e nenhum código com zero à esquerda na base atual. A regra de preservação continua válida.
- 157 unidades distintas, com ruído de extração do PDF (por exemplo, "COMPRIMI DO" e "AM P 10ML").
- 811 item-meses (11%) têm unidade do relatório diferente da unidade cadastrada. Sem conversão definida, quantidades em unidades diferentes não podem ser somadas nem comparadas com o saldo.
- 10 itens estão como `UnconfirmedUse`. Os tipos genéricos herdados dos importadores ainda exigem classificação.

**Compras, notas e acompanhamento.**
- O módulo de notas está funcional, com 4 notas registradas entre 12 e 13/12.
- O pedido de compras do Fiora é a **solicitação interna** (3 pedidos). Nada é registrado sobre a OC emitida no MV, a resposta do fornecedor ou a previsão de entrega, e a documentação de compras confirma essa ausência (`historico/pedido-de-compras.md`, "Ordens e prazos").
- Não há base de demandas recebidas pelo WhatsApp nem de compras emergenciais. As especificações de "emergência" existiram apenas em protótipo (`arquitetura.md`).

### Achados sobre o código atual (para a próxima fase)

| Achado | Evidência | Risco |
| --- | --- | --- |
| `ReplenishmentService` usa o diário institucional como consumo local da 997/998 | Junta `daily_consumptions` ao estoque padrão do item, mas o diário não tem local | A reposição da farmácia seria dimensionada pelo consumo do hospital inteiro e por transferências |
| A reposição depende de `item_catalog_settings.DefaultLocationId`, preenchido em 0 itens | 1 registro, sem local | A tela de reposição retorna listas vazias |
| A acuracidade depende de `location_stock_checks`, que tem 0 linhas | — | O indicador nunca foi alimentado |
| Sete serviços analíticos (`ConsumptionAnalysis`, `Forecast`, `DataQuality`, `InventoryAnalysis`, `AbcClassification`, `PurchasePlanning`, `ConsumptionAggregation`) lançam `NotImplementedException` | `grep` nos serviços | Contratos órfãos que devem ser reavaliados antes de reconstruir |
| O cálculo de compras trata o item ausente do diário como dia "não disponível" | `pedido-de-compras.md`, "Consumo" | Itens intermitentes ficam sem sugestão, ou com sugestão baseada só nos meses com movimento, o que superestima a média |

## 3. Matriz de viabilidade

Legenda: **A** implementável com os dados atuais · **B** implementável mediante tratamento ou cruzamento · **C** depende de novos dados · **D** depende de um processo operacional novo.

| Serviço | Classe | Justificativa | Confiabilidade esperada |
| --- | --- | --- | --- |
| S9 Qualidade e atualidade dos dados | **A** | Datas de importação, nulos de preço, unidades divergentes e validades implausíveis já são mensuráveis | Alta |
| S10 ABC institucional | **A/B** | 84% dos item-meses têm preço, e o R_COMPARATIVO_PRECOS cobre os meses que faltam. É preciso tratar as unidades divergentes | Alta para ABC. XYZ calculado é viável; XYZ por criticidade depende da equipe (D) |
| S1 Reativação e pico | **B** | O diário não inclui transferências (confirmado em 13/12). A base válida é jan/2026 em diante. O mês ausente precisa ser tratado como zero reportado. Há de 4 a 28 reativações por mês após 3 meses sem movimento. O R_SAI_SETOR permite apontar qual setor causou o pico | Alta |
| S2 Cobertura e risco de ruptura institucional | **B** | Cruza a soma dos lotes utilizáveis de todos os locais com a taxa de consumo final. Exige tratar unidades, lotes vencidos ou implausíveis e intermitência (agregação semanal). Importação diária confirmada | Alta, com importação diária |
| S12 Excesso e validade | **B** | Lote, validade e local existem e a taxa vem do diário | Média |
| S3 Crítico × pedidos × recebimentos | **B + D** | A parte "já recebido" é viável agora, cruzando a lista crítica com `stock_entries` por item e data. A parte "pedido em andamento" depende dos pedidos gerados no Fiora (decisão de 13/12) | Média. Alta quando os pedidos do Fiora tiverem fornecedor e previsão |
| S4 Acompanhamento de entregas | **B + D** (a previsão informada foi viabilizada em 13/12, com o PDF enviado na confirmação) | O relatório de Produtos Confirmados traz OC, cotação, código MV, quantidade, data da confirmação e prazo em dias, o suficiente para calcular a previsão. O Fiora registra o número da OC e concilia com as entradas pelo código e com a NF pela cotação. O processo pendente é ter acesso ao PDF na confirmação. Sem ele, o comprador digita a previsão | Alta se o PDF estiver disponível na confirmação. Média com registro manual |
| S7 Reposição 997/998 | **B + D** | O consumo da 997 vem do R_CONSUMO_ALFABETICA, que precisa ser reemitido com período explícito e também para 998 e 1059. Mínimo, máximo e ponto de pedido ficam no Fiora (decisão de 13/12), sugeridos pelo consumo e aprovados pela farmácia. As transferências não bloqueiam. O diário institucional não deve ser usado | Alta após o importador e a parametrização dos itens A/Z |
| S11 Demanda reprimida | **B (com tempo)** | A importação diária do espelho, se versionada por data, acumula o histórico de saldo necessário | Viável após cerca de 8 a 12 semanas de histórico |
| S5 Demandas ao setor de compras | **D**, com base existente | O grupo de WhatsApp tem cerca de 50 mensagens por dia útil. Metade é documental (cotação, boleto, carta de correção, divergência OC × NF) e cabe na Central de Notas existente. A outra metade se resolve pelo acompanhamento de OCs (S4) | Alta, desde que o registro substitua ou acompanhe as mensagens |
| S6 Compras emergenciais | **D** (+B) | A amostra do grupo mostra 46% de solicitações emergenciais e 6 de 19 sem motivo declarado. O registro e a causa precisam nascer no Fiora. A evidência vem de S1 a S4 | Alta com o processo. O valor analítico cresce com S1 a S4 |
| S8 Acuracidade | **D**, com linha de base | A estrutura existe (`location_stock_checks` e o endpoint de contagem), mas nunca foi usada. A rotina já existe: 1/4 da 997 por plantão. O grupo da farmácia tem 282 relatórios "N erros e M ajustes" (fev a dez/2026) aproveitáveis como linha de base de erros, mas sem denominador e sem item. O processo passa a ser registrar a contagem no Fiora, com a lista do plantão gerada pelo Fiora | Alta com o processo. A linha de base histórica é indicativa |

## 4. Dados faltantes

| Dado | Finalidade | Serviços | Forma provável de obtenção |
| --- | --- | --- | --- |
| Consumo/dispensação **por estoque** (997, 998) e por setor de destino, separando transferência e consumo | Taxa local de reposição e distinção entre uso e transferência | S7, S1, S2, S11 | Relatório do Soul MV de saídas por estoque ou por setor, com o tipo de movimento (dispensação ao paciente, transferência entre estoques, baixa, devolução). Verificar se R_CONS_DIARIO aceita filtro por estoque |
| Transferências entre estoques (origem, destino, data, quantidade) | Reposição real do 1059 para 997/998 e do 996/999 para satélites | S7, S12 | Relatório de transferências do MV |
| Pedido de compra após a aprovação: fornecedor, data de envio, previsão, situação e parcelas | Entregas, pedidos em andamento, lead time e conciliação com recebimentos | S3, S4, S6 | **Gerado no Fiora** (decisão de 13/12). Estender o fluxo atual de pedidos, que hoje termina na aprovação interna |
| Solicitação de compra (requisição) no MV, com data e marcação de urgência | Medir as emergências e o ciclo da solicitação até a OC | S6, S4 | Relatório de solicitações do MV, se o campo de urgência existir |
| Histórico do saldo (espelho diário versionado) | Detectar rupturas passadas e demanda reprimida e medir a evolução da cobertura | S11, S2, S8 | Importação diária confirmada. Falta capturar a posição por **data**: hoje `inventory_positions` usa o mês e uma nova importação substitui a do mesmo mês |
| Solicitações não atendidas da farmácia | Saber quando a ausência de consumo foi falta de saldo | S11, S1 | Relatório do MV de prescrições ou solicitações não atendidas, se existir. Senão, registro operacional |
| Mapa CNPJ ↔ fornecedor das entradas | Lead time e pontualidade por fornecedor | S4 | O relatório de entradas com CNPJ ou o cruzamento pelo número da NF com `danfes` |
| Tabela de tipos de documento de entrada | Separar compra de doação, empréstimo e devolução | S3, S4, S12 | Consulta ao MV ou ao responsável pelo recebimento |
| Conversões de unidade (unidade do relatório ↔ unidade cadastrada) | Somar e comparar consumo, entradas e saldo | S2, S7, S10 | Cadastro mantido pela equipe no Fiora (`stock_export_rules` já prevê o fator) |
| Estoque padrão, mínimo e máximo por local | Parâmetros de reposição | S7 | Cadastro pela farmácia, começando pelos itens A/Z |
| Criticidade XYZ (decisão da equipe) | Priorizar alertas e contagens | S2, S8, S10 | Rotina de classificação, começando pelos itens A |
| Demandas encaminhadas a compras | Fila, prazo e cobrança | S5 | Registro no Fiora: formulário curto ou link compartilhável no próprio WhatsApp |
| Contagens físicas | Acuracidade | S8 | Rotina de contagem cíclica registrada no Fiora |

## 5. Ordem recomendada de implementação

| Ordem | Entrega | Motivo |
| --- | --- | --- |
Ordem revisada após as respostas de 13/12/2026. **Andamento:** as etapas 0 (fotografia diária do espelho) e 1 (S9) foram implementadas na [Fase 2](phase-02-data-health.md). Os importadores da etapa 0 ficaram para a etapa 2. A etapa 3 (S10 ABC e regularidade, com fila de criticidade) foi entregue em [S10](phase-03-abc-xyz.md). A primeira parte da etapa 6 (pedido de compras da sugestão à aprovação) foi antecipada a pedido do usuário: [Pedido de compras](phase-04-pedido-de-compras.md).

| Ordem | Entrega | Motivo |
| --- | --- | --- |
| 0 | **Base de dados confiável**: reemitir o consumo por estoque (997, 998, 1059) por mês, de jan a nov/2026; versionar o espelho por data; confirmar o acesso ao PDF de Produtos Confirmados no momento da confirmação. O relatório de transferências pode vir depois | Separar consumo de transferência é a condição para todo cálculo de taxa. O versionamento diário precisa começar cedo, porque o histórico só se acumula com o tempo |
| 1 | **S9 Qualidade e atualidade** | Com importação diária, a defasagem passa a ser um alerta operacional: "o espelho de hoje não foi importado" |
| 2 | **Importador de consumo por estoque e de transferências** | Destrava S7 e corrige a base de S1, S2 e S10. A origem e o formato já estão confirmados |
| 3 | **S10 ABC e XYZ calculado** | Prioriza a parametrização (mínimos e máximos, unidades, criticidade) e as contagens |
| 4 | **S2 Cobertura e risco de ruptura** + parte "recebido" de **S3** | Ataca o problema 6 diretamente, com dados do dia |
| 5 | **S7 Reposição 997/998** | Consumo local disponível. Começa pelos itens A/Z com mínimos e máximos cadastrados. Substitui o cálculo atual, que usa o consumo institucional |
| 6 | **Pedido de compra no Fiora até a entrega** → **S3 completo**, **S4 Entregas** e **S6 Emergenciais** | O pedido emergencial é um tipo de pedido com causa classificada, sem fluxo separado. O número da OC do MV liga o pedido às entradas e aos Pedidos Confirmados, e essa ligação fornece lead time e pontualidade |
| 7 | **S1 Reativação e pico** | Mais confiável depois de excluir transferências. A reativação já é viável e pode ser antecipada se for urgente |
| 8 | **S5 Demandas a compras**, como extensão da Central de Notas (divergência OC × NF, carta de correção, relação de pendências para o grupo) | A análise do WhatsApp mostrou que metade do tráfego já cabe na central existente. Baixa complexidade e pode ser antecipado |
| 9 | **S8 Contagem cíclica e acuracidade** | A estrutura existe. Depende de rotina e se beneficia de ABC/XYZ |
| 10 | **S11 Demanda reprimida** e **S12 Excesso/validade** | Exigem de 8 a 12 semanas de espelho diário versionado |

### Premissas questionadas

- **Compras emergenciais (2) é um sintoma, não um problema independente.** A justificativa costuma nascer de 1, 3, 5 ou 6. Registrar a emergência com a causa classificada e atacar as causas reduz o volume mais do que um gerador de justificativas.
- **Não integrar o WhatsApp.** Interpretar conversas é frágil e envolve dados pessoais. Um registro curto no Fiora, cujo link pode ser enviado pelo próprio WhatsApp, produz dados estruturados com menor custo e menor risco.
- **"Itens já recebidos" na lista crítica** se resolve com dados mais recentes, não só com cruzamento: a importação diária do espelho e das entradas elimina a maior parte desses falsos críticos. Mesmo com as OCs, uma lista baseada num espelho de 14 dias atrás continua errada.
- **A reposição da 997/998 não deve usar o consumo institucional.** A abordagem mais eficiente pode ser um mínimo e máximo por local revisado mensalmente, com reposição por gatilho. Uma previsão sofisticada sobre um consumo local que ainda não temos seria menos útil.
- **Previsão complexa não é necessária agora.** Com 11 meses de histórico e mais da metade dos itens intermitentes, médias robustas, cobertura em dias e alertas por limiar explicável são mais confiáveis do que modelos de séries temporais.

## 6. Dúvidas operacionais antes da Fase 2

### Ainda abertas

1. ~~**Transferências:** amostra prevista para 14/12.~~ **Premissa adotada em 13/12/2026, por decisão do usuário:** o MV emite o relatório de transferências entre estoques com os campos necessários (origem, destino, data, item, lote e quantidade). O formato será validado com a amostra quando o importador for construído. **A Fase 1 está encerrada.**

**Respondido em 13/12/2026:** a contagem confere **os lotes**, e a 998 tem rotina similar à da 997. Consequências para S8:
- O grão da contagem é **estoque × item × lote**. `location_stock_checks` guarda hoje estoque × item × dia, sem lote, e precisará ganhar o lote na Fase 2. Isso é uma mudança de modelo e exige migration autorizada.
- A acuracidade será medida em dois níveis: **por item** (o saldo total confere) e **por lote** (lote e validade conferem). O segundo indicador também alimenta o FEFO e o risco de validade (S12).
- A lista do plantão gerada pelo Fiora vale para a 997 e a 998, cada uma com seu rodízio de 1/4 do estoque por plantão.

As demais pendências (tipo de entrada de bonificação/doação e escopo dos satélites) não bloqueiam a Fase 2.

### Lista original

1. **O que o R_CONS_DIARIO mede exatamente?** O relatório é extraído de qual estoque, ou de todos? Uma saída da 997 para um estoque satélite (990, 1002, 1069 e outros) entra como consumo? E a dispensação ao paciente a partir do satélite?
2. O Soul MV permite emitir o consumo diário **filtrado por estoque** (997 e 998 separadamente) ou um relatório de saídas por tipo de movimento?
3. Existe um relatório de **transferências entre estoques** que possa ser exportado em CSV?
4. Existe um relatório de **ordens de compra** com data, quantidade pedida, previsão de entrega e situação? E de **solicitações de compra** com marcação de urgência?
5. Como a compra emergencial é registrada hoje: há campo no MV, documento ou apenas mensagem? Quem justifica e quem aprova? Quantas ocorrem por mês, aproximadamente?
6. Qual é o volume diário de demandas enviadas a compras por WhatsApp? Quem envia (setores, farmácia, almoxarifado)? Quais informações sempre faltam?
7. Com que frequência é viável importar o espelho de estoque, as entradas e o diário: diária, dias úteis ou semanal? Existe alguém responsável por isso?
8. Os 47 estoques satélite fazem parte do escopo, ou o foco é 996, 997, 998, 999 e 1059?
9. Quais são os códigos de tipo de documento de entrada (1, 3, 4, 31, 48, 78, 82, 142) e quais correspondem a compra?
10. Quem decide as conversões de unidade e a criticidade XYZ? A equipe aceita começar pelos itens A, cerca de 175?
11. Há contagens físicas feitas hoje, mesmo que em papel? Há capacidade para uma rotina de contagem cíclica diária (por exemplo, 10 a 20 itens por farmácia)?
12. O papel de cada estoque está correto: 1059 abastece 997 e 998, enquanto 996 e 999 recebem os fornecedores? Algum item vai direto do fornecedor para a 997 ou a 998?

## Anexo: consultas de perfil executadas

Todas as consultas usaram apenas `SELECT` agregados: contagem por tabela, cobertura por mês, duplicidade de `(ItemId, Date)`, zeros e negativos, presença de item por mês, reativação após 3 meses sem registro, intermitência por proporção de dias zerados, concentração ABC com o preço disponível, divergência de unidade, cobertura de preço, tipos de documento de entrada e saldos por local. Repita as consultas após novas importações para atualizar os números deste documento.
