# Solicitações de compra do Soul MV

A pasta de cada cotação no Google Drive guarda a solicitação de compra gerada no Soul MV (relatório `R_SOL_COM`). O Fiora lê esse PDF, guarda o que foi solicitado por produto e confere cada NF da cotação contra ele. A conferência entra na descrição do cartão do Trello no momento da criação, e o saldo de cada item aparece em **Pedidos de compras → Ordens de compra**, em **Solicitações de compra em aberto**. O Fiora só lê o Drive: nada é movido, alterado ou apagado.

## Leitura e armazenamento

- `PurchaseSolicitationService` (`backend/Services/Purchasing/`) roda depois de cada índice do Drive (`DriveIndexWorker`). Lê até 40 pastas de cotação (nome com `ID <7 dígitos>`) por vez: primeiro as já vinculadas a notas, depois as nunca lidas, de número maior para menor. Pasta sem solicitação é relida depois de 24 h, porque o arquivo pode ser salvo mais tarde. Assim todas as pastas da raiz são cobertas aos poucos, sem estourar a cota do Google.
- Na pasta, vale o arquivo classificado como **Pedido de compras** (`R_SOL_COM…`, "Solicitação de compra…", "Pedido de compra…"). Sem ele, até três PDFs sem classificação, de até 5 MiB, são tentados; só viram solicitação se o leitor reconhecer número e itens. Arquivo já lido na mesma versão (ID e data de modificação do Drive) não é baixado de novo.
- **Ler pastas agora** faz uma varredura manual (uma por minuto). **Enviar PDF** aceita o arquivo do computador, para quando o Drive estiver desconectado ou o arquivo estiver fora da pasta. Como o relatório do Soul MV não traz a cotação, ela é obrigatória no envio quando o PDF não a tiver (resposta 400).
- Na captura, se a cotação ainda não tiver solicitação guardada, a pasta dela (vínculo salvo ou única pasta `ID <número>` no índice) é lida na hora.
- Tabelas: `purchase_solicitations` (número único, cotação, emissão, setor solicitante, motivo, situação no Soul MV ao imprimir, data máxima de entrega, valor total, arquivo e pasta de origem, aviso da leitura, encerramento), `purchase_solicitation_lines` (código como texto, com os zeros iniciais, descrição, unidade, quantidade com 3 casas, classe ABC, último fornecedor, último preço unitário com 4 casas e data da última compra), `solicitation_receipts` (itens das NFs conferidos, por chave de acesso) e `solicitation_folder_scans` (pastas já percorridas). Migration `StorePurchaseSolicitations`.
- Uma releitura atualiza a solicitação pelo número. Os itens são casados por código e unidade, então as entregas já conferidas continuam ligadas a eles.

## Leitor do PDF

`SolicitationPdf` tem dois caminhos.

**Relatório do Soul MV (`R_SOL_COM`)**, reconhecido pela linha de títulos das colunas (`Seq`, `Clas. ABC`, `Unidade`, `Quantidade`, `Data`, `Vlr. Unitário`, `Fornecedor`):

- As palavras são atribuídas às colunas pela posição horizontal medida nessa linha de títulos. A margem direita de cada palavra é calculada pelas letras, porque a caixa informada pelo PdfPig é maior que o texto.
- Uma linha de item começa pela sequência e pelo código do produto. Linhas logo abaixo (até 14 pt) continuam a descrição e a unidade quebradas. Páginas seguintes sem a linha de títulos usam as colunas da primeira.
- A unidade vem preferencialmente da linha de rateio por setor (`#### - SETOR … UNIDADE … QUANTIDADE`), que traz a unidade inteira; a especificação técnica abaixo do item é ignorada.
- Classe ABC, último fornecedor, último preço unitário e data da última compra são guardados por item.
- Cabeçalho: número (`Solicitação:`), data da solicitação, setor, motivo, situação, data máxima e o valor acima de "Valor Total da Solicitação". O relatório não traz a cotação: ela vem da pasta do Drive ou do envio manual.

**Outros PDFs**: as linhas são remontadas pela altura das palavras. Um item é a linha que começa pelo código (3 a 10 dígitos, opcionalmente depois do número do item) e termina pela unidade e pela quantidade, com valores opcionais depois. Número por rótulos (`SOLICITAÇÃO DE COMPRA Nº`, `Nº SOLICITAÇÃO`, `COD. SOLICITAÇÃO`) ou pelo nome `R_SOL_COM_<número>`.

Nos dois casos, zeros à esquerda do número são descartados (`000321` = `321`), o código do produto mantém os zeros iniciais, o mesmo código e unidade em duas linhas é somado, um arquivo com várias solicitações é separado pelo número de cada página e linhas que parecem item mas não fecharam viram aviso. A cotação do nome da pasta prevalece sobre a lida no PDF.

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

Itens da solicitação sem entrega nesta NF aparecem só como contagem: numa cotação com vários fornecedores, eles podem ser de outro. O bloco tem no máximo 1.400 caracteres; lista longa termina com "Veja Compras → OC no Fiora". A descrição do cartão continua limitada a 3.000 caracteres, e o operador revisa o texto antes de criar o cartão.

A conferência grava as linhas em `solicitation_receipts`. Conferir de novo a mesma NF (mesma chave) substitui as linhas, então repetir a preparação do cartão não soma duas vezes. A gravação acontece na preparação, mesmo que o cartão não seja criado depois: a NF já foi capturada e enviada para assinatura.

## Tela Ordens de compra

Em **Pedidos de compras → Ordens de compra**, o bloco **Solicitações de compra em aberto** lista as abertas e as com entrega parcial; **Todas** inclui entregues e encerradas. Cada solicitação mostra cotação, emissão, data máxima, setor, motivo, valor total, situação no Soul MV ao imprimir, itens (código, classe ABC, unidade e última compra) com solicitado, entregue e falta, as NFs conferidas (com os itens fora da solicitação) e o link do arquivo no Drive. **Encerrar** tira da lista um saldo que não virá mais (item cancelado no Soul MV, por exemplo), sem apagar as conferências; **Reabrir** desfaz. Escrita exige o perfil de edição.

## Testes

`tests/Fiora.Consumption.Tests/PurchaseSolicitationTests.cs` usa PDFs gerados em memória, XML e produtos sintéticos e banco em memória: relatório sintético no arranjo do Soul MV (colunas, descrição e unidade quebradas, rateio, especificação, segunda página sem títulos, total), leitura em linhas com zeros iniciais, cotação obrigatória no envio, unidades por tipo, conversão pela razão de preço, número pelo nome do arquivo, várias solicitações num arquivo, pares por descrição, conversão de caixa, medidas diferentes, unidade sem conversão, limite do bloco, entregas em duas NFs e conferência repetida.
