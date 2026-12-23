# Itens em estoque

A tela (`/Estoque/Itens`) lista os produtos do hospital, um por família, com busca e filtros que se combinam. Substituiu as três abas antigas (produtos com consumo, importação do espelho e produtos não lançados). O espelho continua em **Atualização de dados**.

O cálculo é o do [dashboard de BI](dashboard-bi.md): `StockItemsService` usa `HomeDashboardService.States`, então situação, cobertura e ruptura são as mesmas da Visão geral e da [ficha do produto](ficha-produto.md). `GET /api/estoque/itens` só lê.

## Filtros

Os nomes são os mesmos no endereço da tela e na API. Valor desconhecido no endereço é ignorado pela tela.

| Parâmetro | Valores | Regra |
| --- | --- | --- |
| `busca` | texto | Mesma regra da busca da Ficha: código ou começo das palavras do nome, sem acento. Código ou nome de um filho encontra a família |
| `situacao` (repete) | `Critico`, `Urgente`, `SobDemanda`, `Ruptura`, `Regular`, `Excesso`, `Parado`, `SemConsumo`, `SemMovimento`, `UnidadeDivergente` | Entra o produto que atende a pelo menos uma. `Critico` inclui os urgentes; `SobDemanda` é o uso esporádico com menos de 15 dias, fora dos críticos; `Ruptura` é quem acaba em até 180 dias e não é crítico |
| `estoque` | código | Estoque vinculado, padrão ou adicional |
| `local` | código | Local com saldo válido. A coluna Saldo passa a mostrar o saldo dele |
| `saldo` | `com`, `sem` | Saldo válido em todos os locais |
| `coberturaMin`, `coberturaMax` | dias | Produto sem cobertura calculada fica de fora |
| `validade` | `30`, `60`, `90`, `vencido` | Lote com saldo que vence no prazo, ou saldo já vencido |
| `grupo` | número da categoria | |
| `abc` | `A`, `B`, `C`, `sem` | |
| `xyz` | `X`, `Y`, `Z`, `sem` | |
| `sc` | `com`, `sem`, `atrasada` | SC aberta: emitida nos últimos 3 meses, não encerrada e com saldo a receber no item (`OpenSolicitations`) |
| `fornecedor` | texto | Fornecedor da última entrada com nota da família em 24 meses |
| `ordem`, `desc` | `Cobertura` (padrão), `Nome`, `Saldo`, `Valor`, `Ruptura`, `Validade` | Quem não tem o dado fica sempre no fim |
| `pagina`, `tamanho` | | 30 por página; a exportação pede até 10.000 |

Os contadores das situações, **Críticos sem SC** e **SC atrasada** consideram os outros filtros e ignoram o de situação, para escolher uma não zerar as demais.

## Caminho de navegação

O endereço é o estado da tela. O caminho no topo mostra os filtros ligados ("Itens em estoque › Críticos · Curva A"). Ao abrir a Ficha a partir da lista, o endereço dela leva `?voltar=` com a lista filtrada, e isso continua ao pular de um produto para outro. O link do menu também mantém os filtros enquanto o usuário está na lista ou nessa Ficha. Ir para outra seção zera tudo.

## Desempenho

O cálculo percorre o catálogo inteiro. Para filtro e página não repetirem a leitura, o servidor reaproveita o resultado por 30 segundos; uma importação aparece na lista depois desse prazo.
