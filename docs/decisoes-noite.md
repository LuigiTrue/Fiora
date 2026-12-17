# Decisões da tarefa noturna

Registro das escolhas feitas sem consulta, conforme o [prompt](../PROMPT_FIORA_NOITE.md). Cada uma é reversível e indica o que precisa de validação.

## Execução

- **Branch.** O prompt pede `feat/bi-familias-ficha`; o ambiente desta sessão exige `claude/eloquent-goldberg-b4famq`. O trabalho fica nela, com o prompt incorporado por fast-forward da branch `prompt-noite`.
- **Skill Impeccable.** Não está instalada no Claude Code deste ambiente. Como prevê a `fiora-ui` (passo 10), o `SKILL.md` e as referências `operate`, `craft-floor`, `polish`, `shape`, `layout`, `colorize` e `audit` foram lidos como consulta, sem executar scripts. O modo é **Operate**: dashboard de trabalho, com precisão e contenção, e a identidade Terracota fixada vence os padrões genéricos da skill (serifa, bordas de 2 px e sombras rígidas são intencionais).
- **Fiora-Design ausente.** Vale `docs/design/DESIGN_SYSTEM.md` e `docs/design/references/`.
- **Testes de integração.** Rodados também contra um PostgreSQL local descartável, com dados sintéticos e o opt-in ligado só no terminal. A configuração padrão da suíte continua desligada.

## Fase 1 — Famílias Mestre/Filho

- **Tabela própria.** O vínculo fica em `item_family_links` (filho, mestre, situação, sugestão, autor e data), com chave filho+mestre e índice único filtrado para um só mestre confirmado por filho. `items` não muda, e a migration `LinkProductFamilies` é aditiva. Reverter é remover a tabela.
- **Só decisões são gravadas.** As sugestões são recalculadas a cada leitura; confirmar grava `Confirmed`, recusar ou desfazer grava `Rejected` (o par não volta a ser sugerido). Desfazer não apaga o histórico de quem decidiu.
- **Unidade incompatível nunca vincula**, nem no vínculo manual: somar AMP com CX misturaria quantidades. Também não há cadeia (mestre que é filho, filho que é mestre) nem filho em duas famílias.
- **Dose em três dimensões.** A primeira versão aceitava "15 mg/3 mL" como irmão de "10 mg/2 mL" pela concentração em comum. A regra final confere quantidade, volume e concentração separadamente e completa o trio quando a descrição traz duas partes ("5 mg/mL 2 mL" = 10 mg/2 mL). Mestre com dose exige ao menos uma dimensão em comum; filho sem dose não é sugerido.
- **Forma em duas classes.** Embalagem (AMP, FA, FR, BOLSA, ENV) não contradiz forma farmacêutica (INJ, SOL, CP…): "ampola" não conflita com "injetável", mas a sugestão fica de confiança média com "forma a conferir".
- **"(M)" também é tamanho médio.** Filho com tamanho (P, M, G, GG…) não é sugerido para um mestre sem tamanho, para que "LUVA PROCEDIMENTO (M)" não junte luvas P, M e G.
- **Físico no filho.** Reposição do Operacional, composição de carrinhos, lotes, validade, contagens e notas continuam por filho. `StockTransferQueryService` (lista por lote, sem rota exposta) continua físico; as sugestões de transferência por mestre entram no dashboard (Fase 3).
- **Pedidos antigos.** Pedidos criados antes do vínculo podem manter linhas de filhos, que ficam sem consumo ao recalcular. Pedidos novos já nascem sem filhos.
- **Criticidade XYZ só no mestre.** A fila esconde filhos e a gravação num filho é recusada com mensagem que nomeia o mestre (400), em vez de redirecionar sem avisar.
- **Crítico em 15 dias.** `StockRules.CriticalCoverageDays = 15` substitui o `CriticalDays = 7` do painel legado e é o único lugar a mudar. A faixa de perigo (< 7 dias) é `StockRules.UrgentCoverageDays`.
- **Tipos do frontend.** Gerar `schema.d.ts` inteiro com `npm run api:types` reescreve 1.400 linhas e quebra o typecheck: a versão versionada não corresponde à geração atual (o arquivo já estava defasado). Para não misturar escopos, os caminhos e schemas novos foram copiados da geração (API rodando em Development sem banco real) para o arquivo versionado, sem tocar no restante. Regerar o arquivo inteiro fica como pendência para quem cuida dos contratos.

## Fase 2 — Formatação numérica

- **Um só módulo.** `frontend/src/lib/format.ts` concentra quantidade, média, dinheiro, dinheiro compacto, dias, percentual e contagem. `brl` e `qty` continuam com esses nomes (reexportados por `features/stock/presentation.tsx`) para não reescrever cerca de cem chamadas; a implementação é a do módulo. Nenhuma precisão do backend ou do banco mudou.
- **Quantidade.** Unidade contável (UN, AMP, FR, CP, CX…) aparece inteira a partir de 1; abaixo de 1 mantém 1 casa, para que 0,4 CX não vire "0". Demais unidades: até 1 casa.
- **Dinheiro.** Sempre 2 casas. Exceção: preço unitário positivo abaixo de meio centavo mostra 2 algarismos significativos (R$ 0,0045), porque "R$ 0,00" esconderia um preço que existe. A prévia do relatório financeiro passou de 6 para 2 casas na tela; o valor gravado continua com 6.
- **Dias de cobertura truncados.** 14,6 dias aparece como "14 dias": arredondar para "15 dias" mostraria na tabela de críticos (< 15) um número igual ao limite.
- **Datas fora do escopo.** Os formatadores de data e hora não mudaram.

