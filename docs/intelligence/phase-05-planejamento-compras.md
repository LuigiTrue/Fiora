# Fase 5: fontes e método do pedido de compras

> Desde 28/12/2026 as etapas do pedido são os tipos do cadastro. Onde este documento cita as quatro etapas, `Sections.FromType` ou a aba **Sem etapa**, vale a [Separação por tipo](phase-04-pedido-de-compras.md#separação-por-tipo-28122026).

Data: 14/12/2026. O usuário pediu duas coisas: avaliar quais relatórios do Soul MV servem melhor ao pedido de compras e planejar o uso deles segundo as referências de gestão de estoques. Hoje as planilhas de compras usam o **consumo por estoque** e a **posição de estoque**, e o usuário considera o resultado impreciso.

Esta fase só analisa e planeja. Nada foi importado e o código não mudou. A análise foi feita fora do repositório, sobre o pacote local de relatórios. Este documento traz apenas números agregados: nenhum produto, fornecedor ou valor individual.

## Resposta curta

Nenhum relatório basta sozinho. O pedido precisa de três bases e de três apoios:

| Papel | Relatório | Por quê |
| --- | --- | --- |
| **Demanda** | `R_CONS_DIARIO` (já importado) | É o consumo final do hospital, sem transferências (resposta de 13/12). Por ser diário, permite medir variabilidade, intermitência e ruptura. Também é a única base em que dia sem saída vale zero |
| **Saldo utilizável** | `R_CONF_LOTE`, que é o próprio espelho de estoque (resposta de 14/12) | Coincide com a posição de estoque em 99,3% dos pares produto × estoque. Além disso, traz o lote, a validade e todos os 57 estoques. O Fiora já importa a versão em PDF |
| **Recebimentos, preço e fornecedor** | `R_RESUMO_ENTRADA` (já importado) | Registra cada entrada com data, quantidade, preço, fornecedor e nota. Serve para conciliar as OCs do Fiora e, depois, medir o prazo de entrega real |
| Histórico longo e conferência | `R_CONS_ESTOQUE` | Tem consumo mensal de 01/2024 a 11/2026 (35 meses), contra 17 meses do diário. Serve para sazonalidade e para conferir o diário. A coluna de média **não** deve ser usada (ver abaixo) |
| Fechamento mensal e cadastro | `R_POS_EST` | É a posição consolidada que a gestora gera no início de cada mês (resposta de 14/12). Serve para conferir o espelho do mesmo dia e traz a hierarquia espécie → classe → subclasse, útil para as etapas do pedido. Os mínimos e máximos só existem no CAF (999): 122 produtos na posição de 14/12 |
| Explicação de picos e preço | `R_SAI_SETOR_ESP_CONSO`, `R_COMPARATIVO_PRECOS` | Já são usados para preço. O primeiro também mostra qual setor causou um pico |

O **consumo por estoque** (`R_CONSUMO_ALFABETICA`) não serve como base do pedido de compras. Ele mede a saída de um estoque, o que inclui as transferências internas, e o CSV não informa nem o estoque nem o período. Esse relatório pertence à reposição interna 997/998 (S7 da [Fase 1](phase-01-data-audit.md)), não à compra.

## Por que as planilhas erram

### 1. A coluna de média do `R_CONS_ESTOQUE` ignora os meses sem consumo

A planilha calcula a própria média e conta os meses sem consumo (resposta de 14/12). Este problema, portanto, não a afeta, mas impede o Fiora de reaproveitar a coluna do relatório. O próprio `R_CONS_ESTOQUE` avisa: *"O cálculo da média deste relatório é feito com base nos meses que houveram movimentações"*. Num item que saiu 30 unidades em um único mês de seis, essa média dá 30 por mês, quando o real é 5.

Medido nos 12 meses fechados de 11/2025 a 10/2026, em 1.188 produtos com consumo:

| Meses com movimento | Produtos |
| --- | --- |
| 12 de 12 | 355 (30%) |
| 7 a 11 | 230 |
| 4 a 6 | 130 |
| 1 a 3 | 473 (40%) |

Em 61% dos produtos, a média "só meses com movimento" fica mais de 25% acima da média real. A razão entre as duas tem mediana de 2,0, percentil 75 de 6,0 e percentil 90 de 12,0.

### 2. A quantidade é escolhida perto do maior mês, para todos os itens

Resposta de 14/12: a planilha mostra, por produto, o consumo de cada mês e a média aritmética simples, que conta os meses sem consumo. O comprador define a quantidade a partir da média, **geralmente considerando o mês de maior consumo dos últimos 3 meses**. Em seguida, usa a planilha para acompanhar a chegada e para fazer a solicitação no Soul MV.

Escolher o maior mês é, na prática, um estoque de segurança implícito, igual para todos os itens. Para medir o efeito, classificamos o padrão de demanda semanal de 2026 de cada produto pelo método de Syntetos, Boylan e Croston (intervalo médio entre demandas × variação do tamanho). Depois, ensaiamos cada regra contra o consumo do mês seguinte, em sete origens (03 a 09/2026). Medimos três coisas:

- **WAPE:** erro absoluto ponderado pelo valor;
- **viés:** quanto a regra compra acima (+) ou abaixo (−) do consumo, em valor;
- **cobre o mês:** proporção dos meses com consumo em que a quantidade foi suficiente.

| Padrão (participação no valor) | Média com zeros, 6 m | Média dos meses com movimento, 6 m | Maior mês dos últimos 3 | Maior mês dos últimos 6 |
| --- | --- | --- | --- | --- |
| Suave (59%) | 21% / −5% / 46% | 20% / −5% / 46% | 27% / +15% / 72% | 30% / +23% / 81% |
| Errático (8%) | 53% / +8% / 58% | 56% / +13% / 59% | 94% / +62% / 74% | 135% / +115% / 84% |
| Intermitente (16%) | 86% / +7% / 32% | 149% / +100% / 56% | 135% / +91% / 64% | 201% / +173% / 78% |
| Irregular, *lumpy* (12%) | 111% / +1% / 47% | 143% / +57% / 59% | 175% / +100% / 67% | 240% / +194% / 79% |
| Esporádico, < 2 semanas com saída (4%) | 239% / +39% / 2% | 911% / +713% / 6% | 555% / +356% / 1% | 916% / +717% / 6% |
| **Total** | 50% / **0%** / 42% | 84% / **+41%** / 52% | 82% / **+51%** / 67% | 116% / **+94%** / 78% |

Cada célula mostra WAPE / viés / cobre o mês. Leituras:

- **A regra da planilha (maior mês dos últimos 3) compra 51% acima do consumo e, mesmo assim, deixa faltar em 33% dos meses.** A proteção extra é distribuída por igual, e por isso fica cara nos itens irregulares e insuficiente nos críticos. A coluna de 6 meses aparece só como comparação.
- **Nos itens regulares (59% do valor), o custo é moderado:** +15% para cobrir 72% dos meses. A maior parte do excesso vem dos itens intermitentes e irregulares (28% do valor), em que a regra compra de 1,9 a 2,0 vezes o consumo.
- **Nenhuma regra cobre os esporádicos.** Para eles, prever pelo histórico não funciona, e a política é outra: mínimo fixo para os críticos e compra sob demanda para os demais.
- **Média com zeros não tem viés.** Por isso ela é o ponto de partida certo para a previsão. A proteção deve ser somada à parte, item a item.
- **Métodos sofisticados não ajudaram.** O SBA (Croston corrigido) não superou a média simples com zeros na agregação mensal (WAPE total de 61% contra 51%). Isso é coerente com a literatura de demanda intermitente: com histórico curto, a política de estoque pesa mais que o modelo de previsão.

**Também testamos um quantil empírico.** O alvo foi o quantil das somas móveis de 30 dias dos últimos 180 dias, nos níveis 80%, 90% e 95%. A cobertura realizada ficou abaixo da nominal: 65%, 75% e 79%. O custo foi igual ou maior que o do maior mês: +27%, +82% e +96%. Nos intermitentes e irregulares, cobrir 76% dos meses custou +156% a +180%. Conclusões:

1. Com este histórico, proteger itens irregulares a 90% ou mais é intrinsecamente caro, seja qual for a fórmula. A decisão é **de onde** gastar essa proteção, e não **como** calculá-la.
2. O teste mês a mês é pessimista. Numa política periódica, a sobra de um mês protege o seguinte. O nível de serviço real só pode ser avaliado **simulando o saldo ao longo do tempo** (ver P5).

O motor do Fiora já conta zero no dia importado sem registro (Fase 4) e escolhe a janela por ensaio retrospectivo. **A base de demanda do Fiora já corrige o viés da média.** O que falta está no saldo, em uma proteção diferenciada por item e no prazo.

### 3. A posição de estoque esconde saldo e validade

- **Cobertura.** O `R_POS_EST.csv` de 23/11 tem 8 estoques. A posição de 14/12 (`.xls`) e o `R_CONF_LOTE` têm 57. Os 49 estoques que faltavam guardam R$ 165 mil, 15% do valor total, e 113 produtos aparecem apenas neles. Eles são de dois tipos (ver [Papel dos estoques](#papel-dos-estoques)):
  - **41 carrinhos, maletas e kits**, com R$ 14 mil e 25 produtos exclusivos. Esse saldo é reserva e não deve abater a compra.
  - **8 estoques de setor** (CME, hemodiálise, EPI, nutrição, higienização, lavanderia e manutenção), com R$ 151 mil e 88 produtos exclusivos.

  **Decisão de 14/12: o pedido considera somente os estoques 996, 997, 998, 999, 1059, 1103, 1765 e 1458**, os mesmos da rotina atual. O saldo dos outros 49 não abate a compra. Ao chegar a um setor ou a um carrinho, o produto já saiu do controle do pedido.
- **Validade.** A posição de estoque não traz lote nem validade. No `R_CONF_LOTE` de 14/12 há 3.653 lotes:
  - 5 vencidos;
  - 113 vencem em até 90 dias;
  - 310 sem validade informada;
  - 47 com validade posterior a 2035 (provável erro de digitação).
- **Vencimento antes do consumo.** Com o ritmo de consumo de ago a out/2026 e consumo FEFO, 96 produtos têm saldo que vence antes de ser usado, cerca de R$ 40 mil. Esse saldo não protege contra ruptura e não deveria abater a compra.
- **Estoques de composição fixa.** Carrinhos de parada, maletas e kits ficam sempre abastecidos (resposta de 14/12). O saldo deles é reserva obrigatória e não está disponível para o consumo corrente. Por isso, **não entra no saldo utilizável**. Somá-lo levaria a comprar de menos. Ignorá-lo também tem custo: quando um carrinho é aberto, a reposição sai do estoque central, e os lotes desses estoques vencem sem passar pela FEFO do almoxarifado. Nos 41 estoques de composição fixa há 1.743 lotes: 2 vencidos, 79 que vencem em até 90 dias, 149 entre 91 e 180 dias e 42 sem validade.

### Papel dos estoques

Seguindo a orientação de 14/12, o papel de cada estoque foi inferido pelo conjunto de produtos que ele guarda. O almoxarifado (996) e o CAF (999) ficaram de fora da comparação, porque todo produto passa por eles antes da transferência. Estoques com conjuntos parecidos (índice de Jaccard ≥ 0,6) formam um grupo. A espécie e a classe do `R_POS_EST` e os produtos característicos indicam o papel.

| Papel inferido | Estoques | Produtos | Valor | Saldo conta no pedido |
| --- | --- | --- | --- | --- |
| Almoxarifado | 996 | 436 | R$ 415 mil | Sim |
| CAF | 999 | 175 | R$ 274 mil | Sim |
| Farmácias | 997 (principal), 998 (centro cirúrgico), 1059 | 450 | R$ 157 mil | Sim |
| Higienização e lavanderia | 1765, 1768, 2669 | 52 | R$ 56 mil | Só 1765 |
| Manutenção e engenharia clínica | 1458, 2730 | 31 | R$ 53 mil | Só 1458 |
| CME | 1055 | 35 | R$ 49 mil | Não |
| Nutrição | 1137, 2749 | 17 | R$ 29 mil | Não |
| SESMT (EPI) | 1163 | 18 | R$ 20 mil | Não |
| Hemodiálise | 2390 | 17 | R$ 20 mil | Não |
| OPME e cirurgias | 1103 | 7 | R$ 7 mil | Sim |
| Carrinho de parada, padrão completo | 13 estoques (990 a 995, 1000 a 1004, 1069, 1071) | 80 (núcleo de 45 em todos) | R$ 7 mil | Não |
| Carrinho ou maleta de emergência, padrão reduzido | 8 estoques (1008 a 1011, 1450, 1786, 1858, 2015) | 59 (núcleo de 39) | R$ 2 mil | Não |
| Maleta de cirurgia (anestesia) | 11 estoques (1013, 1032 a 1034, 1152, 1153, 1158 a 1162) | 43 (núcleo de 18) | R$ 2 mil | Não |
| Maleta de transporte ou remoção | 1036, 2729 | 30 | R$ 0,2 mil | Não |
| Maleta de ambulatório | 1017 | 36 | R$ 0,7 mil | Não |
| Kits específicos (obstétrico, via aérea, curativo) | 1018, 1019, 1119, 1121, 1453, 1657 | 57 | R$ 3 mil | Não |

O **núcleo** é o conjunto de produtos presente em todos os estoques do grupo. Como os carrinhos e maletas ficam sempre abastecidos, o núcleo, com a quantidade mais frequente de cada produto, é uma boa estimativa da **composição padrão** de cada tipo. Ela pode ser sugerida pelo Fiora e confirmada pela Farmácia, sem digitação de listas.

Os papéis de 1017, 1036/2729 e dos kits foram inferidos com menos segurança. Como esses estoques não contam no saldo, eles só importam para a troca por validade e a recomposição (P3b).

### Escopo do pedido

Respostas de 14/12: o pedido do almoxarifado e da farmácia cobre **medicamentos, materiais médico-hospitalares, higienização e escritório**. **Somente três setores enviam pedido próprio: Nutrição (1137), CME (1055) e Hemodiálise (2390).** SESMT, manutenção e engenharia clínica entram no pedido normal. Os escritórios pedem pontualmente, sem consumo regular. O saldo considerado vem só dos estoques 996, 997, 998, 999, 1059, 1103, 1765 e 1458.

Consequências:

- **Os produtos dos três setores devem sair da sugestão.** No diário de 2026, eles respondem por 8,6% do valor consumido (CME), 3,3% (hemodiálise) e cerca de 3% (nutrição). Hoje o pedido do Fiora sugere esses produtos, e isso duplica o pedido do setor:
  - `Sections.FromType` coloca os itens de hemodiálise na etapa Materiais;
  - a Fase 4 tem uma etapa CME, que deve sair do pedido do almoxarifado e da farmácia.
- **Quem pede cada produto se decide pelo destino das saídas.** Estar no almoxarifado ou no CAF não indica uso compartilhado, porque todo produto passa por eles. O critério é o `R_SAI_SETOR_ESP_CONSO`, que mostra para quais setores o produto saiu. Proposta: o produto é do setor quando pelo menos 80% das saídas vão para ele. Aplicada aos 18 produtos que aparecem tanto num estoque de setor (1055, 2390, 1137) quanto nos 8 estoques do pedido, com as saídas de out/2025 a nov/2026:
  - **Do setor (4):** detergente enzimático (89% para a CME), fita crepe (99% CME), tubo de silicone (97% CME) e filtro dialisador (100% hemodiálise).
  - **Do pedido do almoxarifado e da farmácia (9):** ataduras crepe, de algodão e gessadas e malha tubular (78% a 86% para urgência e emergência) e kit de campos cirúrgicos (81% centro cirúrgico). O estoque 1055 guarda esses itens, mas quem consome é o restante do hospital.
  - **Decididos em 14/12 (5):** a capa para videocirurgia e os dois equipos de nutrição enteral entram no pedido do almoxarifado e da farmácia. O soro fisiológico 1.000 mL e a solução de bicarbonato para hemodiálise ficam com o pedido da hemodiálise.

  Resultado: dos 18 produtos, **12 ficam no pedido do almoxarifado e da farmácia** e **6 com os setores** (4 da CME e 2 da hemodiálise). Para produtos novos, vale a regra dos 80%, com confirmação do usuário.
- **Os pedidos dos setores continuam no Fiora, como registro.** A demanda enviada pelo setor entra como pedido do setor, com acompanhamento de OC e entrega (S5 e P7), mas sem sugestão calculada.
- **Os itens pontuais de escritório** são os esporádicos da seção 2: compra sob demanda, sem previsão.
- **O código atual conta o saldo de todos os locais.** `PurchaseRequestService.Generation.cs` marca como elegível todo lote importado do espelho, de qualquer estoque. Com o espelho completo, isso somaria R$ 165 mil de carrinhos, maletas e setores ao saldo de 172 produtos que também estão nos 8 estoques, e o pedido compraria de menos. O filtro pelos 8 estoques é a primeira correção de P3 (feito em 15/12/2026).

### 3b. Transferências em aberto somem do saldo

As anotações da rotina de 14/12 marcam um passo como **extremamente importante**: conferir as transferências em aberto na tela `M_RECEB_TRANSFERENCIA` do Soul MV antes de fechar o pedido.

Uma transferência enviada e ainda não recebida já saiu do estoque de origem, mas ainda não entrou no de destino. Por isso, ela não aparece no espelho (`R_CONF_LOTE`) nem na posição (`R_POS_EST`). Para o pedido, esse saldo existe: está a caminho de uma farmácia ou de um satélite e vai ser consumido como qualquer outro. Se o pedido ignorar a transferência, o saldo fica menor que o real e a sugestão compra a mais. Se o comprador somar a transferência por conta própria, sem registro, o cálculo do Fiora não confere com a planilha.

**Solução (resposta de 14/12): resolver no processo, não no cálculo.** Antes de gerar o espelho que vai alimentar o pedido, o responsável abre a tela de transferências, identifica as que estão em aberto e avisa o setor de destino para receber. Com as transferências recebidas, o espelho já mostra o saldo no lugar certo, e o Fiora não precisa de uma fonte de transferências nem de um ajuste no saldo.

O que o Fiora faz para apoiar esse passo (P1b):

1. **Passo obrigatório na criação do pedido:** "Transferências em aberto conferidas", com o responsável, a data e a hora. É o mesmo passo da rotina atual, agora registrado.
2. **Ordem das fontes:** o espelho usado no pedido deve ser importado **depois** dessa conferência. Se o espelho mais recente for anterior, a tela avisa e sugere reimportar.
3. **Exceção:** se uma transferência não puder ser recebida a tempo, o comprador registra produto, quantidade e destino como ponto de atenção do item. O ajuste fica visível na memória do cálculo, separado do saldo do espelho.

### 4. Não existe prazo de entrega medido

Nenhum relatório traz a data do pedido. O `R_RESUMO_ENTRADA` (09/2025 a 12/2026, 8.036 entradas, 1.138 produtos, 247 fornecedores) mostra o comportamento observado:

- intervalo entre entradas do mesmo produto: 11 dias no percentil 25, 19 na mediana e 32 no percentil 75;
- 43% dos pares produto × mês têm duas ou mais entradas, e 54% dos produtos têm dois ou mais fornecedores (compra fracionada);
- cada entrada cobre 28 dias de consumo na mediana, mas 174 dias no percentil 90;
- nos 514 produtos com três ou mais entradas em 2026, o maior preço pago supera o menor em 32% na mediana e em 179% no percentil 90.

O prazo e a sua variação são o segundo termo do estoque de segurança. Sem eles, a proteção continua definida por "dias de segurança" arbitrados.

### 5. O diário e o mensal divergem em 4% a 7% dos produtos por mês

Na mesma competência, o `R_CONS_ESTOQUE` coincide com a soma do diário em 88% a 97% dos produtos. Nas divergências, o mensal fica abaixo do diário em 537 casos, acima em 29, e falta no mensal em 99 casos.

**Causa provável (resposta de 14/12):** consolidação de estoque. Muitos produtos são inventariados com frequência, para corrigir erros de saldo ou de lançamento, como lote e validade incorretos. O mensal reflete essa consolidação, e o diário registra todo o consumo. O pedido continua usando o diário, e o mensal não deve substituí-lo. Uma consequência para S9: se algum ajuste de inventário aparecer no diário como saída, ele inflaria a demanda. Os dias com quantidade negativa (1.955 dias-produto de 2025 a 2026) são o primeiro lugar para verificar.

## Método proposto

As referências seguem a prática consolidada em gestão de estoques:

- Silver, Pyke e Thomas, *Inventory and Production Management in Supply Chains* (4ª ed., 2016): política de revisão periódica (R, S), nível de serviço e estoque de segurança.
- Syntetos, Boylan e Croston (2005), *On the categorization of demand patterns*: classificação dos padrões de demanda.
- Syntetos e Boylan (2005) e Teunter, Syntetos e Babai (2011): demanda intermitente.
- Hyndman e Koehler (2006): medidas de erro de previsão.
- Volland et al. (2017), *Material logistics in hospitals: a literature review* (Omega): logística hospitalar.
- Corpo de conhecimento da ASCM/APICS (CPIM).

### Política: revisão periódica até um nível-alvo

O pedido do Fiora já é periódico, com uma geração por etapa e um horizonte = intervalo entre revisões + prazo. Ele se ajusta ao modelo (R, S):

```
Alvo S        = demanda prevista em (R + L) + estoque de segurança
Necessidade   = S − (saldo utilizável + OCs em trânsito elegíveis)
Compra        = necessidade arredondada para cima em embalagens (com pedido mínimo)
```

R é o intervalo entre pedidos e L é o prazo até a disponibilidade para uso. **O pedido é quinzenal (resposta de 14/12): R = 15 dias**, que já é o valor padrão de `Coverage.Review`. O horizonte de cálculo passa a ser 15 dias + L, e não a cobertura manual de 30 dias que a etapa usa por padrão. Tudo isso já existe no `PurchaseCalculator`. A mudança proposta está em **como** se calcula o estoque de segurança e o saldo utilizável.

### Segmentação: três eixos, já disponíveis

| Eixo | Origem | Uso |
| --- | --- | --- |
| ABC por valor | S10 (`AbcXyzService`) | Quanto esforço de revisão cada item recebe |
| Criticidade XYZ | Definida pela Farmácia (S10) | Nível de serviço-alvo |
| Padrão de demanda (suave, errático, intermitente, irregular, esporádico) | **Novo**: classificação de Syntetos, Boylan e Croston sobre o diário | Como calcular a proteção |

O **nível de serviço** responde a uma pergunta simples: *em quantos pedidos, de cada 100, aceitamos que o item falte antes de o pedido seguinte chegar?* Com pedido quinzenal, são cerca de 26 ciclos por ano. Para um item:

| Nível de serviço | Faltas esperadas | Uma falta a cada |
| --- | --- | --- |
| 90% | 10 em 100 ciclos | cerca de 5 meses |
| 95% | 5 em 100 | cerca de 10 meses |
| 97% | 3 em 100 | cerca de 1 ano e 3 meses |
| 99% | 1 em 100 | cerca de 4 anos |

Quanto mais alto o nível, maior o estoque de segurança, e o custo cresce rápido perto de 100%. A regra atual do maior mês dá, sem querer, cerca de 67% na média, sem distinguir os itens (seção 2; medido por mês, não por quinzena). A proposta é escolher o nível pela importância do item: alto onde faltar é grave, baixo onde faltar é tolerável.

A tabela abaixo foi **aceita como ponto de partida em 14/12**. Os níveis devem ser revistos com o nível de serviço realizado (P8):

| | Z (alta criticidade) | Y | X | Sem criticidade |
| --- | --- | --- | --- | --- |
| A | 99% | 97% | 95% | 95% |
| B | 99% | 97% | 93% | 93% |
| C | 99% | 95% | 90% | 90% |

Itens Z mantêm alto nível em qualquer classe ABC. Em hospital, o custo de faltar um item crítico supera o custo de manter estoque.

### Estoque de segurança pela distribuição, não por dias fixos

- **Itens suaves e erráticos**: SS = z × σ, em que σ é o desvio do **erro de previsão** sobre o horizonte R + L, e não o desvio do consumo. O Fiora já calcula esses erros nos ensaios retrospectivos de cada janela (`SelectForecast`). Basta guardar a dispersão deles. O prazo L é o informado no pedido. Quando houver histórico de prazo realizado (P7), incluir a variação do prazo: σ² = (R+L)·σ_d² + d²·σ_L².
- **Itens intermitentes e irregulares**: o alvo S passa a ser o **quantil empírico** da demanda acumulada em R + L. Esse quantil sai de todos os blocos de R + L dias do histórico diário (reamostragem), no nível de serviço da matriz. Isso evita a hipótese de distribuição normal, que falha com muitos zeros. O ensaio mostrou que esse quantil é caro: +156% a +180% para cobrir 76% dos meses. Por isso, ele só deve ser usado com nível alto nos itens Z e A. Para os itens C sem criticidade, a matriz admite nível baixo, e o mínimo operacional pode substituir o quantil.
- **Itens esporádicos** (menos de 2 semanas com saída no ano): sem previsão estatística. Os críticos recebem um **mínimo fixo** aprovado pela Farmácia. Os demais são comprados sob demanda, com alerta de reativação (S1).
- **Mínimo operacional** (já existe) continua prevalecendo para os itens Z e de uso eventual mas obrigatório, como os antídotos. Para os itens de carrinhos e maletas, o mínimo do estoque central deve cobrir ao menos uma recomposição completa (ver P3b).
- A segurança em dias ou em percentual, da Fase 4, continua disponível como **substituição manual justificada** na etapa. Ela deixa de ser o padrão.
- **O "maior mês" continua visível.** A grade do pedido mostra o maior mês recente em vermelho, ao lado da sugestão, para o comprador comparar com o hábito atual. Quando a quantidade aprovada ficar acima da sugestão, a justificativa já exigida na Fase 4 registra o motivo. Isso permite medir depois, pelo painel de acurácia, se o ajuste manual evitou faltas.

### Saldo utilizável

```
Saldo utilizável = Σ lotes (R_CONF_LOTE) dos estoques 996, 997, 998, 999, 1059, 1103, 1765 e 1458
                 − lotes vencidos na referência
                 − parte que vence antes de ser consumida (projeção FEFO já existente)
```

A lista de estoques do pedido é a decisão de 14/12 e fica configurável. Carrinhos, maletas, kits e estoques de setor ficam fora.

Lotes sem validade ou com validade implausível entram, mas ficam marcados em Pontos de atenção e na Situação dos dados (S9).

### Medidas de acompanhamento

| Medida | Para que serve |
| --- | --- |
| WAPE e viés da previsão por padrão de demanda e por classe ABC | Verificar se o método continua melhor que a planilha. O viés deve ficar perto de zero |
| Nível de serviço realizado (ciclos sem ruptura ÷ ciclos) por célula da matriz | Calibrar o z. Depende do histórico diário de saldo (S11) |
| Cobertura em dias e giro por etapa | Mostrar o excesso que a planilha gerava |
| Perda por validade em R$ | Medir o ganho do saldo utilizável |
| Prazo real por fornecedor (média, desvio, pontualidade) | Alimentar o L e o σ_L |
| Proporção de pedidos emergenciais por causa | Medir a eficácia do planejamento. A linha de base começa em jan/2027 (Fase 1) |

## Plano de desenvolvimento

As etapas seguem a ordem de dependência. Cada uma termina com testes de regressão sobre fixtures sintéticas e com este documento atualizado.

| Etapa | Entrega | Depende de | Observações |
| --- | --- | --- | --- |
| **P1. Espelho completo** | O `R_CONF_LOTE` é o próprio espelho, que o Fiora já importa em PDF. Verificar se o importador grava os 57 estoques, o código do estoque e a validade de cada lote. Se faltar algo, ou se o PDF for frágil, aceitar também o CSV no mesmo importador, com a mesma gravação (`inventory_positions` e `stock_snapshots`) | — | Importação **diária** (confirmada em 14/12). Datas implausíveis vão para S9. A fotografia diária também destrava S11 (ruptura observada) |
| **P0. Escopo do pedido** | Campo **quem pede** por produto: almoxarifado e farmácia, ou o setor (Nutrição, CME, Hemodiálise). Sugestão inicial pelo estoque do setor em que o produto aparece (1137, 1055, 2390) e pelo tipo do item, com confirmação. Produtos dos setores saem da sugestão. Sai a etapa CME, e o mapeamento de `Sections.FromType` é revisto | Respostas da equipe | Muda o contrato do pedido: atualizar a Fase 4 e os testes. Os produtos compartilhados precisam de decisão um a um |
| **P1b. Conferência de transferências** | Passo obrigatório "Transferências em aberto conferidas" (responsável, data e hora) ao criar o pedido. Aviso quando o espelho do pedido é anterior à conferência. Registro de exceção por item | P1 | Ver [seção 3b](#3b-transferências-em-aberto-somem-do-saldo). Não depende de relatório novo |
| **P2. Estoques do pedido** | Lista configurável dos estoques cujo saldo conta no pedido, começando por 996, 997, 998, 999, 1059, 1103, 1765 e 1458. Os demais estoques do espelho ficam registrados, mas fora do saldo. Para P3b, o Fiora sugere quais dos demais são carrinhos, maletas e kits pelo agrupamento de produtos, e o usuário confirma. Um estoque novo no espelho fica pendente até a classificação. Reaproveitar `stock_export_rules`/locais se couber | P1 | Sem migration, se a estrutura existente comportar |
| **P3. Saldo utilizável no pedido** | A geração passa a marcar como elegíveis só os lotes dos estoques do pedido (hoje marca todos). `PurchaseCalculator` passa a descontar a parte que vence antes do uso, além dos lotes vencidos. A memória do cálculo mostra cada desconto | P1, P2 | A projeção FEFO já soma a perda à necessidade (revisão de 15/12) |
| **P3b. Carrinhos, maletas e kits** | Composição padrão de cada tipo, sugerida pelo núcleo do grupo e confirmada pela Farmácia. Lista de lotes que vencem nos próximos 90 dias, por carrinho ou maleta, para troca programada (parte de S12; hoje 79 lotes). No pedido, o mínimo do estoque central cobre a troca desses lotes e uma recomposição | P2 | 25 produtos só existem nesses estoques. Sem esta etapa, eles não aparecem no pedido até a reposição virar emergência |
| **P4. Padrão de demanda** | Classificação de Syntetos, Boylan e Croston no `AbcXyzService` (ou serviço vizinho), exibida em Análise de estoque e no pedido | — | Reutiliza a cobertura de importações do diário (dia importado sem registro = 0) |
| **P5. Nível de serviço e segurança estatística** | Matriz ABC × criticidade com níveis aprovados. SS por erro de previsão (suaves e erráticos), quantil empírico (intermitentes e irregulares) ou mínimo fixo (esporádicos). Segurança manual fica como substituição justificada, e o maior mês recente aparece na grade para comparação. Testes com séries sintéticas de cada padrão | P4 | **Condição para adotar:** simular o saldo dia a dia sobre o histórico real, num ambiente local, comparando a nova regra com a regra do maior mês: rupturas, estoque médio e valor comprado. O ensaio mês a mês desta fase não mede o efeito da sobra que passa de um mês para o outro. Mudança de regra: documentar o antes e o depois, como na Fase 4 |
| **P6. Importador `R_CONS_ESTOQUE`** | ~~Histórico mensal desde 01/2024 para sazonalidade (comparação ano a ano).~~ **Adiada (15/12/2026):** o perfil de consumo da unidade mudou no início de 2026, e o histórico anterior não serve para sazonalidade. A sazonalidade será analisada quando o Fiora tiver histórico próprio suficiente, a partir de 2026 | — | Sem desenvolvimento por ora. A diferença para o diário vem da consolidação de estoque. Não substitui o diário na previsão |
| **P7. OCs e prazo real** (feito em 15/12/2026) | Próximo passo da Fase 4: OC, fornecedor e previsão por item e conciliação das entregas com o `R_RESUMO_ENTRADA`. O prazo (L) é **informado no pedido**, a partir dos prazos que o setor de compras envia por e-mail dias antes do planejamento (resposta de 14/12). O Fiora compara o prazo informado com o realizado por fornecedor; o desvio passa a alimentar o σ_L do SS | Fase 4 (fluxo após aprovação) | Substitui o segundo uso da planilha: acompanhar a chegada dos pedidos. A solicitação no Soul MV continua manual, a partir das quantidades aprovadas. A tela de parâmetros da etapa (Fase 4) já aceita o prazo |
| **P8. Painel de acurácia** (feito em 15/12/2026) | WAPE e viés por padrão e por ABC, nível de serviço realizado, cobertura, giro e perda por validade. Comparação contínua com o método da planilha | P5, S11 | Aba em Análise de estoque, no padrão `PageTabList` |
| **P9. Posição mensal (`R_POS_EST`)** (feito em 15/12/2026) | Importar a posição consolidada que a gestora gera no início do mês. Ela serve para conferir o espelho do mesmo dia (diferença por produto e estoque) e para a hierarquia espécie → classe → subclasse, que sugere a etapa do pedido e reduz a aba **Sem etapa**. Os mínimos e máximos do 999 entram só como referência comparativa | — | Pode ser feito em paralelo |

**Ordem recomendada:** P0 primeiro, porque define o que entra no pedido. Depois, P1 → P1b → P2 → P3 → P3b dá o ganho mais imediato: deixar de comprar o que vai vencer e de contar como disponível o saldo dos carrinhos. P4 → P5 substitui a regra do maior mês por uma proteção diferenciada por item. P7 depende do fluxo pós-aprovação. P8 e P9 podem correr em paralelo. P6 está adiada.

## Andamento

| Data | Etapa | Situação |
| --- | --- | --- |
| 15/12/2026 | P0. Escopo do pedido | Feito: quatro etapas, pedidos dos setores fora da sugestão, sugestão pelo tipo do item e pelo estoque do setor (com confirmação), mover entre etapa e setor. Falta enviar aos setores os 6 produtos compartilhados que são deles, na aba **Quem pede**. Detalhes na [Fase 4](phase-04-pedido-de-compras.md#quem-pede-cada-produto-15122026) |
| 15/12/2026 | P1. Espelho completo | Feito: o importador aceita o CSV do R_CONF_LOTE e grava os produtos sem controle de lote. Ver [P1 em andamento](#p1-espelho-completo-15122026) |
| 15/12/2026 | P1b. Conferência de transferências | Feito: hora da conferência obrigatória ao criar o pedido, com responsável, e aviso quando o espelho é anterior. O registro de exceção por item usa a **Decisão** justificada que já existe |
| 15/12/2026 | P2. Estoques do pedido | Feito: cada estoque tem um papel no pedido, editável em Configurações → Estoques. Estoque sem papel fica pendente e fora do saldo, e o pedido avisa. Ver [P2](#p2-estoques-do-pedido-15122026) |
| 15/12/2026 | P4. Padrão de demanda | Feito: classificação semanal de Syntetos, Boylan e Croston, em Análise de estoque (Curva ABC e fila de criticidade) e na memória do pedido. Ver [P4 e P5](#p4-e-p5-padrão-de-demanda-e-nível-de-serviço-15122026) |
| 15/12/2026 | P5. Nível de serviço | Feito como opção da etapa, não como padrão: a simulação local não mostrou ganho com o mesmo estoque. Ver [P4 e P5](#p4-e-p5-padrão-de-demanda-e-nível-de-serviço-15122026) |
| 15/12/2026 | P3b. Carrinhos, maletas e kits | Feito: sugestão do papel pelo agrupamento de produtos, composição padrão sugerida pelo núcleo e confirmada, troca programada dos lotes que vencem em 90 dias e efeito no pedido. Ver [P3b](#p3b-carrinhos-maletas-e-kits-15122026) |
| 15/12/2026 | P3. Saldo utilizável | Feito: saldo só dos 8 estoques; a aba Lotes mostra por que cada lote entra ou não. A perda por validade já era somada à necessidade (ver [P3](#p3-saldo-utilizável-15122026)) |
| 15/12/2026 | P7. OCs e prazo real | Feito: registro da OC por item aprovado ou como compra emergencial com motivo, conciliação com as entradas de compra, situação de cada OC, prazo real por fornecedor e trânsito automático no pedido seguinte. Ver [P7](#p7-ocs-e-prazo-real-15122026) |
| 15/12/2026 | P9. Posição mensal | Feito: importação do R_POS_EST com a data informada, conferência com o espelho do mesmo dia, mínimos e máximos do CAF como referência e etapa sugerida pela espécie na aba Sem etapa. Ver [P9](#p9-posição-mensal-15122026) |
| 15/12/2026 | P8. Painel de acurácia | Feito: aba **Acurácia** em Análise de estoque, com WAPE e viés do Fiora contra a regra da planilha por padrão, ABC e etapa, cobertura e giro por etapa, perda por validade e disponibilidade nos dias com espelho. Ver [P8](#p8-painel-de-acurácia-15122026) |

### P1. Espelho completo (15/12/2026)

O R_CONF_LOTE recebido (927 produtos, 57 estoques, 3.641 linhas de lote) foi lido localmente, sem gravar em banco. Duas perdas apareceram no caminho do PDF:

- **Produtos sem controle de lote.** 318 linhas não têm lote nem validade. Nos 8 estoques do pedido, são 206 dos 814 produtos com saldo (25%). O importador descartava essas linhas e o pedido via esses produtos com saldo zero, o que levaria a comprar mais. Agora o saldo entra num lote próprio, `SEM LOTE`, com validade-sentinela 31/12/9999 (`Batch.Untracked` e `Batch.NoExpiry`), sem migration. As telas mostram "Sem validade", e a Situação dos dados não marca esse lote como validade implausível.
- **Lotes sem dígito.** 136 lotes (89 produtos) não têm dígito no número, e o parser do PDF os descarta para não confundir com texto da página.

O PDF localiza cada linha pela coluna de lote, por isso não consegue ler linhas sem lote. O importador passou a aceitar o **CSV** do mesmo relatório, que agora é o formato recomendado. O leitor confere o cabeçalho, junta a descrição quebrada entre páginas e recusa o arquivo se o estoque atual de algum produto não bater com a soma dos lotes (no arquivo real, os 927 batem). O mesmo lote em duas linhas, com validades diferentes (3 casos), passa a somar as quantidades e a ficar com a validade mais próxima, tanto no CSV quanto no PDF.

Fica para depois: as datas implausíveis (S9) e a fotografia diária para medir ruptura (S11).

### P2. Estoques do pedido (15/12/2026)

Cada estoque (`locations`) ganhou o campo opcional `PurchaseRole`, criado pela migration `ClassifyStocksForPurchasing`. A coluna é anulável e nenhum dado é preenchido: vazio quer dizer "use o padrão". O padrão fica no código (`PurchaseScope`):

| Papel | Efeito no pedido | Padrão |
| --- | --- | --- |
| Conta no pedido | O saldo entra no pedido | 996, 997, 998, 999, 1059, 1103, 1765 e 1458 |
| Setor: Nutrição, CME ou Hemodiálise | Fica fora do saldo. Produto com saldo só ali é sugerido para aquele setor | 1137, 1055 e 2390 |
| Carrinho, maleta ou kit | Fica fora do saldo. A composição e a troca por validade ficam para P3b | Nenhum |
| Outro estoque de setor | Fica fora do saldo, sem sugerir setor | Nenhum |
| Pendente | Fica fora do saldo até alguém classificar | Todos os demais |

- **Onde se edita.** Em Configurações → Estoques, quem edita operações escolhe o papel de cada estoque, com a quantidade de produtos com saldo e o filtro **Pendentes**. **Voltar ao padrão** apaga a escolha gravada.
- **Aviso no pedido.** Quando algum estoque pendente tem saldo, a revisão do pedido lista esses estoques (`OrderDto.pendingStocks`) e leva a Configurações → Estoques. O pedido não muda sozinho: depois de classificar, é preciso recalcular.
- **Sugestão de carrinho, maleta ou kit.** Feita na P3b (abaixo).

#### Configuração manual dos estoques (17/12/2026)

Decisão do usuário: "Retire os estoques pré definidos. Eles devem ser configurados manualmente na tela de configuração". A tabela acima vale só para ler a história.

- **Sem padrão no código.** `PurchaseScope` só lê o papel gravado. Estoque sem papel fica pendente e fora do saldo do pedido e do Início, inclusive 996 a 1458. A lista antiga ficou em `PurchaseScope.FormerPurchaseCodes` e serve apenas de sugestão ("Sim, entra no pedido") para estoque pendente.
- **Papéis que se gravam.** Sim (0), carrinho/maleta/kit (4) e outro estoque (5). Os setores 1, 2 e 3 continuam legíveis, mas a API recusa gravar: o setor agora é marcado por produto.
- **Nome.** Editável no painel do estoque. As telas que mostravam só o código (lotes da conferência, posição de estoque) mostram também o nome.
- **Produtos vinculados.** Os vínculos são os de `item_stock_links` (vínculo múltiplo) mais o estoque padrão. O painel busca em todos os produtos do catálogo e lista, sem vínculo, os que têm saldo no estoque e os que a aba Quem pede mandava para o setor dele.
- **Pedido pelo setor.** Coluna anulável `item_stock_links.SectorOrder` (migration `MarkSectorOrderedProducts`). Vale só em estoque incluído no pedido. Sem marcação gravada, herda a escolha antiga da aba Quem pede quando o estoque é o daquele setor no padrão antigo (Nutrição 1137, CME 1055 e a antiga etapa CME, Hemodiálise 2390): `StockLinks.SectorOrdersAsync`. Um produto pode ser do setor em mais de um estoque. O uso dessa marcação no pedido está logo abaixo.
- **Incerteza registrada.** Um estoque de setor com Sim passa a ter o saldo contado no pedido. Os produtos marcados como do setor saem do cálculo; os demais produtos daquele estoque são calculados pela equipe, como pediu o usuário ("nem todos os produtos dos estoques que fazem os pedidos são pedidos por eles").

#### Pedido dos setores pela configuração (17/12/2026)

Decisão do usuário: "O sistema deve considerar por padrão todos os produtos no pedido de compras, excluindo apenas aqueles que foram selecionados nas configurações do estoque". As regras automáticas que mandavam produtos ao setor pelo tipo do item ou pelo saldo pararam.

- **Destino de cada produto ao criar o pedido.** Se algum estoque com Sim marca o produto como **Pedido pelo setor**, ele vai para a seção −5 (`Sections.ByStock`, "Pedido pelo setor"), com os códigos desses estoques em `purchase_lines.Sectors` (migration `RecordSectorOrderStocks`, coluna anulável). Senão, vai para a etapa gravada em `PurchaseProduct.Section` ou, sem escolha, para a etapa do tipo do item; sem nenhuma das duas, fica em **Sem etapa**. Uma escolha antiga de setor (−2 a −4) só vale como marcação quando o produto está vinculado ao estoque daquele setor (herança descrita acima).
- **Aba Pedido dos setores.** Sempre visível na revisão. Lista só os produtos marcados, agrupados pelos estoques que os pedem, com busca, filtro por estoque e o atalho **Cadastrar produtos** para o painel do estoque em Configurações. O atalho leva `?voltar=` com o endereço do pedido (`/PedidoCompras?pedido={id}&aba=setores`): o caminho de navegação e o aviso no topo de Configurações mostram **Pedido de compras** e **Voltar ao pedido**. Produtos de pedidos antigos sem estoque gravado aparecem pelo nome do setor.
- **Mover.** Não se move produto para o setor dentro do pedido: a marcação fica só em Configurações. No diálogo **Conferir**, a aba **Etapa** troca a etapa (agora direto, sem passar pelo setor) e lembra onde marcar o pedido pelo setor. Em **Sem etapa**, o destino é só uma etapa, com a sugestão pela espécie da posição.
- **Mudanças depois da criação.** O pedido não muda sozinho. Enquanto estiver em revisão, compara cada produto com a configuração atual e lista as diferenças (`OrderDto.configChanges`). **Aplicar ao pedido** (`POST /api/compras/pedidos/{id}/configuracao`) leva os produtos marcados para o setor, devolve às etapas os desmarcados e calcula só esses, na etapa já gerada. Uma etapa que recebe ou perde produto volta a ficar aberta.
- **Transferências.** Produto vinculado a dois ou mais estoques não aparece em **Transferências pendentes** do Início: estar em vários estoques é intencional. O saldo de estoque com papel antigo de setor (1 a 3) continua sendo referência para as transferências.
- **Ficha do produto.** Em Regras, a etapa mostra "Pedido pelo setor" com os estoques, quando marcado.
- **Incerteza registrada.** Antes, produto de tipo Nutrição, Esterilização ou Hemodiálise ia sozinho para o setor. Agora vai para a etapa do tipo (ou Sem etapa) até alguém marcar no estoque. Na primeira criação depois do deploy, esses produtos podem voltar ao cálculo; a aba Pedido dos setores mostra o que já está marcado e o atalho leva ao cadastro.

#### O que foi digitado no pedido não se perde (17/12/2026)

Pedido do usuário: "A partir do momento que o usuário cria um pedido de compras e começa a digitar os dados, eles devem ser salvos assim que o usuário sair da tela."

- **Quantidades da grade.** Vão para o pedido (`POST /revisao` sem aprovar) 2 s depois da última digitação, ao sair da tela (voltar à lista, trocar de rota), ao esconder a aba do navegador e antes de qualquer outra ação do pedido. As gravações rodam numa fila por pedido, sempre com a versão mais recente; a gravação de saída usa `keepalive`. O rodapé mostra se há alteração pendente, se está salvando ou a hora da última gravação. Campo vazio é digitação em andamento e não é enviado.
- **Rascunho no navegador.** Enquanto não chegam ao servidor, as quantidades ficam em `localStorage`, por usuário e pedido (`src/lib/drafts.ts`, 30 dias). Se a gravação falha (versão mudou, conexão), o rodapé avisa que ficaram guardadas neste navegador e **Tentar de novo** recarrega o pedido sem perder o que foi digitado. Ao voltar ao pedido, o rascunho é conferido contra o pedido: some o que já foi gravado e o que não vale mais (produto sem sugestão, pedido aprovado).
- **Formulários que confirmam alguma coisa** ficam só em rascunho até o usuário confirmar, porque confirmar recalcula ou registra autor: novo pedido (com o id que torna a criação idempotente), parâmetros da etapa, conferência (fator, mínimo, OCs e marcações) e decisão do diálogo Conferir. O formulário volta com o aviso **Rascunho recuperado** e **Descartar rascunho**; o diálogo abre direto na aba que ficou em rascunho.
- **Limite.** O rascunho fica no navegador onde foi digitado. Outro computador vê só o que já chegou ao pedido.

#### Acompanhamento da chegada (17/12/2026)

Pedido do usuário: "Adicionar Aba de acompanhamento. Ela deve possuir informações referentes à chegada de produtos. Como está tela será utilizada por gestores, deve ficar bem apresentada, com a mesma pegada da tela Ficha do Produto."

A aba **Acompanhamento** fica em Pedidos de compras, depois de Ordens de compra (link direto: `/PedidoCompras?aba=acompanhamento`, com `&acompanhar={id}` para um pedido). Um pedido aprovado abre a aba pelo botão **Acompanhar a chegada**. Cálculo em `ArrivalTracking` (`GET /api/compras/acompanhamento`).

- **Escopo.** Pedidos aprovados com referência nos últimos 12 meses; sem escolha, abre o mais recente. Entram os itens com quantidade aprovada acima de zero.
- **Três quantidades por item.** Aprovado no pedido; **nas OCs**, a soma das OCs não canceladas registradas para o pedido e o produto; **recebido**, a soma dos produtos que as NFs registraram (card da nota → Registro de Produtos) com o número de uma dessas OCs. A ligação é pelo número e pelo produto, que juntos identificam uma OC no Fiora.
- **Situação.** Sem OC (nenhuma OC registrada para o pedido e o produto); Recebido (recebido ≥ quantidade nas OCs); Atrasado (alguma OC com saldo a receber e entrega prometida vencida, com os dias da mais atrasada); Chegada parcial; A caminho. A tabela abre com os atrasados primeiro.
- **Números do topo.** Chegada completa (itens recebidos sobre itens aprovados), atrasados, a caminho, sem OC, valor recebido e última chegada. Os quatro primeiros são atalhos que filtram a tabela. O valor usa o preço gravado no pedido; o recebido conta até a quantidade aprovada, e item sem preço deixa o valor parcial.
- **Blocos.** Andamento por etapa (escala de 0 a 100%; escolher a etapa filtra a tabela), chegadas recentes (12), itens do pedido com busca, filtro e exportação para Excel e PDF, chegadas sem OC ligada e OCs por fornecedor.
- **Chegadas sem OC ligada.** Produto do pedido registrado em NF a partir da referência, sem OC ou com um número que não é OC registrada do produto. Não entra no recebido de nenhum pedido: a tela aponta a nota para corrigir o registro.
- **Incerteza documentada.** A aba Ordens de compra continua mostrando o recebido pela conciliação com as entradas importadas do Soul MV (R_RESUMO_ENTRADA), e o trânsito do próximo pedido segue essa conciliação. O Acompanhamento usa só o Registro de Produtos das NFs. As duas contagens podem divergir enquanto as notas não forem registradas. O significado do recebido das OCs não foi alterado.

### P8. Painel de acurácia (15/12/2026)

A aba **Acurácia** fica em Análise de estoque (link direto: `/StockAnalysis?aba=acuracia`).

- **Erro da previsão.** O consumo diário é reprocessado a partir de janeiro de 2026, piso da análise porque o perfil de consumo mudou. São até 12 pontos, a cada 15 dias, terminando 30 dias antes do último dia importado. Em cada ponto, as duas regras usam só o consumo conhecido até ali:
  - **Fiora:** janela de 30, 60 ou 90 dias escolhida pelo menor erro absoluto médio dos ensaios anteriores, com 1 dia de defasagem, como no pedido.
  - **Planilha:** maior mês entre os 3 meses completos anteriores ao mês do ponto.

  Cada previsão é comparada com o consumo dos 30 dias seguintes. Para ter base comum, só entram os pontos em que as duas regras têm previsão. Os erros são ponderados pelo último preço importado: WAPE = Σ|erro| ÷ Σ realizado e viés = Σ erro ÷ Σ realizado, em R$. Produtos sem preço ficam fora e são contados. A tabela agrupa por padrão de demanda (P4), classe ABC e etapa, e mostra em quantos produtos o Fiora erra menos.
- **Cobertura e giro por etapa.** Saldo atual nos estoques que contam no pedido (P2) contra o consumo diário médio dos últimos 90 dias, em R$. Cobertura em dias e giro anualizado (consumo de um ano ÷ saldo).
- **Perda por validade.** Para os últimos 6 meses, os lotes dos estoques do pedido que ainda tinham saldo no espelho do dia da validade em diante, valorados pelo último preço. Depende do histórico diário do espelho, que começou com a P1.
- **Disponibilidade.** Dos produtos com consumo nos últimos 90 dias, a parte dos produto-dia com saldo nos estoques do pedido, nos dias com espelho, no total e por classe ABC. É uma aproximação do nível de serviço realizado. A medida por ciclo de pedido (S11) e a calibração do z da matriz ficam para quando houver ciclos suficientes no Fiora.
- **Limites.** A comparação mede a previsão do consumo, não o pedido inteiro, que inclui segurança, saldo e trânsito. O último preço valoriza todo o período. Os números da tela vêm do banco da operação: nenhum resultado real foi publicado aqui.

### P9. Posição mensal (15/12/2026)

A aba **Posição mensal** fica em Atualização de dados (link direto: `/DataUpdates?aba=Posicao`).

- **Importação.** O R_POS_EST em CSV, como sai do Soul MV. O relatório não traz a data, então ela é informada no envio e não pode estar no futuro. Uma nova importação da mesma data substitui a anterior; datas diferentes ficam guardadas. O leitor exige o cabeçalho de colunas, a hierarquia espécie → classe → subclasse antes dos produtos e números no formato brasileiro. Ele recusa produto repetido no mesmo estoque e confere o total de cada espécie e o total geral com a soma das linhas (tolerância de R$ 0,01). O código fica como texto e casa com o cadastro pelo valor exato: 0042 e 42 são produtos diferentes. Códigos fora do cadastro são gravados e contados, sem criar produto.
- **Conferência com o espelho.** Cada produto e estoque da posição é comparado com o espelho (R_CONF_LOTE) importado no mesmo dia, somando os lotes, apenas nos estoques que a posição traz. Aparecem as diferenças, os produtos com saldo no espelho que não estão na posição e o contrário. Sem espelho do dia, a tela avisa e não compara.
- **Etapa pela espécie.** Na aba **Sem etapa** do pedido, um produto sem setor sugerido pelo saldo recebe a etapa da espécie, para confirmação: Medicamentos → Medicamentos; Material hospitalar, equipamento de enfermagem de consumo e Cirurgias → Materiais; Higiene e limpeza → Higienização; Impressos e material de expediente → Escritório; Nutrição, dietas e gêneros alimentícios → Nutrição. A subclasse Hemodiálise vai para o setor de Hemodiálise. Bens permanentes, produto químico, rouparia e as demais espécies ficam sem sugestão. Vale a posição mais recente que traz o produto.
- **Mínimos e máximos do CAF.** Os parâmetros do estoque 999 aparecem na tela e na memória do cálculo de cada produto, só como referência. A memória também mostra espécie, classe e subclasse. Esses dados são lidos ao abrir a memória e não alteram o cálculo nem o registro da geração.
- **Incerteza registrada.** "Cirurgias" tem quase só OPME de ortopedia na posição de 23/11. A sugestão segue o tipo "implantes ortopédicos e fixação", que já ia para Materiais. Confirmar com a equipe se esses itens entram no pedido ou são comprados por cirurgia.

### P7. OCs e prazo real (15/12/2026)

A aba **Ordens de compra** fica em Pedidos de compras, ao lado de Em revisão e Aprovados (link direto: `/PedidoCompras?aba=ocs`).

- **Registro.** Cada OC emitida no Soul MV é informada por produto: número, fornecedor, quantidade, emissão e entrega prometida. Ela vem de um item aprovado nos últimos 60 dias (lista **Aprovados sem OC**) ou é uma **compra emergencial**, com motivo da lista fechada: ruptura ou risco imediato, consumo acima do previsto, atraso de fornecedor, fechamento contábil, precaução logística, item novo ou não padronizado e outro motivo (este exige observação). O produto é localizado pelo código exato, com os zeros à esquerda. O mesmo número não se repete no mesmo produto. A OC pode ser cancelada e continua visível como cancelada.
- **Conciliação.** As entradas de compra importadas (tipo de documento 1 do R_RESUMO_ENTRADA) baixam a OC mais antiga do mesmo produto e fornecedor emitida até a data da entrada, em ordem de data. Entregas parciais se somam, e a sobra de uma nota passa para a OC seguinte. O fornecedor é comparado sem acentos, pontuação e termos societários (LTDA, ME, EPP, EIRELI, S.A., "comércio de"…), e um nome que começa pelo outro também conta como o mesmo. Situações: aberta, entrega parcial, atrasada (passou da promessa sem completar) e entregue.
- **Prazo real.** Para cada fornecedor: OCs entregues, prazo médio (emissão até a entrada que completou), prazo prometido médio, desvio, percentual no prazo e OCs em aberto ou atrasadas, nos últimos 12 meses.
- **Efeito no pedido.** Na geração, as OCs abertas do produto entram como trânsito na conferência (substituindo a digitação com o mesmo número), e a memória do cálculo avisa quais OCs foram usadas. OC atrasada fica fora do trânsito, porque a promessa venceu, e gera o alerta de OC pendente sem previsão futura. Com três OCs entregues ou mais do último fornecedor do produto, o desvio do prazo entra na proteção pelo nível de serviço: σ = √(erro² + (consumo diário × σ_L)²).
- **Limites.** A emissão no Soul MV continua manual, e o Fiora não lê as OCs do MV: o número é digitado. Entradas sem OC registrada não alteram nada. A disponibilidade nos dias com espelho está no P8; o nível de serviço por ciclo (S11) depende de ciclos de pedido no Fiora.

### P4 e P5. Padrão de demanda e nível de serviço (15/12/2026)

**P4.** `DemandPattern` soma o diário em semanas completas e usa as últimas 52. Dia coberto por importação sem registro do item vale zero; semana com algum dia sem importação fica de fora. Cortes de Syntetos, Boylan e Croston: ADI 1,32 e CV² 0,49 (desvio populacional das semanas com saída). Menos de 2 semanas com saída é **esporádico**; menos de 8 semanas completas fica **sem base**. O padrão aparece:

- em Análise de estoque, na coluna **Regularidade e padrão** da Curva ABC e da fila de criticidade (`AbcXyzItem.pattern`, até o fim do período escolhido);
- na memória de cada produto do pedido, com ADI, CV² e semanas com saída.

**P5.** `ServiceLevel` calcula a proteção de cada produto, sempre, e a memória a mostra:

| Padrão | Método |
| --- | --- |
| Suave e errático | SS = z × erro quadrático médio dos ensaios retrospectivos da janela escolhida (pelo menos 4). Sem ensaios suficientes, usa o quantil |
| Intermitente e irregular | Quantil empírico das somas de todos os blocos de 30 dias do último ano (pelo menos 30 blocos), menos a demanda prevista |
| Esporádico | Sem previsão. Para item crítico, vale o mínimo operacional |
| Sem base | Usa a segurança manual da etapa, com aviso |

O nível vem da matriz aceita em 14/12 (Z 99%; Y 97% ou 95% na classe C; sem criticidade e X: A 95%, B 93%, C 90%). O z sai da inversa da normal. O mínimo operacional e a recomposição de carrinhos continuam valendo como piso.

Em **Parâmetros da etapa**, a opção **Proteção** escolhe entre **Segurança manual** (o padrão de sempre) e **Nível de serviço do item**. Com o nível de serviço, a segurança manual vale só para o produto sem histórico. A grade marca o **maior mês** dos 3 anteriores, para comparar com o hábito da planilha.

**Simulação (condição de adoção).** O saldo foi simulado dia a dia, localmente, sobre o diário real de 06/2025 a 10/2026: 1.145 produtos com preço, revisão a cada 15 dias de 05/01 a 31/10/2026, horizonte de 30 dias, chegada após o prazo e estoque inicial igual ao alvo de cada regra. Os dados não foram gravados nem publicados. A criticidade não estava nos arquivos, então todos ficaram na coluna "sem criticidade" (90% a 95%).

| Regra (prazo de 7 dias) | Ciclos sem falta | Valor atendido | Estoque médio |
| --- | --- | --- | --- |
| Maior mês dos últimos 3 (planilha) | 83,7% | 87,0% | base |
| Fiora sem segurança | 72,6% | 83,5% | −22% |
| Nível de serviço da matriz | 88,9% | 90,4% | +25% |
| Nível de serviço com 10 pontos a menos | 85,0% | 88,2% | +4% |
| Nível de serviço com 20 pontos a menos | 81,7% | 86,8% | −7% |

Com prazo de 15 dias, o resultado se repete: 84,2% contra 88,8% dos ciclos sem falta, com 18% a mais de estoque.

Leituras:

- A regra nova falta menos em todos os padrões, mas compra a proteção com estoque. **Com o mesmo estoque, as duas atendem quase igual.** A vantagem dela está em decidir **onde** proteger (ABC, criticidade e padrão), e não em proteger mais barato.
- Os esporádicos (403 produtos) faltam em mais da metade dos ciclos com qualquer regra. Previsão não resolve: só o mínimo fixo dos críticos.
- O ganho real depende da criticidade Z, que a simulação não tinha. Com os itens Z a 99%, a proteção se concentra onde faltar é grave.

**Decisão:** o padrão continua sendo a segurança manual. O nível de serviço fica disponível por etapa, e a memória mostra as duas proteções lado a lado. Adotar como padrão depende de duas coisas: a Farmácia classificar a criticidade dos itens A e B, e a equipe aceitar a troca entre estoque e faltas mostrada acima. Mudar o padrão é trocar `ServiceLevel` para verdadeiro na criação do pedido (`PurchaseWorkflow`).

### P3b. Carrinhos, maletas e kits (15/12/2026)

- **Sugestão do papel.** Em Configurações → Estoques, um estoque pendente que guarda quase os mesmos produtos que outro pendente ou já classificado como carrinho (Jaccard ≥ 0,6, `KitGrouping`) recebe a sugestão "carrinho, maleta ou kit", com os estoques parecidos e o botão **Aceitar sugestão**. Estoques do pedido e de setor ficam fora da comparação. Nada muda sem a confirmação.
- **Composição padrão.** Em Análise de estoque → **Carrinhos e maletas**, os estoques classificados como carrinho e ainda sem tipo formam grupos pelo mesmo critério. Cada grupo traz o núcleo: os produtos presentes em todos os estoques, com a quantidade mais frequente (no empate, a maior). Quem edita operações confirma o tipo com nome, estoques e quantidades, e pode desmarcar produtos. A migration `ConfirmKitCompositions` cria `kit_types` e `kit_components` e a coluna anulável `KitTypeId` em `locations`, sem preencher dados.
- **Troca programada.** A mesma aba lista os lotes desses estoques que vencem nos próximos 90 dias, inclusive os já vencidos, por estoque. O lote `SEM LOTE` fica de fora.
- **Efeito no pedido.** Para cada produto, a geração soma:
  - a **troca**: lotes dos estoques de carrinho com validade até o fim do horizonte do pedido. Ela soma à necessidade, porque sai do estoque central no período;
  - a **recomposição**: a quantidade do produto em cada tipo confirmado com algum estoque ativo. Ela é o mínimo do estoque central e vale o maior entre ela, a reserva de segurança e o mínimo operacional.

  Alvo = demanda + troca + máx(reserva, mínimo operacional, recomposição). A memória do item mostra os dois valores e os tipos, e a aba Lotes marca os lotes em troca. Os 25 produtos que só existem nesses estoques passam a aparecer no pedido quando o saldo central não cobre a troca e a recomposição.
- **Incerteza.** "Uma recomposição" foi lida como um carrinho completo de cada tipo, não um de cada estoque. Se a Farmácia preferir outra regra (por exemplo, dois carrinhos de parada), basta mudar a soma em `PurchaseRequestService.Generation`.

### P3. Saldo utilizável (15/12/2026)

A revisão do código corrigiu a premissa desta etapa: `PurchaseCalculator` já somava à necessidade líquida a quantidade que vence antes do uso (projeção FEFO), além de excluir os lotes vencidos. O teste `UsesComparableWindowsFefoRemainingReceiptsAndOneSafetyAllowance` cobre o caso (108 − 14 − 8 + 10 = 96). Faltava a memória mostrar os descontos: a aba Lotes mostra, por lote, se ele está no saldo, se está vencido ou se fica de fora por estar em outro estoque. A aba Cálculo explica a perda por validade.

### Sugestão pelo estoque do setor (15/12/2026)

No espelho recebido, 48 produtos têm saldo só em estoques de setor e nenhum nos 8 estoques do pedido: 23 da CME, 13 da Hemodiálise e 12 da Nutrição. Desses, 30 aparecem no consumo diário, que não informa o estoque. Por isso não dá para separar o que é nosso do que é do setor. Tirar esses produtos da sugestão sem confirmação faria um produto nosso, zerado nos 8 estoques, sumir do pedido justamente na falta. Por isso:

- se o tipo do item já indica o mesmo setor, o produto vai direto para o setor;
- caso contrário, ele fica em **Sem etapa** com a sugestão ("Saldo só no estoque do setor CME"), e o setor sugerido aparece primeiro na lista. A escolha fica gravada no produto;
- produto com saldo nos 8 estoques segue a regra do tipo, mesmo que também esteja num estoque de setor.

## Respostas de 14/12/2026

| Pergunta | Resposta | Consequência |
| --- | --- | --- |
| Papel dos 49 estoques adicionais | Carrinhos de parada, maletas de cirurgia e maletas de ambulatório, sempre abastecidos. Esses estoques e os de setor (hemodiálise, CME, farmácia do centro cirúrgico) podem ser identificados pelos produtos que guardam, desconsiderando o almoxarifado e o CAF | Feita a identificação: 41 de composição fixa, fora do saldo, e 8 de setor, dentro do saldo ([Papel dos estoques](#papel-dos-estoques)). Validade e recomposição dos fixos em P3b |
| Como as planilhas decidem | Média aritmética simples, que conta os meses sem consumo, e consumo de cada mês, por produto. O comprador define a quantidade a partir da média, geralmente considerando o maior mês dos últimos 3. Depois, usa a planilha para acompanhar as chegadas e para solicitar no Soul MV | Comparação refeita com o maior mês dos últimos 3 (seção 2). O acompanhamento das chegadas entra em P7 |
| Diferença entre `R_CONS_ESTOQUE` e `R_CONS_DIARIO` | O usuário vai averiguar | P6 aguarda. O pedido não depende disso |
| `R_CONF_LOTE` diário | Pode ser emitido todos os dias | P1 com importação diária. A fotografia por data também alimenta S11 |

## Rotina atual (anotações de 14/12/2026)

As anotações descrevem o pedido feito hoje, quinzena a quinzena. Cada passo e onde ele fica no Fiora:

| Passo atual | No Fiora |
| --- | --- |
| Copiar a planilha CMM (modelo do pedido) e renomear para o mês e a quinzena | **Novo pedido** (Fase 4): nome e data de referência |
| Liberar a célula C18 e filtrar todos os itens | Não se aplica: a grade do pedido já mostra todos os itens da etapa |
| Copiar os itens não cadastrados para a tabela de dados do IMPORTRANGE | O importador do diário já aceita item novo. Item novo sem etapa aparece na aba **Sem etapa** |
| **Conferir as transferências em aberto (`M_RECEB_TRANSFERENCIA`)** e avisar o setor para receber | **P1b**: passo registrado antes da importação do espelho |
| Gerar o `R_POS_EST` dos estoques 996, 997, 998, 999, 1059, 1103, 1765 e 1458 | Espelho diário (P1) com o papel dos estoques (P2) |
| Gerar o `R_CONS_ESTOQUE` e executar o script de atualização do consumo | Diário importado (já existe). O `R_CONS_ESTOQUE` fica para conferência (P6) |
| Preencher o checklist pelo fluxo de entrega recebido por e-mail | P7 (OCs, previsão e entregas) |
| Atualizar os dados | Situação dos dados (S9), com o checklist de fontes do dia |

A planilha se chama **CMM** (consumo médio mensal) e usa o `R_CONS_ESTOQUE`. Isso sugere uma hipótese para a divergência da seção 5: se o `R_CONS_ESTOQUE` é gerado com uma seleção de estoques, ele não inclui as saídas registradas nos outros estoques, que o diário institucional inclui. Isso explicaria por que o mensal fica abaixo do diário em quase todos os casos divergentes. A hipótese não foi verificada.

## Respostas de 14/12/2026 (segunda rodada)

| Pergunta | Resposta | Consequência |
| --- | --- | --- |
| Papéis inferidos | CME, hemodiálise, SESMT, manutenção e engenharia clínica fazem os próprios pedidos (corrigido na terceira rodada: só Nutrição, CME e Hemodiálise). Os escritórios pedem pontualmente. O pedido do almoxarifado e da farmácia cobre medicamentos, materiais médico-hospitalares, higienização e escritório | [Escopo do pedido](#escopo-do-pedido) e P0 |
| Diferença entre o diário e o mensal | O usuário vai averiguar | P6 continua aguardando |
| `R_CONF_LOTE` e espelho PDF | O `R_CONF_LOTE` é o próprio espelho. O `R_POS_EST` é a posição consolidada que a gestora gera no início de cada mês | P1 vira verificação do importador existente. P9 importa a posição mensal para conferência |
| Matriz de nível de serviço | Não ficou clara | Reescrita com exemplos em [Segmentação](#segmentação-três-eixos-já-disponíveis). A pergunta continua aberta |
| Intervalo entre pedidos | Quinzenal | R = 15 dias. Horizonte = 15 + L |
| Transferências em aberto | Conferir a tela de transferências antes de gerar o espelho e avisar o setor responsável para receber | O espelho já sai com o saldo no lugar certo. P1b vira um passo registrado no pedido, sem relatório novo |

## Respostas de 14/12/2026 (terceira rodada)

| Pergunta | Resposta | Consequência |
| --- | --- | --- |
| Setores com pedido próprio | Somente Nutrição (1137), CME (1055) e Hemodiálise (2390) | Produtos desses setores saem da sugestão. Sai a etapa CME (P0) |
| Estoques considerados no pedido | 996, 997, 998, 999, 1059, 1103, 1765 e 1458 | O saldo vem só desses estoques. O código atual soma todos os locais e precisa do filtro (P2, P3) |

## Respostas de 14/12/2026 (quarta rodada)

| Pergunta | Resposta | Consequência |
| --- | --- | --- |
| Produtos compartilhados | Não ficou claro quais eram | Lista e critério por destino das saídas em [Escopo do pedido](#escopo-do-pedido). Restam 5 produtos a decidir |
| Tabela de nível de serviço | Não foi encontrada | Ela fica em [Segmentação](#segmentação-três-eixos-já-disponíveis). A pergunta continua aberta |
| Prazo (L) | Definido no momento do pedido, pelos prazos que o setor de compras envia por e-mail dias antes | L informado na etapa do pedido (já existe). P7 compara com o realizado |
| Diferença entre o diário e o mensal | Provavelmente a consolidação de estoque: inventários frequentes para corrigir saldo, lote e validade. O diário abrange todo o consumo | O diário segue como base. P6 perde prioridade |

## Respostas de 14/12/2026 (quinta rodada)

| Pergunta | Resposta | Consequência |
| --- | --- | --- |
| Cinco produtos sem dono claro | Capa para videocirurgia e equipos de nutrição enteral entram no pedido. Soro 1.000 mL e bicarbonato para hemodiálise ficam com a hemodiálise | 12 produtos no pedido, 6 com os setores ([Escopo do pedido](#escopo-do-pedido)) |
| Tabela de nível de serviço | Pode ser considerada | Matriz aceita como ponto de partida para P5 |

## Resposta de 15/12/2026

| Pergunta | Resposta | Consequência |
| --- | --- | --- |
| Sazonalidade pelo histórico mensal desde 2024 | Não se aplica: o perfil de consumo da unidade mudou no início de 2026. A sazonalidade será analisada quando o sistema estiver operando há mais tempo | P6 adiada. A previsão continua sem componente sazonal, com as janelas de 30, 60 e 90 dias do diário |

## Dúvidas para a equipe

Não há dúvidas abertas que bloqueiem o início. As decisões de 13 e 14/12 cobrem P0 a P5. As próximas perguntas devem surgir na simulação de P5 e na verificação do importador do espelho (P1).

## Limites desta análise

- O ensaio usou o preço médio de 2026 do `R_CONS_ESTOQUE` como peso, e não o preço de cada mês.
- A classificação de padrão usou semanas de jan a out/2026, sem histórico de saldo. Rupturas passadas aparecem como "sem demanda" (S11 resolve com o histórico diário de saldo).
- O cálculo de vencimento antes do consumo usou uma taxa simples de 90 dias por produto e o custo médio da posição. É uma ordem de grandeza, não uma provisão contábil.
- A regra da planilha foi aproximada pelo maior consumo dos últimos 3 meses, como informado. A decisão real do comprador pode ficar entre a média e o maior mês, ou incluir outros fatores.
- O papel dos estoques foi inferido pelos produtos que guardam na posição de 14/12. Um estoque vazio nesse dia não aparece.
- "Cobre o mês" considera só os meses com consumo e não leva em conta a sobra do mês anterior. Ele compara as regras entre si, mas não é o nível de serviço real.
