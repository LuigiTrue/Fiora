# Desempenho dos atestos no Fiora Vital

Auditoria local de 12/12/2026 na rota `/NotasFiscais/Captura`. O principal custo da interação vinha da prévia dos campos em React. O PDF.js já desenhava apenas a página ativa e usava um worker. Em ambas as versões, mover e redimensionar os campos preservou o desenho da página.

## Como foi medido

Playwright com Chromium 159 headless no Linux, janela de 1360 × 880, movimento reduzido, GPU e WebGL desabilitados, dois processadores lógicos disponíveis ao navegador. Foram usados pacotes de produção do Vite servidos localmente. O pacote anterior correspondia à cópia local com fontes e lockfile conferidos. A compilação e a tipagem foram feitas em cópia sincronizada, com as dependências locais. A máquina apresentou falhas intermitentes de processos, inclusive do Node e do Chromium. As tabelas usam execuções completas e as mesmas entradas. Carga concorrente, coleta de lixo e instrumentação afetam os tempos. As contagens e a comparação de bytes são as evidências mais robustas.

Cada versão abriu dez notas diferentes em sequência na mesma aba, alternando 1, 4 e 24 páginas. Os arquivos de 24 páginas tinham cerca de 2,11 MB, incluindo um anexo binário sintético de 2 MiB para exercitar a transferência e a cópia. As páginas continham texto e linhas. Não houve teste com digitalizações complexas. Sessão, CSRF, registro e captura foram interceptados. O seletor apontou para o sistema de arquivos privado do navegador (OPFS), com gravação e releitura reais. Cada ciclo arrastou o Atesto 1 em 24 passos, redimensionou pela alça sudeste em 16 passos e cancelou o editor. A primeira nota também passou por desfazer e refazer.

| Medida local | Antes | Depois |
| --- | ---: | ---: |
| Abertura até os campos no DOM, mediana em 10 notas | 1.384 ms | 1.018 ms |
| Abertura de 1 ou 4 páginas, mediana em 7 notas | 1.133 ms | 887 ms |
| Abertura de 24 páginas, mediana em 3 notas | 3.035 ms | 1.110 ms |
| Tempo de tarefas na thread principal durante abertura, mediana | 684 ms | 500 ms |
| Maior tarefa longa registrada na abertura | 912 ms | 202 ms |
| Commits React do app durante os dois gestos, mediana | 45 | 4 |
| Recálculos de layout durante os gestos, mediana | 42 | 18 |
| Execução de JavaScript durante a edição, mediana | 85,2 ms | 47,2 ms |
| Tempo de tarefas na thread principal durante a edição, mediana | 810 ms | 582 ms |
| Mediana por nota do intervalo entre pointermove e alteração do estilo | 8,25 ms | 0,60 ms |
| Mediana dos percentis 95 por nota do mesmo intervalo | 19,0 ms | 2,9 ms |
| Inicializações do contexto do canvas do DANFE por abertura | 1 | 1 |
| Novas inicializações durante os gestos, em 400 eventos por versão | 0 | 0 |
| Requisições à API por captura / durante os gestos | 4 / 0 | 4 / 0 |

O cronômetro começou no envio do formulário e terminou quando o primeiro campo entrou no DOM. A leitura de tarefas inclui também 150 ms de estabilização na abertura e 60 ms após a edição. O Chrome DevTools Protocol forneceu TaskDuration, ScriptDuration e LayoutCount. O hook de inspeção React contou commits de toda a raiz. Um MutationObserver registrou as alterações de estilo e um PerformanceObserver registrou tarefas longas. A latência até o DOM exclui composição e exibição física. Não foram medidos INP de usuários, percentual de CPU, consumo energético ou CPU dos workers.

## Mudanças e contrapartidas

- **Campos.** `PageView.tsx` guardava a prévia no estado por evento. Agora mantém a posição em uma referência, agenda no máximo um quadro e move o elemento com translate. A alça altera as dimensões sem escalar os controles. A soltura recalcula a geometria a partir da posição inicial e do último evento, mesmo se ainda existir um quadro pendente. Cancelar e perder a captura descartam a prévia. O histórico continua recebendo uma edição por gesto. O teclado e o controle de largura mantêm a semântica anterior.
- **Canvas.** `PdfCanvas` é memoizado e independente dos campos. O zoom só exige novo desenho quando altera a escala efetiva do bitmap. A troca de página cancela a tarefa, libera o canvas e solicita a limpeza da página. O documento é destruído no fechamento. O editor ainda lê as medidas de todas as páginas para transferência e retomada da disposição. Uma experiência com lotes de oito páginas não mostrou ganho consistente e foi retirada.
- **Recepção e conferência.** Em seis medições isoladas com 2,11 MB, `Uint8Array.from(atob(...), callback)` levou de 477 a 990 ms. A conversão nativa com `fromBase64` levou de 7,5 a 8,8 ms. O caminho de compatibilidade com vetor pré-alocado levou de 35 a 47 ms. Na verificação byte a byte, trocar `every` por laço com saída antecipada reduziu o intervalo de 62–116 ms para 6–12 ms. Foram preservadas as verificações dos originais, do arquivo gravado e a autorização de substituição.
- **Geração.** O PDF.js continua convertendo os campos em pontos do PDF. Um worker dedicado executa o pdf-lib, devolve o buffer por transferência e termina no sucesso, erro ou cancelamento. Os originais permanecem disponíveis para a conferência. Se o navegador recusar a construção do worker, o caminho local executa a mesma função. O worker de geração adiciona um arquivo de 429 kB antes da compressão. O módulo alternativo é carregado sob demanda.
- **Custo da geração.** Em quatro chamadas por versão, alternadas na mesma página de teste isolada, a mediana para gerar o arquivo de 24 páginas passou de **159 para 506 ms**. A geração anterior produziu quatro tarefas longas de 64 a 164 ms na thread principal e a nova produziu zero. O worker tem custo de inicialização e cópia a cada confirmação. Foi mantido para liberar a interface durante a operação. Esses tempos excluem gravação e envio.
- **Prévias.** Resultado e assinatura compartilham a mesma URL do PDF processado. A troca ou remoção dos dados revoga a URL. Com a assinatura aberta, foram verificados três links para duas URLs distintas, uma por documento. Links temporários de download continuam sendo revogados em 60 segundos para permitir o início da transferência. Downloads em série podem reter Blobs nesse intervalo.

