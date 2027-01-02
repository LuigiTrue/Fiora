# Solicitações de compra do Soul MV

A pasta de cada cotação no Google Drive guarda a solicitação de compra gerada no Soul MV (relatório `R_SOL_COM`). O Fiora lê esse PDF, guarda o que foi solicitado por produto e confere cada NF da cotação contra ele. A conferência entra na descrição do cartão do Trello no momento da criação, e o saldo de cada item aparece em **Compras → Pedidos de compras → Solicitações de Compras (SC)** e no [Acompanhamento de Entregas](acompanhamento-entregas.md). O Fiora só lê o Drive: nada é movido, alterado ou apagado.

## Leitura e armazenamento

- `PurchaseSolicitationService` (`backend/Services/Purchasing/`) roda depois de cada índice do Drive (`DriveIndexWorker`). Lê até 40 pastas de cotação (nome com `ID <7 dígitos>`) por vez: primeiro as já vinculadas a notas, depois as nunca lidas, de número maior para menor. Pasta sem solicitação é relida depois de 24 h, porque o arquivo pode ser salvo mais tarde. Assim todas as pastas da raiz são cobertas aos poucos, sem estourar a cota do Google.
- **O nome do arquivo não conta**, porque raramente é padronizado. Cada PDF da pasta da cotação (e das subpastas diretas) é lido, do menor para o maior, até aparecer a solicitação: um PDF é solicitação quando o cabeçalho traz o número da solicitação e há itens. Achada a solicitação, os outros PDFs não são baixados. PDFs acima de 5 MiB não são lidos (o relatório do Soul MV com mais de cem itens tem dezenas de KB). São no máximo 25 PDFs por pasta numa leitura; a pasta com mais fica para a próxima varredura, que continua de onde parou.
- Cada PDF analisado fica em `solicitation_file_scans` (ID do arquivo no Drive, data de modificação, números encontrados ou nenhum, erro). Arquivo já analisado na mesma versão não é baixado de novo: se ele tinha solicitação, a pasta só ganha a ligação com a cotação.
- **Solicitação reaproveitada em outra cotação**: a solicitação é identificada pelo número do cabeçalho e guardada uma vez só. Cada pasta em que ela aparece vira uma ligação em `purchase_solicitation_quotations` (cotação, pasta e arquivo), e a NF de qualquer dessas cotações é conferida contra ela. O conteúdo só é trocado por um arquivo mais novo que o já lido; uma cópia mais antiga só acrescenta a cotação. Migration `LinkSolicitationQuotations`, que também cria a ligação das solicitações já guardadas com a cotação que elas tinham.
- **Ler pastas agora** faz uma varredura manual (uma por minuto). **Atualizar por período** procura no Drive os PDFs criados ou alterados no período escolhido (até 93 dias, pelo horário de Brasília), fica com os que estão na pasta de uma cotação (ou em até duas subpastas dela), qualquer que seja o nome, e lê até 60 pastas por vez. Uma pasta é lida quando ainda não tem solicitação e ganhou PDF novo ou alterado, ou quando o arquivo da solicitação foi alterado; as outras são puladas, então repetir continua de onde parou. Vale a data em que o arquivo foi salvo no Drive, não a impressa na solicitação. Divide com a varredura manual o limite de uma leitura por minuto. **Enviar PDF** aceita o arquivo do computador, para quando o Drive estiver desconectado ou o arquivo estiver fora da pasta. O relatório do Soul MV não traz a cotação. Ela é opcional no envio; sem ela, a SC fica guardada e só a conferência da NF pela cotação não a encontra.
- Na captura, se a cotação ainda não tiver solicitação guardada, a pasta dela (vínculo salvo ou única pasta `ID <número>` no índice) é lida na hora.
- Tabelas: `purchase_solicitations` (número único, cotação, emissão, código e nome do setor solicitante, motivo, situação no Soul MV ao imprimir, data máxima de entrega, valor total, arquivo e pasta de origem, aviso da leitura, encerramento), `purchase_solicitation_lines` (código como texto, com os zeros iniciais, descrição, unidade, quantidade com 3 casas, classe ABC, último fornecedor, último preço unitário com 4 casas e data da última compra), `solicitation_receipts` (itens das NFs conferidos, por chave de acesso), `solicitation_folder_scans` (pastas já percorridas), `solicitation_file_scans` (PDFs já analisados) e `purchase_solicitation_quotations` (cotações de cada solicitação). Migrations `StorePurchaseSolicitations`, `TrackSolicitationArrivals` e `LinkSolicitationQuotations`. A coluna `Quotation` da solicitação guarda a primeira cotação.
- Uma releitura atualiza a solicitação pelo número. Os itens são casados por código e unidade, então as entregas já conferidas continuam ligadas a eles.

