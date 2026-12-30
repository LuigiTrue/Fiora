# Notas Fiscais de OPME

A tela **Notas Fiscais de OPME** (`/NotasFiscais/OPME`), aberta pelo botão **Notas fiscais** do menu lateral, prepara o pagamento das notas de OPME: separa os documentos por paciente, cria o cartão no Trello, envia para assinatura e anexa as versões assinadas. Exige **Notas fiscais: Alterar** e HTTPS, como a [Captura](captura-nfe.md).

## Pastas

Em **Configurações → Integrações**, cada pessoa escolhe duas pastas, que valem para a conta dela neste navegador (Chrome ou Edge):

| Pasta | Conteúdo |
| --- | --- |
| Pasta do OPME | Ano, mês e paciente. Pode ser a pasta que contém os anos ou a do próprio ano |
| Relatórios do OPME no Soul MV | PDFs de entrada e de saída gerados no Soul MV. O Fiora só lê |

- O mês é reconhecido pelo número ou pelo nome (`10 OUTUBRO`, `10 - Outubro`, `OUTUBRO 2026`). Um mês novo segue o padrão das pastas que já existem; sem nenhuma, usa `10 OUTUBRO`.
- A pasta do paciente é `DD NOME COMPLETO`. Outro procedimento da mesma pessoa no mesmo dia recebe `02`, `03`.
- Boletos sem nota ficam em `MÊS/BOLETOS`. O PDF com todos os checklists fica solto na pasta do mês.

| Documento | Nome na pasta do paciente |
| --- | --- |
| Nota original | `NF <NF>.pdf` |
| Nota com os atestos | `NF <NF> - <FORNECEDOR>.pdf` |
| Entrada e saída | `<FORNECEDOR> <NF> - ENTRADA.pdf` e `- SAIDA.pdf` |
| Checklist | `<PACIENTE>.pdf` |
| Boleto | `<FORNECEDOR> <NF> - BOLETO.pdf` |

A versão assinada recebe ` - ASSINADA <código>`. Um arquivo substituído vai para a subpasta `Substituídos`, nunca é apagado.

Notas preparadas antes do prefixo `NF` continuam com o nome registrado no processo. Ao preparar de novo, a versão antiga vai para `Substituídos`.

## Uso

**Novo processo.** Escolha o ZIP das notas, o ZIP dos boletos e, se já tiver, o PDF dos checklists. O Fiora lê cada nota, sugere paciente, dia do procedimento e boleto, e mostra a prévia. Confira e clique em **Criar pastas**. Repetir a operação completa as pastas existentes, sem duplicar.

**Mês.** Cada linha é uma pasta de paciente.

| Situação | Quando |
| --- | --- |
| Não iniciado | A pasta existe e nenhum documento foi preparado |
| Em andamento | Falta o cartão, algum anexo ou algum envio para assinatura |
| Aguardando assinaturas | O cartão tem os documentos e os dois envios foram feitos |
| Finalizado | Nota e entrada totalmente assinadas e anexadas |

**Processo.** As quatro etapas são abas e podem ser feitas em qualquer ordem. Ao voltar, a tela abre na primeira pendência.

