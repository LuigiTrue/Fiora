# Usuários e acesso

Cada usuário vê só os produtos direcionados a ele e faz só o que foi liberado. O administrador define isso em **Configurações → Usuários**.

## Regras

- **Estoques e tipos de produto** dizem o que a pessoa vê. Um produto aparece quando está **vinculado** a um estoque liberado **e** tem gravado um **tipo** liberado.
  - Vínculo é o de **Configurações → Estoques** (`item_stock_links`, mais o estoque padrão). Ter saldo no estoque não basta.
  - O tipo é o cadastrado no Fiora (`item_classifications`). O tipo sugerido, ainda não confirmado, não conta.
  - Produto sem tipo gravado ou sem estoque vinculado aparece só para administradores.
- **Funcionalidades** dizem o que ela faz, e valem igual para todos os estoques dela. Alterar exige consultar.
- **Tudo começa negado.** Usuário novo entra sem acesso. Estoque ou tipo novo não é liberado sozinho.
- **Administrador** tem acesso total. Pode haver mais de um; o último ativo não pode ser desativado nem rebaixado.
- Mudança de permissão, desativação e redefinição de senha valem na requisição seguinte.

### Acesso completo

É ter todos os estoques e todos os tipos liberados, inclusive os desativados. **Pedidos de compras** só funciona para quem tem acesso completo, porque o cálculo junta o hospital inteiro. A funcionalidade pode ficar marcada antes disso, mas só vale quando o acesso se completa.

Cadastrar um estoque ou um tipo tira o acesso completo de quem não é administrador, até alguém liberar o novo.

O que vale para todos os setores também pede acesso completo para alterar: tipos, espécies e grupos, carrinhos e maletas, e limites de alerta. Criar tipo é só do administrador, porque o tipo define quem vê o produto.

### Produto que também está em outro estoque

Quando um produto liberado também está vinculado a um estoque não liberado, ou tem saldo nele:

- o saldo soma só os estoques liberados, e a tela avisa que é parcial;
- o consumo é o do hospital inteiro, com aviso, porque o relatório diário não separa por estoque;
- cobertura, ruptura prevista e sugestões ficam indisponíveis;
- estoque padrão ou mínimo gravado no estoque oculto não aparece, e fica como está quando a pessoa salva o produto.

Em transferências e na Reposição, o estoque não liberado pode aparecer só pelo nome.

## Funcionalidades

| Área | Consultar | Alterar |
| --- | --- | --- |
| Visão geral | `OverviewView` | |
| Itens em estoque e ficha | `StockView` | `StockEdit`: vincular famílias |
| Análise de estoque | `AnalysisView` | `AnalysisEdit`: retirar e devolver críticos |
| Criticidade XYZ | `CriticalityView` | `CriticalityEdit` |
| Reposição | `ReplenishmentView` | `ReplenishmentEdit`: registrar separações |
| Contagens | `CountsView` | `CountsEdit` |
| Pedidos de compras (acesso completo) | `PurchasingView` | `PurchasingEdit`: criar, ajustar, apagar e desvincular SC (vincular pede também `SolicitationsEdit`) · `PurchasingApprove`: concluir a revisão |
| Solicitações e entregas | `SolicitationsView` | `SolicitationsEdit` |
| Notas fiscais | `InvoicesView` | `InvoicesEdit`: captura, OPME, assinaturas, documentos, produtos e pagamento |
| Atualização de dados | `ImportsView` | `ImportsEdit` |
| Cadastros | `CatalogView` | `CatalogEdit` |

A lista fica em `backend/Data/FeatureCatalog.cs`. Conexões (Google Drive, Trello, signatários padrão) e usuários são só do administrador. A permissão de cada rota está em [contratos HTTP](api.md).

## Contas e senhas

- Hash **bcrypt**, custo 12. Hash antigo do Identity continua aceito e vira bcrypt na próxima entrada da pessoa.
- Senha com 8 caracteres ou mais, maiúscula, minúscula, número e símbolo.
- Usuário novo ou com senha redefinida recebe uma **senha provisória**, mostrada uma única vez ao administrador. Até trocá-la, a API só aceita a troca e a saída.
- Cinco erros seguidos bloqueiam a conta por 15 minutos. Há também um limite de tentativas por minuto por endereço de rede (429).
- A sessão dura oito horas e se renova com o uso. Trocar a senha encerra as outras sessões.
- Usuário não é excluído, só desativado, para preservar o histórico. O nome de usuário não muda depois de criado.

