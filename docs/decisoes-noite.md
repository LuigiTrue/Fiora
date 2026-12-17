# Decisões da tarefa noturna

Registro das escolhas feitas sem consulta, conforme o [prompt](../PROMPT_FIORA_NOITE.md). Cada uma é reversível e indica o que precisa de validação.

## Execução

- **Branch.** O prompt pede `feat/bi-familias-ficha`; o ambiente desta sessão exige `claude/eloquent-goldberg-b4famq`. O trabalho fica nela, com o prompt incorporado por fast-forward da branch `prompt-noite`.
- **Skill Impeccable.** Não está instalada no Claude Code deste ambiente. Como prevê a `fiora-ui` (passo 10), o `SKILL.md` e as referências `operate`, `craft-floor`, `polish`, `shape`, `layout`, `colorize` e `audit` foram lidos como consulta, sem executar scripts. O modo é **Operate**: dashboard de trabalho, com precisão e contenção, e a identidade Terracota fixada vence os padrões genéricos da skill (serifa, bordas de 2 px e sombras rígidas são intencionais).
- **Fiora-Design ausente.** Vale `docs/design/DESIGN_SYSTEM.md` e `docs/design/references/`.
- **Testes de integração.** Rodados também contra um PostgreSQL local descartável, com dados sintéticos e o opt-in ligado só no terminal. A configuração padrão da suíte continua desligada.