## SC da entrada e SCs não importadas

O comprovante de entrada do Soul MV diz de qual SC a nota veio. Na etapa 3 da [captura](captura-nfe.md), salvar o comprovante exige o código da SC ou a opção **Entrada sem solicitação de compras**. Cada nota fica em `invoice_entries`, uma linha por SC: chave da NF, número da NF, código da entrada, código da SC (vazio quando a entrada não tem SC) e nome do usuário do Soul MV que registrou a entrada. Migration `RecordInvoiceEntries`.

- **SCs não importadas**: toda SC citada numa entrada e ainda fora do Fiora aparece no topo da aba **Solicitações de Compras (SC)**. Gere o PDF no Soul MV pelo código e use **Importar PDF** na linha. Se o arquivo for de outra SC, ele é guardado e a esperada continua na lista.
- **A SC do comprovante decide a entrega.** Ela vale antes de fornecedor, cotação e ordem de chegada (ver [Recebido de cada item](#recebido-de-cada-item)).
- A entrada é ligada às linhas do R_RESUMO_ENTRADA pelo número da NF, porque o relatório não traz a chave nem o código da entrada.

**Incerteza documentada.** O código da entrada, a SC e o usuário são lidos do comprovante por rótulo (`SupportingPdf`), sem calibração com um comprovante real. O que não for reconhecido fica em branco para digitar, e a pessoa confere antes de salvar.

## Leitor do PDF

`SolicitationPdf` tem dois caminhos.

**Relatório do Soul MV (`R_SOL_COM`)**, reconhecido pela linha de títulos das colunas (`Seq`, `Clas. ABC`, `Unidade`, `Quantidade`, `Data`, `Vlr. Unitário`, `Fornecedor`):

- As palavras são atribuídas às colunas pela posição horizontal medida nessa linha de títulos. A margem direita de cada palavra é calculada pelas letras, porque a caixa informada pelo PdfPig é maior que o texto.
- Uma linha de item começa pela sequência e pelo código do produto. Linhas logo abaixo (até 14 pt) continuam a descrição e a unidade quebradas. Páginas seguintes sem a linha de títulos usam as colunas da primeira.
- A unidade vem preferencialmente da linha de rateio por setor (`#### - SETOR … UNIDADE … QUANTIDADE`), que traz a unidade inteira; a especificação técnica abaixo do item é ignorada.
- Classe ABC, último fornecedor, último preço unitário e data da última compra são guardados por item.
- Cabeçalho: número (`Solicitação:`), data da solicitação, setor, motivo, situação, data máxima e o valor acima de "Valor Total da Solicitação". O relatório não traz a cotação: ela vem da pasta do Drive ou do envio manual.

**Outros PDFs**: as linhas são remontadas pela altura das palavras. Um item é a linha que começa pelo código (3 a 10 dígitos, opcionalmente depois do número do item) e termina pela unidade e pela quantidade, com valores opcionais depois. Número por rótulos (`SOLICITAÇÃO DE COMPRA Nº`, `Nº SOLICITAÇÃO`, `COD. SOLICITAÇÃO`).

Nos dois casos, o número vem só do cabeçalho: PDF sem número não é solicitação, qualquer que seja o nome do arquivo. Zeros à esquerda do número são descartados (`000321` = `321`), o código do produto mantém os zeros iniciais, o mesmo código e unidade em duas linhas é somado, um arquivo com várias solicitações é separado pelo número de cada página e linhas que parecem item mas não fecharam viram aviso. A cotação do nome da pasta prevalece sobre a lida no PDF.

O leitor do Soul MV foi calibrado com um relatório real enviado pelo hospital: todos os itens foram lidos com unidade e fornecedor, e a soma de quantidade × último preço bateu com o somatório impresso. O arquivo real foi analisado só localmente e não está no repositório; os testes usam um relatório sintético no mesmo arranjo.

## Conferência da NF

Na Etapa 5 da captura (criação do cartão), com a cotação preenchida e o XML da NF disponível, o Fiora chama `POST /api/compras/solicitacoes/conferencia`. Se o operador trocar a cotação, o botão **Conferir com a cotação …** refaz a conferência e substitui o bloco.

1. Os itens da NF (`det/prod`) são somados por código do fornecedor e unidade: o mesmo produto em vários lotes vira uma entrega.
2. Cada item da NF é ligado a no máximo um item da solicitação pela descrição: fração dos termos da descrição do Soul MV presentes na da NF (mínimo de 50% e dois termos), com prefixos de 4 letras ou mais aceitos (`PROCED` × `PROCEDIMENTO`). Medidas diferentes (`10 ML` × `20 ML`) derrubam a nota pela metade. Os pares são escolhidos do mais parecido para o menos.
3. As unidades são comparadas pelo tipo (primeira palavra, com sinônimos: UN, UND, UNID…; FR e AMP como frasco-ampola), então `AMPOLA DE 300 MG` e `AMP` contam direto. Embalagem na NF e unidade simples na solicitação convertem pela quantidade na descrição da NF (`CX C/ 100 UN`); sem ela, pela razão entre o preço unitário da NF e o último preço do Soul MV, quando der um inteiro (tolerância de 8%), e a divergência pede para conferir. Sem nenhuma das duas, a entrega não abate o saldo e vira divergência de unidade.
   Empate de descrição é desfeito pela unidade e pelo último fornecedor do item.
4. O saldo de cada item é a quantidade solicitada menos o que outras NFs já entregaram.

Divergências registradas no cartão, entre `--- Conferência com a solicitação de compra ---` e `--- Fim da conferência ---`:

| Tipo | Quando |
| --- | --- |
| Entregue a menos | A NF trouxe menos que o saldo do item. Mostra quanto falta. |
| Entregue a mais | A NF trouxe mais que o saldo. |
| Unidade diferente | Unidades diferentes sem conversão conhecida. |
| Fora da solicitação | Item da NF sem par na solicitação. |

Itens da solicitação sem entrega nesta NF aparecem só como contagem: numa cotação com vários fornecedores, eles podem ser de outro. O bloco tem no máximo 1.400 caracteres; lista longa termina com "Veja Compras → SC no Fiora". A descrição do cartão continua limitada a 3.000 caracteres, e o operador revisa o texto antes de criar o cartão.

A conferência grava as linhas em `solicitation_receipts`. Conferir de novo a mesma NF (mesma chave) substitui as linhas, então repetir a preparação do cartão não soma duas vezes. A gravação acontece na preparação, mesmo que o cartão não seja criado depois: a NF já foi capturada e enviada para assinatura.

## Recebido de cada item

O recebido não depende só da conferência da NF. `SolicitationProgress` junta três fontes, ligadas à SC pelo código do produto (comparado sem os zeros à esquerda) e, quando se conhece, pelo fornecedor:

1. **Entradas importadas do Soul MV** (R_RESUMO_ENTRADA, tipo de documento 1, compra com nota), com quantidade e valor total. É o lançamento oficial.
2. **NFs conferidas** na criação do cartão (`solicitation_receipts`), que já dizem a que item pertencem. O valor é quantidade × preço unitário do XML (coluna `Value`, migration `TrackSolicitationArrivals`).
3. **Registro de Produtos** do card da NF, sem valor. O número da SC digitado ali diz a que item a nota pertence.

Quando a entrada da nota foi registrada na Captura, as SCs do comprovante vêm primeiro: a chegada abate só essas, seja qual for o fornecedor ou a data de emissão, e o item fica confirmado. Entrada sem SC, ou de SC ainda não importada, não abate nenhuma.

A mesma nota (número sem zeros à esquerda) conta uma vez por produto: quando o Soul MV já lançou a nota, valem a quantidade e o valor da entrada, e a NF conferida ou o Registro de Produtos dizem para qual SC ela vai. O resto é distribuído por ordem de chegada, só a partir da emissão e até a quantidade solicitada: primeiro para as SCs do mesmo fornecedor, depois para as que não têm fornecedor conhecido, da mais antiga para a mais nova. Entrada de outro fornecedor não abate a SC. A distribuição é feita sobre todas as SCs guardadas, então a mesma entrada nunca conta em duas.

Para o item constar como **Recebido**, a SC precisa estar no comprovante de entrada, ou ter cotação e o mesmo fornecedor da entrada. Sem isso o saldo é abatido, mas o item fica **A confirmar**. As situações, o prazo e a comparação de fornecedores estão em [Acompanhamento de Entregas](acompanhamento-entregas.md).

- **Valor solicitado**: quantidade × último preço do Soul MV impresso no relatório. Item sem preço fica de fora e a SC marca o total como parcial.
- **Valor recebido**: soma dos valores das notas. Chegada sem valor (Registro de Produtos) deixa o item sem valor e o total parcial.

A unidade da entrada é a do cadastro do Soul MV, a mesma do relatório da SC, e não é convertida. A conferência no cartão continua calculando o saldo só com as NFs conferidas.

## Tela

Em **Compras → Pedidos de compras**, a aba **Solicitações de Compras (SC)** (`?aba=sc`) lista as SCs emitidas no período. O padrão é os últimos 3 meses, e o máximo também: a tela avisa antes de buscar e a API recusa com 400. Quando o fornecedor não entrega, o setor costuma abrir outra SC, e a antiga nunca recebe entrada. O recebido continua calculado sobre todas as SCs guardadas.

- **Em aberto** traz as que esperam entrega, as parciais e as a confirmar; **Todas** inclui entregues e encerradas do período.
- Cada SC mostra cotação, emissão, data máxima, destino, motivo, valor total, situação no Soul MV ao imprimir e os itens com solicitado, recebido, falta e entrega prevista, as NFs conferidas e o arquivo no Drive. **Ver entregas** abre os itens dela no Acompanhamento de Entregas.
- **Encerrar** tira da lista uma SC de que nada mais virá, sem apagar as conferências; **Reabrir** desfaz. Para um item só, marque Cancelado no Acompanhamento de Entregas.
- **Buscar produto nas SCs** procura em todas as SCs guardadas, sem o limite do período, pelo código (com ou sem zeros à esquerda) ou por termos da descrição.
- **SCs não importadas** lista as citadas em entradas de NF que ainda faltam, com a importação na própria linha.
- **Enviar PDF** aceita a SC ou o relatório de produtos confirmados da cotação; o Fiora reconhece qual dos dois é.

A **Ficha do produto**, aba Compras, mostra as SCs em aberto e o histórico de SCs do produto (ou da família).

## Testes

`tests/Fiora.Consumption.Tests/PurchaseSolicitationTests.cs` usa PDFs gerados em memória, XML e produtos sintéticos e banco em memória: relatório sintético no arranjo do Soul MV (colunas, descrição e unidade quebradas, rateio, especificação, segunda página sem títulos, total), leitura em linhas com zeros iniciais, envio sem cotação, entrada com a SC do comprovante (validação, substituição, SCs não importadas e distribuição), unidades por tipo, conversão pela razão de preço, número só pelo cabeçalho (o nome do arquivo não conta), leitura de todos os PDFs da pasta até a solicitação (do menor para o maior, sem baixar de novo os já analisados, em partes nas pastas grandes), a mesma solicitação reaproveitada em duas cotações sem duplicar, várias solicitações num arquivo, pares por descrição, conversão de caixa, medidas diferentes, unidade sem conversão, limite do bloco, entregas em duas NFs, conferência repetida, distribuição das chegadas (ordem, emissão, encerramento, mesma nota em duas fontes), valores e atrasos pelas entradas do Soul MV, busca por código e descrição e as pastas encontradas na leitura por período.
