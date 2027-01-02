# Itens em estoque

A tela (`/Estoque/Itens`) lista os produtos do hospital, um por família, com busca e filtros que se combinam. Substituiu as três abas antigas (produtos com consumo, importação do espelho e produtos não lançados). O espelho continua em **Atualização de dados**.

O cálculo é o do [dashboard de BI](dashboard-bi.md): `StockItemsService` usa `HomeDashboardService.States`, então situação, cobertura e ruptura são as mesmas da Visão geral e da [ficha do produto](ficha-produto.md). `GET /api/estoque/itens` só lê.

## Filtros

Os nomes são os mesmos no endereço da tela e na API. Valor desconhecido no endereço é ignorado pela tela.

| Parâmetro | Valores | Regra |
| --- | --- | --- |
| `busca` | texto | Mesma regra da busca da Ficha: código ou começo das palavras do nome, sem acento. Código ou nome de um filho encontra a família |
| `situacao` (repete) | `Critico`, `Urgente`, `SobDemanda`, `Ruptura`, `Regular`, `Excesso`, `Parado`, `SemConsumo`, `SemMovimento`, `UnidadeDivergente` | Entra o produto que atende a pelo menos uma. `Critico` inclui os urgentes; `SobDemanda` é o uso esporádico com menos de 15 dias, fora dos críticos; `Ruptura` é quem acaba em até 90 dias e não é crítico |
| `estoque` | código | Estoque vinculado, padrão ou adicional |
| `local` | código | Local com saldo válido. A coluna Saldo passa a mostrar o saldo dele |
| `saldo` | `com`, `sem` | Saldo válido em todos os locais |
| `coberturaMin`, `coberturaMax` | dias | Produto sem cobertura calculada fica de fora |
| `validade` | `30`, `60`, `90`, `vencido` | Lote com saldo que vence no prazo, ou saldo já vencido |
| `abc` | `A`, `B`, `C`, `sem` | |
| `xyz` | `X`, `Y`, `Z`, `sem` | |
| `sc` | `com`, `sem`, `atrasada` | SC aberta: emitida nos últimos 3 meses, não encerrada e com saldo a receber no item (`OpenSolicitations`) |
| `fornecedor` | texto | Fornecedor da última entrada com nota da família em 24 meses |
| `tipoProduto` | número do tipo ou `sem` | Tipo em vigor: o gravado em Configurações ou, sem ele, a sugestão do Fiora |
| `especie` (repete) | número da espécie; na tela, também `sem` | No mesmo grupo vale qualquer uma; entre grupos, o produto precisa ter uma de cada. Espécie que nenhum produto usa é ignorada. Na API, sem espécie é `semEspecie=true` |
| `ordem`, `desc` | `Cobertura` (padrão), `Nome`, `Saldo`, `Valor`, `Ruptura`, `Validade` | Quem não tem o dado fica sempre no fim |
| `pagina`, `tamanho` | | 30 por página; a exportação pede até 10.000 |

Os contadores das situações, **Críticos sem SC** e **SC atrasada** consideram os outros filtros e ignoram o de situação, para escolher uma não zerar as demais.

## Filtro geral por tipo e espécie

É o mesmo filtro em toda tela com tabela de produtos: Visão geral, Itens em estoque, Análise de estoque, Reposição, Pedidos de compras (pedido aberto e SCs), Entregas e Posição mensal. Na tela, a barra fica acima das abas (`components/shared/ProductScope`), e os parâmetros `tipoProduto` e `especie` ficam no endereço. O nome não é `tipo` porque esse já é a ocorrência em Atenção.

- O filtro de grupo saiu de Itens em estoque e de Atenção em 28/12/2026. Ele lia a categoria antiga do produto, que a importação deduzia pelo nome e que o cadastro de Configurações não alterava. Um endereço guardado com `grupo=` abre a lista sem esse filtro.
- Cada linha de `GET /api/estoque/itens` traz o tipo (`type`) e as espécies (`species`) pelo nome do cadastro. A exportação usa esses dois campos no lugar da coluna Grupo.
- A categoria antiga saiu do projeto no mesmo dia, do banco às telas. Pedido de compras, Visão geral, Críticos, Ficha, Acurácia e indicadores usam o tipo do cadastro ([regra](reposicao.md#tipos-de-produto)).
- O filtro vale para a tela inteira e continua ao trocar de aba, recarregar ou voltar da Ficha. Os links **Ver tudo** da Visão geral o levam junto. Pelo menu, a outra tela abre sem filtro, para ninguém deixar de ver um produto crítico por uma escolha feita em outro lugar.
- Em Itens em estoque quem filtra é o servidor. Nas outras telas, a lista já vem inteira e `useScoped` filtra pelo código, com `GET /api/estoque/classificacao`. Enquanto essa leitura não chega, ou se ela falhar, a lista não aparece como se estivesse filtrada.
- O mestre de uma família usa a classificação dele ou a melhor dos filhos, como no PDF de críticos. Produto fora do cadastro conta como sem tipo e sem espécie. O PDF da SC pode trazer o código sem os zeros à esquerda; a comparação aceita os dois.
- Marcar todos, copiar, imprimir e exportar valem só para o que está na tela, e o arquivo diz o filtro usado.
- Continuam com todos os produtos, com aviso na barra: indicadores da Visão geral, classes e participação da Curva ABC, composição de carrinhos, cartões e gráficos de Indicadores da Reposição, resumo, totais e aprovação do pedido, e totais da Posição mensal.
- Ficam sem o filtro: produtos de uma nota fiscal, tabelas da Ficha (um produto só) e exemplos de Situação dos dados. Configurações tem o próprio filtro.

## Caminho de navegação

O endereço é o estado da tela. O caminho no topo mostra os filtros ligados ("Itens em estoque › Críticos · Curva A") e, depois que a pessoa abre outra tela, guarda a lista como estava: clicar em **Itens em estoque: Críticos · Curva A** volta com os mesmos filtros, mesmo depois de passar por outra seção. Ao abrir a Ficha a partir da lista, o endereço dela também leva `?voltar=` com a lista filtrada, para o link continuar certo em outra aba ou computador. O link do menu lateral mantém os filtros enquanto a pessoa está na lista ou nessa Ficha; a partir de outra seção, abre a lista sem filtro. Regras em [Caminho de navegação](../frontend/DESIGN_SYSTEM.md#caminho-de-navegação).

## Desempenho

O cálculo percorre o catálogo inteiro. Para filtro e página não repetirem a leitura, o servidor reaproveita o resultado por 30 segundos; uma importação aparece na lista depois desse prazo.
