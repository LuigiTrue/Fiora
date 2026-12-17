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