1. **Nota fiscal.** Use o PDF original da pasta ou uma nota nova do Portal Danfe, consultada pela chave lida no PDF. Se o Portal falhar, o PDF da pasta entra no lugar, com aviso. Posicione os três atestos. Se a nota já foi enviada, **Reenviar para assinatura** libera outra versão ([detalhes](#reenvio-da-nota)).
2. **Documentos.** Entrada e saída são procuradas na pasta dos relatórios. A saída só é escolhida sozinha quando as Observações citam `NF` e o número da nota. No checklist, passe as páginas ou digite o número e selecione as do paciente. **Retirar página**, ou o X na lista das selecionadas, desfaz a escolha. No boleto, confira o arquivo ou escolha **Sem boleto** e informe os dados para pagamento, que vão na descrição do cartão e podem ser guardados para o fornecedor.
3. **Cartão no Trello.** Usa o modelo do quadro com OPME no nome, mesmo oculto da lista. Se não houver, a tela avisa e deixa escolher outro. Lista, título, descrição, vencimento e etiquetas podem ser alterados. O que já está na pasta é anexado; o que for salvo depois é anexado na hora.
4. **Assinaturas.** A nota vai para os três responsáveis e a entrada, para quem recebeu.

**Sincronizar tudo**, na tela do mês, busca no Autentique as versões assinadas das pastas em aberto, guarda a cópia na pasta do paciente, troca o anexo no cartão e marca os itens do checklist. **Sincronizar assinaturas** faz o mesmo para uma pasta.

**Registro anterior.** Se a nota já tem processo em outra pasta, envio para assinatura, cartão da Captura ou cartão aberto no quadro, o Fiora avisa e pergunta se deseja continuar. Nada é criado sem essa resposta.

## Leitura dos documentos

- **Nota:** chave, valores, vencimentos, paciente, data da cirurgia, aviso, atendimento e lotes, do texto do PDF. Nota digitalizada, sem texto, pede a chave digitada.
- **Boleto:** valor e vencimento pela linha digitável. O número no nome do arquivo (`pvNNNNN`) é do pedido do fornecedor, não da NF, e não serve para vincular.
- **Vínculo:** pelo número da nota, quando existe; depois por valor e vencimento únicos; e, havendo notas iguais, pela ordem. O vínculo pela ordem aparece marcado para conferência.
- **Entrada:** confere por número da NF e CNPJ, como na Captura.
- **Saída:** só confere quando o campo **Observação** do Documento de Saída por Setor traz `NF` e o número da nota, porque o mesmo paciente pode ter notas de mais de um procedimento. Valem `NF 24680`, `NF24680`, `NF: 24.680`, `NF-e nº 024680` e listas (`NF 24679, 24680`). Número sem `NF` ou fora das Observações não vale. Paciente, aviso, atendimento e lote aparecem só como apoio para quem escolhe o arquivo à mão.
- **Checklist:** é imagem. As páginas já usadas ficam lembradas neste navegador por código, sem nome de paciente.

## Reenvio da nota

Na etapa **Nota fiscal**, **Reenviar para assinatura** avisa que o documento já foi enviado, mostra a data e quantas pessoas assinaram, e pergunta se deseja continuar. Sem a confirmação, nada muda.

Ao continuar:

- O Fiora desconsidera o envio anterior, que fica só no histórico do registro criptografado. O processo volta a **Em andamento**.
- A cópia assinada anterior vai para `Substituídos`. No cartão, ela sai quando a nova versão entra. Se o item da nota estava marcado no checklist, é desmarcado; se o Trello recusar, a tela pede para desmarcar por lá.
- Se a pasta ainda tem a versão com os atestos sem assinatura, dá para enviá-la como está ou refazer os atestos. Se só havia a cópia assinada, posicione os atestos para gerar a nova versão.
- A nova versão é enviada da própria etapa, em **Enviar para assinatura**, ou da etapa Assinaturas.

O documento anterior **continua no Autentique**, com as assinaturas que recebeu. O Fiora não o exclui: faça isso no Autentique, para ninguém assinar a versão errada. Só a conta que enviou pode reenviar. Um envio que ficou sem confirmação também pode ser desconsiderado. O reenvio vale para a nota; a entrada continua com um envio só.

## Modelo do cartão

No Trello, **Ocultar da lista** arquiva o cartão modelo, mas ele continua sendo modelo. Quando nenhum modelo à vista tem OPME no nome, o Fiora procura entre os cartões arquivados do quadro, do mais novo para o mais antigo, e guarda o resultado por cinco minutos. A cópia sempre nasce na lista escolhida, à vista. A Captura continua usando só os modelos à vista.

## Dados e privacidade

- Os PDFs passam pela memória do servidor e não são guardados. Ficam na pasta da pessoa, no Autentique e no Trello.
- O andamento contém nome de paciente e dados bancários do fornecedor. Fica no cofre criptografado dos recibos de assinatura (`Autentique:StoragePath`, ver [Autentique](autentique.md)), fora do banco. Sem volume persistente, o andamento se perde a cada publicação. Não houve migration.
- Quem tem **Notas fiscais: Alterar** vê todos os processos.
- O endereço da página leva um código da pasta, nunca o nome do paciente. A chave de acesso não vai para o Trello.
- Sandbox e produção do Autentique têm registros separados.

## Implementação

| Área | Arquivos |
| --- | --- |
| API | `backend/Api/OpmeController.cs` ([contrato](api.md#notas-fiscais-de-opme)) |
| Serviços | `backend/Services/Opme/`: `OpmePdf` (leitura), `OpmeSlips` (vínculo), `OpmeService` (processo, cartão, anexos), `OpmeStore` (cofre) |
| Telas | `frontend/src/features/opme/`, com editor de atestos, envio e gravação reaproveitados de `features/capture/` |
| Testes | `OpmePdfTests.cs`, `OpmeServiceTests.cs`, `frontend/scripts/opme.test.mjs` e `frontend/tests/opme.spec.mjs`, só com dados sintéticos |

`npx playwright test opme` roda o fluxo no navegador com a API interceptada e pastas de teste. Com `OPME_SHOTS=<pasta>`, guarda capturas de cada tela.
