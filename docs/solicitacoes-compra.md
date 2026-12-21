# Solicitações de compra do Soul MV

A pasta de cada cotação no Google Drive guarda a solicitação de compra gerada no Soul MV (relatório `R_SOL_COM`). O Fiora lê esse PDF, guarda o que foi solicitado por produto e confere cada NF da cotação contra ele. A conferência entra na descrição do cartão do Trello no momento da criação, e o saldo de cada item aparece em **Pedidos de compras → Ordens de compra**, em **Solicitações de compra em aberto**. O Fiora só lê o Drive: nada é movido, alterado ou apagado.

## Leitura e armazenamento

- `PurchaseSolicitationService` (`backend/Services/Purchasing/`) roda depois de cada índice do Drive (`DriveIndexWorker`). Lê até 40 pastas de cotação (nome com `ID <7 dígitos>`) por vez: primeiro as já vinculadas a notas, depois as nunca lidas, de número maior para menor. Pasta sem solicitação é relida depois de 24 h, porque o arquivo pode ser salvo mais tarde. Assim todas as pastas da raiz são cobertas aos poucos, sem estourar a cota do Google.
- Na pasta, vale o arquivo classificado como **Pedido de compras** (`R_SOL_COM…`, "Solicitação de compra…", "Pedido de compra…"). Sem ele, até três PDFs sem classificação, de até 5 MiB, são tentados; só viram solicitação se o leitor reconhecer número e itens. Arquivo já lido na mesma versão (ID e data de modificação do Drive) não é baixado de novo.
- **Ler pastas agora** faz uma varredura manual (uma por minuto). **Enviar PDF** aceita o arquivo do computador, com a cotação opcional, para quando o Drive estiver desconectado ou o arquivo estiver fora da pasta.
- Na captura, se a cotação ainda não tiver solicitação guardada, a pasta dela (vínculo salvo ou única pasta `ID <número>` no índice) é lida na hora.
- Tabelas: `purchase_solicitations` (número único, cotação, emissão, solicitante, arquivo e pasta de origem, aviso da leitura, encerramento), `purchase_solicitation_lines` (código como texto, com os zeros iniciais, descrição, unidade, quantidade com 3 casas), `solicitation_receipts` (itens das NFs conferidos, por chave de acesso) e `solicitation_folder_scans` (pastas já percorridas). Migration `StorePurchaseSolicitations`.
- Uma releitura atualiza a solicitação pelo número. Os itens são casados por código e unidade, então as entregas já conferidas continuam ligadas a eles.

## Leitor do PDF

`SolicitationPdf` remonta as linhas do PDF pela altura das palavras e não depende de posições fixas de colunas.

- **Número**: rótulos como `SOLICITAÇÃO DE COMPRA Nº`, `Nº SOLICITAÇÃO`, `COD. SOLICITAÇÃO`; sem rótulo, o número do nome `R_SOL_COM_<número>`. Zeros à esquerda do número são descartados para que `000321` e `321` sejam a mesma solicitação.
- **Item**: linha que começa pelo código do produto (3 a 10 dígitos, opcionalmente depois do número do item) e termina pela unidade e pela quantidade, com valores numéricos opcionais depois (preço estimado, total). Totais, rodapés e cabeçalhos ficam de fora. O mesmo código e unidade em duas linhas é somado.
- **Cabeçalho**: data de emissão, setor solicitante e cotação de 7 dígitos, quando o arquivo traz. A cotação do nome da pasta prevalece sobre a lida no PDF.
- Um arquivo com várias solicitações é separado pelo número de cada página.
- Linhas que parecem item mas não fecharam viram aviso na solicitação.

**Incerteza documentada:** o leitor foi escrito e testado com PDFs sintéticos no formato descrito acima, sem um arquivo real do Soul MV. Se o relatório do hospital tiver outro arranjo (por exemplo, quantidade antes da unidade ou descrição em duas linhas), a leitura pode deixar itens de fora; o aviso da solicitação aponta isso. Calibre com um R_SOL_COM real anonimizado antes de confiar no saldo.

## Conferência da NF

Na Etapa 5 da captura (criação do cartão), com a cotação preenchida e o XML da NF disponível, o Fiora chama `POST /api/compras/solicitacoes/conferencia`. Se o operador trocar a cotação, o botão **Conferir com a cotação …** refaz a conferência e substitui o bloco.

1. Os itens da NF (`det/prod`) são somados por código do fornecedor e unidade: o mesmo produto em vários lotes vira uma entrega.
2. Cada item da NF é ligado a no máximo um item da solicitação pela descrição: fração dos termos da descrição do Soul MV presentes na da NF (mínimo de 50% e dois termos), com prefixos de 4 letras ou mais aceitos (`PROCED` × `PROCEDIMENTO`). Medidas diferentes (`10 ML` × `20 ML`) derrubam a nota pela metade. Os pares são escolhidos do mais parecido para o menos.
3. Unidades equivalentes (UN, UND, UNID…) contam direto. NF em caixa e solicitação em unidade só converte quando a descrição da NF diz quantas unidades há na embalagem (`CX C/ 100 UN`); sem isso, a entrega não abate o saldo e vira divergência de unidade.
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

Em **Pedidos de compras → Ordens de compra**, o bloco **Solicitações de compra em aberto** lista as abertas e as com entrega parcial; **Todas** inclui entregues e encerradas. Cada solicitação mostra cotação, emissão, solicitante, itens com solicitado, entregue e falta, as NFs conferidas (com os itens fora da solicitação) e o link do arquivo no Drive. **Encerrar** tira da lista um saldo que não virá mais (item cancelado no Soul MV, por exemplo), sem apagar as conferências; **Reabrir** desfaz. Escrita exige o perfil de edição.

## Testes

`tests/Fiora.Consumption.Tests/PurchaseSolicitationTests.cs` usa PDFs gerados em memória, XML e produtos sintéticos e banco em memória: leitura em colunas com zeros iniciais, número pelo nome do arquivo, várias solicitações num arquivo, pares por descrição, conversão de caixa, medidas diferentes, unidade sem conversão, limite do bloco, entregas em duas NFs e conferência repetida.
