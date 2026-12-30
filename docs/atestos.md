# Atestos e recebimento no Fiora

Os atestos ficam na etapa 1 de **Operações → Captura de Notas Fiscais**, na rota `/NotasFiscais/Captura`. O [guia do operador](guia.md#atestos-e-recebimento) descreve a sequência. Não houve mudança de API, banco, configuração do Portal Danfe ou hospedagem nesta etapa.

## Arquivos da implementação

| Caminho | Responsabilidade |
| --- | --- |
| `frontend/src/features/capture/workflow.ts` | Contexto da nota, estados, abertura do editor, confirmação, falha e transição para a prévia |
| `frontend/src/features/capture/resume.ts` | Retomada pela subpasta da nota |
| `frontend/src/features/capture/Processing.tsx` e `processing.css` | Indicador das cinco etapas e bloqueio modal com indicação da tarefa em andamento |
| `frontend/src/features/capture/attestation/Editor.tsx`, `PageView.tsx` e `editor.css` | Dialog shadcn/ui, página visível, campos, controles, histórico e feedback |
| `frontend/src/features/capture/attestation/layout.ts` e `pdf.ts` | Proporções, disposições, validação, assinatura, renderização e gravação do PDF em memória |
| `frontend/src/features/capture/attestation/assets/atesto.jpg` e `recebimento.jpg` | Modelos institucionais extraídos do anexo |
| `frontend/src/features/capture/CapturePage.tsx`, `CaptureResult.tsx`, `documents.ts` e `storage.ts` | Alterações na captura existente, visualização, ZIP e persistência verificada |
| `frontend/package.json` e `package-lock.json` | Inclusão de pdfjs-dist 5.7.284 (Apache 2.0) e pdf-lib 1.17.1 (MIT) |
| `frontend/scripts/attestation.test.mjs` e `capture.test.mjs` | Testes novos de geometria e extensão dos testes de gravação |
| `docs/atestos.md`, `guia.md`, `arquitetura.md` e `captura-nfe.md` | Relatório, instruções e referências do módulo |

O jsPDF já usado para relatórios não oferece a edição necessária de páginas preexistentes. O PDF.js renderiza uma cópia do documento com worker distribuído pelo Fiora. O pdf-lib incorpora os JPEGs ao confirmar. Eventos de ponteiro com captura, teclado e controle de largura atendem à interação sem React-RND. O ZIP reutiliza fflate.

## Origem e fidelidade dos modelos

O anexo recebido foi **Folha de atesto.pdf**, de uma página. O arquivo citado como **NOTA FISCAL 2849 - ATESTOS CONFERIDOS.pdf** não estava disponível para comparação direta. A folha fornecida contém as três ocorrências. A extração local com `pdfimages -j` recuperou os JPEGs embutidos, sem redesenho, recorte ou recompressão. As duas ocorrências do atesto eram idênticas. O editor e o gerador usam os mesmos dois arquivos. Os hashes SHA-256 dos arquivos, das imagens extraídas do anexo e das imagens extraídas do resultado coincidiram.

| Modelo | Tamanho nativo | Área útil interna em pixels do modelo, na ordem X, Y, largura, altura |
| --- | --- | --- |
| Atesto | 364 × 170 | 12, 55, 340, 74 |
| Recebido em | 282 × 120 | 9, 23, 264, 89 |

## Coordenadas e confirmação

O modelo usa pontos da página visível na escala 1 do PDF.js, origem no canto superior esquerdo, X para a direita, Y para baixo e páginas numeradas desde 1. O zoom só afeta a apresentação. Cada movimento converte a distância da tela pela razão entre largura do modelo e largura exibida. A imagem mantém sua proporção.

Para cada campo, a geração converte o canto inferior esquerdo da imagem pela inversa do viewport com `convertToPdfPoint(x, y + altura)`. Isso considera recorte deslocado, orientação e origem do PDF. A largura e a altura são divididas por UserUnit e a rotação da página é compensada na imagem. A folha opcional tem o tamanho visível da última página e rotação zero. Apenas a prévia usa canvas. O PDF gerado mantém o conteúdo das páginas e o texto selecionável.

O resultado em `processed.regions` inclui ATESTO_1, ATESTO_2 e RECEBIMENTO, tipo, página, retângulo externo, dimensões, rotação, sistema e retângulo interno `signature`. A área útil acompanha o fator de escala da imagem e recebe o deslocamento do campo. A [integração com o Autentique](autentique.md) reserva **96 × 36 pontos** de área interna mínima para a assinatura e a data centralizada abaixo dela. Esse limite é calculado pelo Fiora para as dimensões de referência adotadas.

A geração depende da confirmação, dos três campos válidos, sem sobreposição e dentro dos limites. O operador deve conferir a legibilidade fiscal. Não há OCR, leitura de espaços livres, assinatura ou validação de autenticidade. Uma assinatura digital preexistente no original não tem validade garantida na cópia modificada.

## Gravação, interrupção e próximas etapas

O editor abre pelo botão **Posicionar atestos** da etapa 1, com os documentos em memória. Funciona com o PDF do Portal ou com o arquivo escolhido pela pessoa. Depois do envio, os atestos não mudam mais. O modal de operação bloqueia repetição, Escape e clique externo, indica a tarefa real e libera os controles após erro ou tempo limite. O prazo do fluxo é de 60 segundos por operação. O desenho da página tem prazo próprio de 30 segundos e opção de tentar novamente.

Na confirmação, o Fiora confere a permissão, verifica o XML existente e grava `FORNECEDOR NUMERO.pdf` com atestos e `FORNECEDOR NUMERO.xml` na pasta escolhida. Arquivos idênticos são reaproveitados e a substituição de conteúdo diferente exige autorização. O sucesso depende da releitura do arquivo. O envio fica na etapa 2 e a prévia, no botão **Ver PDF**. As preferências do navegador podem bloquear a aba ou forçar download. **Visualizar atestos** permanece disponível.

Cancelar mantém o rascunho em memória até trocar o resultado ou sair. A retomada pela pasta exige acesso direto e um único par de arquivos de mesmo nome, PDF legível e XML de NF-e com metadados compatíveis. Ela não consulta a situação atual nem autentica o vínculo entre os arquivos locais. Ao reabrir, o Fiora recupera e valida as posições armazenadas no PDF com atestos. PDFs antigos sem essas posições abrem no editor. A opção de última disposição utiliza apenas geometria relativa por usuário no armazenamento local, para páginas originais compatíveis. O IndexedDB mantém a referência de destino da captura. Não há persistência adicional de documentos ou chaves fiscais no servidor ou no armazenamento de preferências.

No Firefox, o editor usa os originais em memória e inicia os downloads do PDF com atestos e do XML ao confirmar. Confira o arquivo em Downloads. A verificação de gravação e a retomada pela pasta exigem acesso direto ao diretório.

O contexto compartilhado guarda chave, metadados, informações complementares do XML, espaço para cotação, bytes, pasta, posições e estado, erro e identificador externo por etapa. O coordenador separa o editor do armazenamento e da transição temporária de prévia. O [envio para assinatura](autentique.md) substituiu a transição temporária. Cotações e card permanecem indisponíveis.

## Validação local

- TypeScript e build de produção com `npm run build` em cópia sincronizada do frontend. Os 12 testes de `node --test scripts/*.test.mjs` passaram.
- Playwright com Chromium, incluindo o MCP, na rota da captura. Respostas de sessão e API interceptadas com dados sintéticos. Nenhuma nota real foi enviada. O seletor de diretório foi substituído por um diretório privado do navegador (OPFS) com leitura e gravação reais. A janela nativa de permissões e as políticas do computador do hospital permanecem para homologação.
- Verificados abertura automática, uma e múltiplas páginas, arraste, alças, zoom, troca de páginas, disposições, desfazer e refazer, cancelamento e retomada, inclusão e remoção da folha. A retomada do diretório não fez nova consulta.
- PDFs sintéticos com rotações de 0°, 90°, 180° e 270°, incluindo recorte deslocado. Conferidos metadados, regiões internas, conteúdo textual, imagens e correspondência visual com o PDF renderizado fora do editor. Um teste com quatro páginas gerou cinco após a inclusão explícita da folha.
- Falha simulada na escrita, recuperação dos controles, autorização para substituir arquivo incompleto, nova tentativa e abertura como `application/pdf`. Originais comparados byte a byte. O ZIP alternativo foi aberto e os três caminhos foram conferidos.
- Evidências locais em `artifacts/atestados/` com `single-editor.png` e `multi-editor.png` em 1360 × 880, `mobile.png` em 390 × 844 e `multi-render.png` para comparação. Os testes usaram o tema claro institucional.

## Desempenho do editor

A [auditoria de desempenho](desempenho-atestos.md) detalha o perfil de abertura, edição e geração, a vida útil dos recursos e os testes com documentos sintéticos. O desenho da página fica em `PdfCanvas`. A conversão de coordenadas continua em `pdf.ts`. A gravação com pdf-lib usa `print.ts` e `print.worker.ts`. O teste de navegador fica em `frontend/scripts/attestation.browser.js`.