### Primeiro administrador

O comando de publicação (`--migrate`) cria o administrador com a senha de `IdentitySeed__AdminPassword`, que precisa ser trocada na primeira entrada. Não há senha padrão: sem a variável, nada é criado. Havendo administrador ativo, o comando não muda ninguém.

Para recuperar o acesso, defina `IdentitySeed__ResetPassword=true` e a senha nova em `IdentitySeed__AdminPassword`, publique e **remova a variável em seguida**. A conta volta ativa, como administradora e com senha provisória.

## Auditoria

`access_audits` guarda quem fez, em qual usuário, a ação, o valor anterior, o novo e a hora: criação, edição, mudança de permissão, desativação, reativação, redefinição e troca de senha. A senha nunca é gravada. A consulta fica em **Configurações → Usuários → Histórico**.

## Como o filtro funciona

O ponto único é `AppDbContext`: cada tabela com produto ou estoque tem um filtro global do EF Core, definido em `backend/Data/AppDbContext.Access.cs` a partir do `AccessScope` da requisição. Todo serviço que consulta pelo contexto já recebe só o permitido, e a gravação de algo fora do acesso é recusada antes de chegar ao banco.

- `AccessScopeLoader` monta o escopo a cada requisição, lendo as permissões no banco. Nada fica no cookie.
- `/api` começa negada. `[Requires(Feature…)]`, `[CompleteAccess]` e `[AdminOnly]` abrem cada rota; rota sem atributo falha no teste `AccessRouteTests`.
- Fora de uma requisição (rotinas automáticas, migrations), o escopo é o do sistema, sem filtro.
- SQL escrito à mão e `IgnoreQueryFilters` não passam pelo filtro. Quem precisar deles confere o acesso no próprio serviço e explica o motivo.

### Consultas sem o filtro de produto

| Onde | Por quê |
| --- | --- |
| Pedidos de compras e gravação dos cadastros comuns | Exigem acesso completo; o cálculo e a checagem de uso olham o hospital inteiro |
| Leitura e gravação de relatórios importados | O arquivo vale para todos os estoques. O que volta para a tela é filtrado, com a contagem dos produtos fora do acesso |
| Leitura das SCs e conferência com as notas | A SC é lida inteira; cada pessoa vê só os próprios itens, e uma SC com itens de fora não pode ser encerrada por ela |
| Notas fiscais e documentos (PDF, XML, pastas do Drive, cartões do Trello) | A nota não é ligada a estoque nem a tipo. Quem tem Notas fiscais vê todas. O Registro de Produtos dentro da nota é filtrado |
| Datas de atualização, IPCA e calendário de importações | Não trazem dado de produto |
| Usuários e auditoria | Só administrador |

Com o 998 fora do acesso, a Reposição oferece o saldo do 1059 inteiro ao 997, porque a parte do 998 não é calculada.

## Migração dos usuários existentes

`AddUserAccess` cria as tabelas e colunas. `GrantExistingUsers` só insere permissões; não altera contas, senhas nem perfis:

| Perfil antigo | Recebe |
| --- | --- |
| Admin | Continua administrador |
| Farmacia | Todas as 22 funcionalidades, todos os estoques e todos os tipos |
| Almoxarifado | O mesmo, sem definir a criticidade XYZ |
| Consulta | As consultas, sem Notas fiscais; deixa de importar o espelho de estoque |
| Sem perfil | Nada, como antes |

Os perfis Farmacia, Almoxarifado e Consulta continuam gravados, mas não decidem mais nada.

**Antes de publicar:** produto sem tipo gravado ou sem estoque vinculado some para quem não é administrador. A aba Usuários mostra quantos são e leva à lista a confirmar.

**Voltar à versão anterior:** as migrations podem ser desfeitas, mas quem já entrou na versão nova terá hash bcrypt, que a versão antiga não lê, e precisará redefinir a senha.
