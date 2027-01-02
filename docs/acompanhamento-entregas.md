# Acompanhamento de Entregas

Tela **Compras → Acompanhamento de Entregas** (`/PedidoCompras/Entregas`): uma linha por item das solicitações de compra (SCs) do Soul MV, com a data prevista, a situação, o fornecedor e uma observação curta. Preenche-se como uma planilha: cada campo salva ao sair dele. As SCs chegam pela leitura descrita em [solicitações de compra](solicitacoes-compra.md).

O Fiora não registra mais ordem de compra (OC). A SC já é o documento aprovado pela gestão, então é ela que diz o que está a caminho. A tabela `purchase_orders` e as OCs antigas continuam no banco, sem uso.

## De onde vem cada campo

| Campo | Origem |
| --- | --- |
| Data prevista | Digitada pelo comprador ou, sem ela, **confirmação do item na cotação + prazo de entrega, em dias corridos**. Com mais de um fornecedor confirmado para o produto, vale a data do último |
| Fornecedor | Digitado ou, sem ele, o da cotação |
| Situação | Calculada pelas notas, ou marcada à mão |
| Destino | Setor do **título** da SC, pelo código: 3704 é Almoxarifado, 3660 é CAF; os outros aparecem com o próprio nome. SC lida antes de o código ser guardado é reconhecida pelo nome do setor. Sem setor: "Não informado". O rateio não conta |
| Atraso | Dias depois da data prevista (sem ela, da data máxima da SC) enquanto houver saldo |

O prazo sai só do campo **Prazo de entrega** de "Dados da cotação" ("2 dias após a confirmação"). Prazo escrito em observação é ignorado. Sem o relatório, ou com o campo em outro formato, a data fica em branco para o comprador preencher; o cartão **Sem prazo** filtra essas linhas. Apagar o que foi digitado volta para a data da cotação.

## Situação

| Situação | Quando |
| --- | --- |
| Pendente | Nada chegou |
| Entrega parcial | Chegou parte |
| A confirmar | A quantidade chegou, mas a SC não está no comprovante de entrada e falta a ligação com a cotação ou o fornecedor. Só o sistema usa |
| Recebido | Chegou tudo e a SC está no comprovante de entrada, ou tem cotação e o mesmo fornecedor da entrada |
| Cancelado, não será fornecido | Marcado à mão, ou saldo de SC encerrada |

- **Cancelado** e **Recebido** marcados à mão são definitivos: o saldo do item vira zero. O cancelamento vale desde o dia em que foi marcado; o que chegar depois vai para outra SC.
- **Pendente** marcado à mão diz que o que chegou até aquele dia não é deste item.
- **A SC do comprovante vem primeiro.** Nota com a entrada registrada na Captura abate só as SCs que o comprovante cita, sem olhar fornecedor nem emissão. Entrada sem SC não abate nenhuma ([detalhes](solicitacoes-compra.md#sc-da-entrada-e-scs-não-importadas)). As regras abaixo valem para as notas sem esse registro.
- **Entrada de outro fornecedor não abate a SC.** O mesmo produto pode ter vários fornecedores, então a entrada procura primeiro a SC do mesmo fornecedor, depois as que ainda não têm fornecedor, da mais antiga para a mais nova. Se só houver SC de outro fornecedor, ela aparece como aviso "Chegou de outro fornecedor" e não conta.

As sugestões de **Compras → Sugestões** não entram no acompanhamento: só as SCs.

**Incerteza documentada.** A entrada do Soul MV não traz o CNPJ, então o fornecedor é comparado pelo nome (`SupplierNames`): sem acento, tipo de sociedade nem termos do ramo (distribuidora, hospitalar), 60% dos termos próprios do nome mais curto precisam aparecer no outro. Nome muito diferente do cadastro exige digitar o fornecedor como ele vem na nota.

## Filtros

Emissão (padrão: últimos 3 meses; máximo: 3 meses, conferido na tela e na API), código ou nome do produto, número da SC, estoque destino, situação e prazo (sem prazo, atrasados). Ficam no endereço (`?de=&ate=&produto=&sc=&destino=&situacao=&prazo=`) e valem para os cartões do topo e para a exportação em Excel e PDF. O limite existe porque, quando o fornecedor não entrega, o setor abre outra SC e a antiga nunca recebe entrada.

## Histórico e edição simultânea

Cada alteração é uma linha nova em `solicitation_item_updates`, com usuário, data e hora; nada é sobrescrito. **Notas e alterações** mostra as chegadas e o histórico do item. Se outra pessoa salvou o item depois que a tela abriu, a API responde 409, a tela relê a lista e oferece **Salvar de novo** com o que foi digitado.

## Relatório da cotação

`QuotationReportService` procura o relatório de produtos confirmados na pasta das cotações das SCs dos últimos 3 meses, depois da leitura das SCs. Confere até 40 cotações por varredura e volta à mesma pasta depois de 12 h, porque a cotação sai depois da SC. Também aceita o PDF em **Compras → SC → Enviar PDF**. Guarda, por cotação, a última versão: número da SC do título ("(SOL.123)"), e por produto o fornecedor, o CNPJ, a quantidade, o preço, o dia da confirmação e o prazo. Telefone, e-mail e nome de contato não são guardados.

## Onde o saldo das SCs entra

"SC aberta" é uma regra só (`OpenSolicitations`): emitida nos últimos 3 meses, não encerrada, item não cancelado e com saldo.

- **Pedido de compras**: a SC aberta com data prevista **futura e dentro do horizonte** é descontada da sugestão, no lugar das OCs. **SC sem data prevista, ou com a data vencida, não é descontada**: aparece no alerta "SC sem data prevista futura, fora do trânsito". Preencher a data muda a quantidade sugerida dos próximos cálculos.
- **Proteção do pedido**: o desvio do prazo do fornecedor passou a ser medido da confirmação da cotação até a chegada que completou o item, com pelo menos três entregas completas e confirmadas.
- **Visão geral, Ficha do produto, Itens em estoque e Análise de estoque (Atenção)**: mesma lista. Só a SC com data prevista a partir de hoje entra na projeção de ruptura.

## Tabelas

Migration `AddDeliveryTracking`, só com acréscimos: `solicitation_item_updates` (anotações, chave por SC, código, unidade e versão), `quotation_reports` e `quotation_offers` (relatório da cotação) e a coluna `RequesterCode` em `purchase_solicitations`. A chave da anotação não usa o id da linha, porque a releitura do PDF pode recriá-la.

## Testes

`DeliveryTrackingTests` (relatório sintético, fornecedores, distribuição, situações, histórico, conflito, cancelamento, período e trânsito no pedido em PostgreSQL), `frontend/scripts/deliveries.test.mjs` (período e filtros) e `frontend/tests/visual.spec.mjs` (edição na linha, conflito, filtros, celular).
