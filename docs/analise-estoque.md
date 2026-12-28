# Análise de estoque

Tela `/StockAnalysis`. A aba fica no endereço (`?aba=`) e a ordem é: **Críticos** (abre primeiro), **Atenção**, **Curva ABC**, **Criticidade XYZ**, **Vencimentos**, **Carrinhos e maletas**, **Acurácia** e **Transferências**. As abas Consumo e Cobertura por local saíram: o consumo de cada produto está na [Ficha](ficha-produto.md), e a cobertura, com filtro por estoque e local, em [Itens em estoque](itens-em-estoque.md).

O [filtro geral por tipo e espécie](itens-em-estoque.md#filtro-geral-por-tipo-e-espécie) vale para todas as abas com lista de produtos e para os arquivos exportados. Em Vencimentos e Acurácia, que não listam produtos, ele fica desligado.

## Críticos

A regra é a do [dashboard de BI](dashboard-bi.md#produtos-com-estoque-crítico), e os dados vêm de `GET /api/inicio/painel`. A tela tem três visões:

- **Na lista**: uso recorrente com menos de 15 dias de estoque, e o esporádico que não pode faltar zerado ou abaixo do mínimo. O Excel e o PDF saem com os filtros da tela e sem os retirados.
- **Sob demanda**: uso esporádico com menos de 15 dias de estoque. Não conta como crítico e não tem data para acabar. Os que estão sem criticidade definida vêm primeiro, para a Farmácia conferir. Se um deles não pode faltar, defina a criticidade Z ou um mínimo no cadastro.
- **Retirados**: o que alguém tirou da lista e quando volta.

A coluna **Quando acaba** conta só o estoque de hoje. SC não aparece nem entra na conta, porque nem toda solicitação recente está no Fiora (decisão de 23/12/2026). Quem sabe que o pedido já foi feito usa **Retirar da lista**.

**Retirar da lista** vale para todos os usuários, na Análise e na Visão geral, com motivo opcional. O produto volta sozinho em 15 dias, se continuar crítico, ou antes, em **Retirados → Devolver à lista**. A retirada:

- fica em `critical_dismissals`, com quem retirou e quem devolveu; nada é apagado;
- tira o produto da lista, do Excel, do PDF e das contagens de críticos do painel;
- não esconde o produto em Atenção, em Itens em estoque nem na Ficha.

### PDF

O PDF de **Na lista** e o de **Sob demanda** (`criticalReport.ts`) têm duas partes, sem a coluna Tipo, que só vai no Excel:

- **MEDICAMENTOS**: produtos com tipo medicamento ou soro;
- **MATERIAIS**: todos os outros, inclusive os sem tipo.

O tipo é o de **Configurações → Produtos** ([regra](reposicao.md#tipos-de-produto)), no campo `kind` de cada linha do painel. Na família, vale o do produto com a melhor fonte e, no empate, o do mestre (`ProductTypeService.FamilyKindsAsync`). Dentro de cada parte vale a ordem da tela, e a parte sem produtos não aparece. Abaixo do título vai **Gerado por**, com o nome da conta de quem exportou. O Excel não mudou: uma tabela só, com a Categoria.

O produto da lista que já chegou em NF, mas ainda sem entrada no sistema, leva a marca **Já chegou, sem entrada no sistema** com o número da nota e aparece de novo no fim da sua parte, com fornecedor, quantidade e data de recebimento (`GET /api/estoque/criticos/sem-entrada`, lido só ao gerar o PDF). As condições são três:

- a NF está na lista do [Acompanhamento de Notas Fiscais](acompanhamento.md), sem baixa;
- o checklist do cartão no Trello tem desmarcado um item que cita a **entrada** (`InvoiceRules.AwaitsEntry`), na última sincronização;
- o produto, ou outro da mesma família, está no **Registro de Produtos** da nota.

É só informação: o estoque impresso é o do espelho, e nenhum cálculo soma o que chegou. Nenhuma outra tela de estoque usa esses registros assim. Quem não consulta Notas fiscais recebe o PDF sem essa parte, com o aviso. Se a leitura das notas falhar, o PDF não é gerado, para não esconder o que já chegou.

## Atenção

`GET /api/estoque/atencao` devolve um produto por família com todas as ocorrências dele (`StockAttentionService`).

| Ocorrência | Quando aparece |
| --- | --- |
| Crítico sem SC | Produto crítico, pela mesma regra da aba Críticos, e nenhuma SC aberta |
| Acaba antes da entrega | O estoque de hoje acaba antes da próxima entrega prevista de uma SC aberta, ou a única entrega prevista já venceu |
| SC sem prazo | O estoque acaba em até 180 dias e nenhuma SC aberta do produto tem data prevista |
| Aumento de preço | A última compra ficou acima da média corrigida pelo IPCA, além do limite |
| Estoque alto | Cobertura acima do limite, ou saldo sem nenhum consumo em 180 dias |

- **SC aberta**: emitida nos últimos 3 meses, não encerrada e com saldo a receber no item (`OpenSolicitations`).
- **Quando o estoque acaba**: projeção diária de 180 dias só com os lotes de hoje, sem contar o que vai chegar (vai além dos 3 meses de Podem faltar porque a entrega pode estar marcada para mais tarde). A pergunta é se o estoque dura até a entrega. Uso esporádico não tem data, a não ser que o produto não possa faltar e esteja zerado.
- **Limites**: 180 dias e 10%, em `stock_alert_settings`. Mudam em **Configurações → Alertas** e valem para todos.

### Aumento real de preço

1. A compra atual é a entrada com nota mais recente da família, desde que tenha menos de 12 meses.
2. A comparação usa as compras dos 12 meses antes dela, sem a do mesmo dia.
3. Cada preço antigo é corrigido pelo IPCA acumulado nos meses seguintes ao da compra, até o mês da compra atual.
4. A média é ponderada pela quantidade. Aumento real = preço atual ÷ média corrigida − 1.

Nota em outra unidade fica de fora, como na Ficha; em produto de mL, a embalagem com volume conhecido entra convertida. A tela mostra também a compra anterior, com o preço da nota e o corrigido.

O IPCA vem da série 433 do SGS (Banco Central), pública, e fica em `ipca_indexes`. `IpcaWorker` confere ao iniciar e a cada 12 horas (`Ipca:RefreshHours`; 0 desliga) e só consulta a API quando falta o mês anterior. O índice de um mês sai no mês seguinte: enquanto não sai, os meses que faltam ficam sem correção. Se a API falhar, vale o último índice guardado. Sem nenhum índice, a comparação de preço fica desligada e a tela avisa.
