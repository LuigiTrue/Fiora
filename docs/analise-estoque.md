# Análise de estoque

Tela `/StockAnalysis`. A aba fica no endereço (`?aba=`) e a ordem é: **Críticos** (abre primeiro), **Atenção**, **Curva ABC**, **Criticidade XYZ**, **Vencimentos**, **Carrinhos e maletas**, **Acurácia** e **Transferências**. As abas Consumo e Cobertura por local saíram: o consumo de cada produto está na [Ficha](ficha-produto.md), e a cobertura, com filtro por estoque e local, em [Itens em estoque](itens-em-estoque.md).

## Críticos

A regra é a do [dashboard de BI](dashboard-bi.md): cobertura abaixo de 15 dias. A lista vem de `GET /api/inicio/painel`.

**Retirar da lista** vale para todos os usuários, na Análise e na Visão geral, com motivo opcional. O produto volta sozinho em 15 dias, se continuar crítico, ou antes, em **Retirados → Devolver à lista**. A retirada:

- fica em `critical_dismissals`, com quem retirou e quem devolveu; nada é apagado;
- tira o produto da lista e das contagens de críticos do painel;
- não esconde o produto em Atenção, em Itens em estoque nem na Ficha.

## Atenção

`GET /api/estoque/atencao` devolve um produto por família com todas as ocorrências dele (`StockAttentionService`).

| Ocorrência | Quando aparece |
| --- | --- |
| Crítico sem SC | Cobertura abaixo de 15 dias e nenhuma SC aberta |
| Acaba antes da entrega | O estoque de hoje acaba antes da próxima entrega prevista de uma SC aberta, ou a única entrega prevista já venceu |
| SC sem prazo | O estoque acaba em até 180 dias e nenhuma SC aberta do produto tem data prevista |
| Aumento de preço | A última compra ficou acima da média corrigida pelo IPCA, além do limite |
| Estoque alto | Cobertura acima do limite, ou saldo sem nenhum consumo em 180 dias |

- **SC aberta**: emitida nos últimos 3 meses, não encerrada e com saldo a receber no item (`OpenSolicitations`).
- **Quando o estoque acaba**: projeção diária só com os lotes de hoje, sem contar o que vai chegar. A pergunta é se o estoque dura até a entrega.
- **Limites**: 180 dias e 10%, em `stock_alert_settings`. Mudam em **Configurações → Alertas** e valem para todos.

### Aumento real de preço

1. A compra atual é a entrada com nota mais recente da família, desde que tenha menos de 12 meses.
2. A comparação usa as compras dos 12 meses antes dela, sem a do mesmo dia.
3. Cada preço antigo é corrigido pelo IPCA acumulado nos meses seguintes ao da compra, até o mês da compra atual.
4. A média é ponderada pela quantidade. Aumento real = preço atual ÷ média corrigida − 1.

Nota em outra unidade fica de fora, como na Ficha; em produto de mL, a embalagem com volume conhecido entra convertida. A tela mostra também a compra anterior, com o preço da nota e o corrigido.

O IPCA vem da série 433 do SGS (Banco Central), pública, e fica em `ipca_indexes`. `IpcaWorker` confere ao iniciar e a cada 12 horas (`Ipca:RefreshHours`; 0 desliga) e só consulta a API quando falta o mês anterior. O índice de um mês sai no mês seguinte: enquanto não sai, os meses que faltam ficam sem correção. Se a API falhar, vale o último índice guardado. Sem nenhum índice, a comparação de preço fica desligada e a tela avisa.