## Memória

Após fechar cada editor, houve uma espera de 170 ms e coleta forçada via CDP. O resultado da nota corrente e seu rascunho continuaram disponíveis para retomada.

| Medida em MB decimais | Antes | Depois |
| --- | ---: | ---: |
| Heap JS após a primeira nota | 6,47 | 6,47 |
| Heap JS após a décima nota | 7,56 | 7,54 |
| Armazenamento externo informado pelo V8 após a última nota grande | 3,66 | 3,66 |
| Mesmo indicador após voltar à nota de uma página | 1,55 | 1,55 |

Nos vinte fechamentos sobraram zero workers, zero canvases do editor no DOM e uma URL para o original corrente por ciclo. O armazenamento externo recuou quando a nota grande foi substituída. O heap cresceu cerca de 1,1 MB nas duas versões. A amostra não estabelece um platô nem exclui vazamentos de longo prazo. Não houve redução relevante comprovada do heap. O perfil não mede RSS total, memória gráfica, pico de alocação da geração ou processos de outras abas.

## Backend e hospedagem

O serviço `PortalDanfeService.CaptureAsync` foi executado em .NET 8 Release com um handler HTTP em memória, a validação real de XML e PDF via PdfPig e sem consulta externa. Foram quatro aquecimentos e 21 medições por arquivo. A serialização foi medida separadamente para Stream.Null. Alocações são bytes gerenciados alocados durante a captura, sem a serialização de saída. O backend ficou inalterado e há uma única referência local para ambas as versões.

| Páginas | PDF | Captura e validação, mediana | Alocação mediana | Serialização, mediana |
| --- | ---: | ---: | ---: | ---: |
| 1 | 1.162 B | 7,52 ms | 115.472 B | 0,14 ms |
| 4 | 2.733 B | 9,02 ms | 167.048 B | 0,13 ms |
| 24 | 2.111.272 B | 67,66 ms | 5.426.200 B | 12,07 ms |

O JSON sintético de entrada do Portal teve 2.815.471 bytes para o PDF maior, incluindo Base64, XML e metadados. O contrato de saída também usa Base64. Há custo de transferência e de buffers simultâneos sob concorrência. A API aplica HTTPS, autorização, validações e resposta sem cache. O cliente consulta o registro existente e faz a captura quando necessária, com um token CSRF atual para cada POST. A retomada do rascunho dispensou nova captura. A geração permanece no cliente e o envio de assinatura é uma operação multipart explícita.

O cliente HTTP do Portal tem limite de 20 MiB para a resposta e tempo limite de 30 s. O coordenador local usa 60 s por operação e o desenho da página usa 30 s. Não foram medidos o Portal Danfe real, Autentique, rede do hospital, tráfego comprimido, permissões nativas, concorrência ou recursos do serviço Render. Não há evidência para atribuir a lentidão à hospedagem nem para mudar a API, o banco ou o armazenamento.

## Regressão

- Verificação TypeScript, build Vite e 19 testes Node. Os 13 testes de PortalDanfeTests passaram com os binários locais existentes. Não foi executada a suíte PostgreSQL.
- Com o Vite local na porta 5173, execute [attestation.browser.js](../frontend/scripts/attestation.browser.js) em browser_run_code_unsafe do Playwright MCP. O teste usa contexto descartável e API simulada. Conferiu arraste, alça, histórico, cancelamento, retomada, confirmação, URLs, workers e duas capturas para duas notas.
- No MCP também foram verificados teclado, cancelamento de ponteiro, zoom, navegação, inclusão e remoção de folha. Capturas em 1360 × 880 e 390 × 844, sem transbordamento horizontal no celular. O SHA-256 do PDF gerado foi idêntico antes e depois no documento de 24 páginas, nas rotações 90°, 180° e 270° e na folha extra a 0°. As regiões também coincidiram nos testes de rotação e folha extra.
- Evidências locais em `artifacts/desempenho-atestos/`, com os registros por ciclo, referência do backend e capturas de tela sintéticas. Os artefatos ficam fora do Git.