## Fase 3 — Dashboard de BI do Início

- **Um endpoint, cálculo no servidor.** `GET /api/inicio/painel` (`HomeDashboardService`) devolve KPIs, os quatro blocos e as regras usadas, numa transação de leitura repetível. O cálculo é puro (`Build` e `Project`), testado sem banco. O frontend só filtra, pagina e exporta o que recebeu. Regras completas em [dashboard de BI](dashboard-bi.md).
- **Estoque utilizável.** Lotes com validade a partir de hoje nos estoques que contam no pedido de compras (`PurchaseScope`). Setores, carrinhos e lotes vencidos não sustentam a cobertura.
- **Média de 90 dias por dia coberto.** Divide pela quantidade de datas importadas na janela (dia sem linha do produto conta como zero). Com menos de 30 dias de diário, usa os últimos 6 meses fechados e marca a linha. A média de 30 dias só entra com 15 dias de registro.
- **Ruptura conservadora.** Projeção diária FEFO por 180 dias com o maior entre as médias de 30 e de 90 dias: o histórico começa em 2026 e não sustenta sazonalidade, e subestimar a ruptura custa mais que antecipar uma compra. Pedido com entrega vencida não entra (aparece como "com entrega vencida"); pedido no prazo entra na data prevista. Crítico não se repete no bloco de ruptura. A janela do mês é `dias ÷ 30 + 1`, limitada a 6.
- **Baixo giro em todos os locais.** Diferente da cobertura (só estoques do pedido), o saldo parado soma todos os locais com lote válido, porque é dinheiro parado onde quer que esteja. O valor usa o preço de cada filho; falta de preço deixa o valor parcial (ou nulo), nunca zero. O alerta de validade olha 90 dias.
- **Transferência: uma regra por produto.** Prioridade controlado → abastecimento direto no 997 → consumo concentrado (90% em 6 meses) → tipo do produto. A origem é cada estoque do pedido com saldo que não é o destino. Setor sem estoque correspondente não gera sugestão. `StockTransferQueryService` (lista física por lote) continua sem rota e sem mudança.
- **Unidade divergente fica fora.** Se a unidade do relatório de consumo de algum membro difere da do mestre, o produto sai de críticos e ruptura e entra na contagem do aviso do topo, em vez de mostrar cobertura com unidades misturadas.
- **Consumo por setor passa a ser gravado.** Tabela `sector_consumptions` (migration aditiva `PersistSectorConsumption`), preenchida na confirmação do R_SAI_SETOR_ESP_CONSO e substituída por competência na mesma transação. Os meses já importados não têm o dado: a regra de consumo concentrado só funciona depois de reimportar o relatório financeiro, e a tela avisa enquanto não houver período. Reverter é remover a tabela.
- **O que saiu do Início.** Consumo valorizado e histórico já existiam na Análise (aba Consumo); a acurácia também, com mais detalhe (aba Acurácia), então não houve mudança de lugar. A grade "Estoque por item e local" não existia em outra tela e foi para a nova aba **Cobertura por local** da Análise, com a competência da curva ABC. A aba **Transferências**, que dizia "indisponível", passou a mostrar as sugestões do painel.
- **Link para a ficha.** O nome do produto ainda não é link: a rota da ficha nasce na Fase 4, e o link entra em `ItemName`, valendo para todas as tabelas de uma vez.
- **Componentes.** Extensões opcionais e compatíveis: `StatCard` ganhou `href`, `unit` e `tone` (o cartão vira atalho para o bloco); `SectionPanel` ganhou `id` (região nomeada e título que recebe foco); `Table` ganhou `numeric` (colunas à direita). Componente novo: `components/shared/BarList` (barras de uma série com valor na ponta e filtro opcional por linha). Todos no catálogo `/design-system`.
- **Sem token novo.** As barras usam `--chart-1` (primária); as faixas de cobertura usam os tokens de status com ícone diferente, legenda e texto para leitor de tela, nunca só cor. Como nada foi estendido, não há proposta em `SUGESTOES_DESIGN.md` (o Fiora-Design também não está neste ambiente).
- **PDF exportado em Terracota.** O cabeçalho da tabela no PDF usava o azul-petróleo da identidade anterior; o exportador genérico (`exportTable`, extraído de `exportGrid.ts`) usa a primária `#853D29`. A grade antiga continua usando o mesmo exportador.
- **Impeccable × identidade.** A skill desaconselha sobretítulo e sombra rígida; os dois são da identidade Terracota e ficaram. Títulos dos blocos são perguntas, sem números de seção.
- **Microcopy.** Sem humor em críticos, ruptura, valores e acesso (regra da skill de microcopy). "Aiiiim luiginho" só no erro de carregamento e no erro de exportação.
- **Filtro numérico pt-BR.** "1.000" é mil (ponto seguido de três dígitos é milhar), "1.500,50" e "1500.5" também funcionam; valor inválido avisa e o filtro fica de fora.
- **Baselines visuais não atualizadas.** As capturas `dashboard-*.png` mudam de propósito e aguardam aceite. `library.png` e as do dashboard já falhavam no commit anterior neste ambiente (conferido num worktree do HEAD): o Chromium disponível aqui não é o do Playwright 1.66 fixado no projeto. Os testes rodaram com uma configuração temporária fora do repositório que aponta para o Chromium pré-instalado. As asserções de estrutura do `visual.spec.mjs` foram trocadas para o novo Início e ganharam um teste de atalhos e filtros.
- **Tipos.** O OpenAPI perde o nulo do enum opcional (`xyz`); o cliente `api/dashboard.ts` declara o campo como anulável.
