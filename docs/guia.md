# Guia de desenvolvimento e hospedagem

## O que executar

No desenvolvimento, há dois processos. A API C# escuta na porta 5197. O Vite serve o React na porta 5173 e encaminha `/api` à API. Abra o endereço do Vite para usar a aplicação. Na publicação, um único processo ASP.NET Core serve tudo.

## Ferramentas

Use Git, SDK .NET 8 com ASP.NET Core 8, Node.js 24 LTS com npm e, para a imagem, Docker Engine com o comando `docker`. O destino do projeto é `net8.0`. Um SDK mais recente também pode compilar o projeto, mas é necessário ter o runtime ASP.NET Core 8 para executá-lo. O TypeScript e o Vite são instalados localmente pelo npm. VS Code é opcional.

No Ubuntu 24.04, o SDK pode ser instalado com `sudo apt update` e `sudo apt install dotnet-sdk-8.0 git`. Se já usa nvm, instale o Node com `nvm install 24` e selecione-o com `nvm use 24`. Para instalar Docker, siga as instruções de repositório e pós-instalação correspondentes ao seu Ubuntu. Verifique o daemon com `docker version`. [Instalação do .NET no Ubuntu](https://learn.microsoft.com/dotnet/core/install/linux-ubuntu-install) · [Node.js](https://nodejs.org/en/download) · [Docker Engine](https://docs.docker.com/engine/install/ubuntu/)

No terminal do VS Code, entre na pasta que contém `Dockerfile`, `backend/` e `frontend/`. Neste computador:

```bash
cd /caminho/para/Fiora
git status --short --branch
dotnet --list-sdks
dotnet --list-runtimes
node --version
npm --version
```

## Instalar dependências e compilar

```bash
dotnet restore Fiora.sln
npm --prefix frontend ci
dotnet build Fiora.sln
npm --prefix frontend run typecheck
npm --prefix frontend run build
```

O build do React também executa a verificação de tipos e escreve em `frontend/dist/`. O arquivo de lock fixa as versões. Para trabalhar apenas no C#, compile com `dotnet build backend/Fiora.csproj`. Para trabalhar apenas no React, basta o npm e o contrato TypeScript já versionado.

## Configurar a conexão

O perfil de desenvolvimento usa `ConnectionStrings:LocalConnection`. O destino padrão em `backend/appsettings.Development.json` é o PostgreSQL local em `127.0.0.1:5432`, banco `fiora`. Neste computador, a conexão completa está nos User Secrets do projeto. Em outra máquina, salve a conexão local autorizada uma vez, a partir da raiz Git. Este comando solicita a string Npgsql completa (host, porta, banco, usuário e senha) e oculta a digitação.

```bash
python3 -c 'import getpass,json; print(json.dumps({"ConnectionStrings:LocalConnection": getpass.getpass("Conexão PostgreSQL local: ")}))' \
  | dotnet user-secrets set --project backend/Fiora.csproj
```

Em Production, configure o segredo `AIVEN_DATABASE_URL` no serviço com a URI de conexão fornecida pelo Aiven. Se o serviço guardava essa URI em `ConnectionStrings__DefaultConnection`, `DATABASE_URL` ou `POSTGRES_URL`, copie o valor para `AIVEN_DATABASE_URL` antes da próxima publicação. A API e a fábrica do EF usam a mesma seleção por ambiente. Segredos pertencem apenas ao backend.

## Executar e usar hot reload

**Terminal 1, backend.** Na raiz, execute um dos comandos:

```bash
dotnet run --project backend/Fiora.csproj
# Durante a edição de C#, use no lugar do comando acima
dotnet watch --project backend/Fiora.csproj run
```

A API fica em `http://localhost:5197`. A documentação interativa fica em `http://localhost:5197/swagger`. O documento JSON fica em `http://localhost:5197/openapi/v1.json`. O perfil local seleciona Development. O backend isolado atende os endpoints, e a SPA precisa da compilação estática ou do Vite.

**Terminal 2, frontend.** Na raiz, execute:

```bash
npm --prefix frontend run dev
```

Abra `http://localhost:5173`. Alterações em TSX e CSS são atualizadas pelo Vite. O menu e as telas privadas dependem de uma sessão válida obtida da API. Com apenas o Vite, é possível editar e compilar o cliente, mas a consulta de sessão mostrará erro se a API estiver desligada. Para trabalhar nos dois lados, mantenha os dois terminais abertos. Use Ctrl+C no terminal correspondente para parar cada processo.

O [laboratório do Design System](../frontend/docs/design-system.md) pode ser aberto em `http://localhost:5173/dev/design-system` com apenas o Vite em desenvolvimento.

## Tipos da API e testes

Com o backend em Development na porta 5197, execute:

```bash
npm --prefix frontend run api:types
npm --prefix frontend run typecheck
```

Revise a alteração de `frontend/src/api/schema.d.ts` junto com a mudança de DTO ou endpoint. O gerador consulta somente a especificação local.

A partir da raiz, estes comandos executam os testes de regressão e de HTTP sem habilitar a fixture PostgreSQL:

```bash
dotnet build Fiora.sln
env -u FIORA_RUN_POSTGRES_TESTS -u CONSUMPTION_TEST_CONNECTION dotnet test Fiora.sln --no-build
```

Os testes de sessão exercitam o Identity com um provedor em memória. `AccessDataTests` e `AccessMigrationTests` conferem o [acesso por usuário](acesso.md) e, com a fixture ligada, também o SQL do PostgreSQL. Os testes relacionais legados são informados como ignorados. A fixture relacional cria e remove bancos descartáveis e inclui um teste que aplica migrations. Ela deve permanecer desligada sob as restrições desta migração.

## Gerar uma publicação de produção

No Ubuntu, a partir da raiz:

```bash
npm --prefix frontend ci
npm --prefix frontend run build
dotnet publish backend/Fiora.csproj -c Release -o artifacts/publicacao /p:UseAppHost=false
mkdir -p artifacts/publicacao/wwwroot
cp -R frontend/dist/. artifacts/publicacao/wwwroot/
cd artifacts/publicacao
ASPNETCORE_ENVIRONMENT=Production PORT=8080 dotnet Fiora.dll
```

A pasta publicada é autônoma em relação ao Node e depende do runtime ASP.NET Core 8. Em produção o acesso do navegador precisa de HTTPS para autenticação e CSRF. A porta HTTP interna é adequada atrás do proxy que termina TLS. Para desenvolvimento local com login por HTTP, use o perfil Development.

## Executar em Docker

A partir da **raiz Git**, informe a conexão local acessível pelo contêiner. Use `host.docker.internal` como host se o PostgreSQL estiver no Ubuntu hospedeiro e aceitar essa origem.

```bash
read -rs -p 'Conexão PostgreSQL local para Docker: ' ConnectionStrings__LocalConnection
echo
export ConnectionStrings__LocalConnection
docker build -t fiora:local .
docker run --rm -p 127.0.0.1:8080:8080 \
  -e ASPNETCORE_ENVIRONMENT=Development \
  --add-host=host.docker.internal:host-gateway \
  -e ConnectionStrings__LocalConnection fiora:local
unset ConnectionStrings__LocalConnection
```

Abra `http://localhost:8080`. Development neste comando permite o teste local de cookies via HTTP. O padrão da imagem é Production.

### Ambiente completo com docker-compose

`docker-compose.yml` sobe o PostgreSQL, aplica as migrations e inicia a aplicação, tudo em contêineres. Copie `.env.example` para `.env`, que é ignorado pelo Git, e preencha pelo menos `DB_PASSWORD` e `IdentitySeed__AdminPassword`. O admin precisa de 8+ caracteres com maiúscula, minúscula, dígito e símbolo.

```bash
cp .env.example .env
docker compose up --build
```

Abra `http://localhost:8080`. O serviço `migrate` roda `docker-entrypoint.sh migrate`, que executa `dotnet Fiora.dll --migrate`: aplica as migrations do EF Core compiladas na aplicação e cria o administrador inicial se não houver um ativo. Ele troca a senha na primeira entrada e cadastra os demais em **Configurações → Usuários** ([acesso](acesso.md)). Os dados ficam nos volumes `pgdata` e `appdata`.

## Publicar no Render

O `render.yaml` na raiz é um Blueprint com dois serviços na mesma região e rede privada:

| Serviço | Tipo | Conteúdo | Disco |
| --- | --- | --- | --- |
| `fiora` | Web Service, runtime Docker | Imagem deste `Dockerfile` (API + SPA) | `/var/data` (1 GB): chaves de Data Protection e registros do Autentique |
| `fiora-db` | Private Service, imagem `postgres:17` | PostgreSQL, sem acesso público | `/var/lib/postgresql/data` (10 GB) |

Discos persistentes exigem instâncias pagas (Starter ou superior). Serviços com disco não fazem deploy sem interrupção e não escalam para múltiplas instâncias.

O Render termina o TLS no domínio `https://<serviço>.onrender.com` ou no domínio próprio, com certificado automático, e redireciona HTTP para HTTPS. O Kestrel escuta HTTP na porta interna e respeita `X-Forwarded-Proto`. Cookies saem com `Secure` e a resposta inclui HSTS. A captura de NF usa `showDirectoryPicker`, que exige contexto seguro, atendido pelo HTTPS do Render.

O entrypoint monta `DATABASE_URL` a partir de `DB_HOST`, `DB_PORT`, `DB_NAME`, `DB_USER` e `DB_PASSWORD`. Em Production, `DATABASE_URL` tem prioridade sobre `AIVEN_DATABASE_URL`. O comando de pré-deploy `/app/docker-entrypoint.sh migrate` aplica as migrations antes de cada versão. Se dois serviços publicarem juntos no mesmo banco, uma trava faz o segundo esperar e encontrar as migrations já aplicadas. Se `IdentitySeed__AdminPassword` estiver definido e não houver administrador ativo, também cria o administrador inicial, que troca a senha na primeira entrada. Para recuperar o acesso, defina `IdentitySeed__ResetPassword=true` com a nova senha em `IdentitySeed__AdminPassword`, faça um deploy e remova a variável em seguida ([detalhes](acesso.md#primeiro-administrador)). O contêiner inicia como root só para ajustar a posse do disco e depois roda como o usuário `app`. O health check é `GET /healthz`.

As chaves de Data Protection ficam em `DataProtection__KeysPath` (`/var/data/keys`). Elas assinam cookies e criptografam os dados fiscais (`ProtectedFacts`) gravados no banco. Perder o disco deixa esses campos ilegíveis. Os snapshots diários do disco no Render servem de cópia.

### Backup antes de uma mudança no banco

O merge na `main` publica sozinho e já aplica as migrations. Antes de publicar uma versão com migration, abra o Shell do serviço `fiora-db` no painel e grave uma cópia no disco persistente, fora da pasta do banco:

```bash
pg_dump --format=custom --no-owner --no-acl -U fiora -d fiora -f /var/lib/postgresql/data/antes-da-migration.dump
ls -lh /var/lib/postgresql/data/antes-da-migration.dump
```

A cópia tem dados do hospital: não a baixe nem a envie para fora do ambiente. Apague-a depois de conferir a versão nova.

### Trazer os dados do Aiven

O Postgres do Render nasce vazio. Para copiar o banco atual, com o deploy já concluído, abra o Shell do serviço `fiora-db` no painel e execute, informando a URL do Aiven sem gravá-la em arquivo:

```bash
read -rs -p 'URL do Aiven: ' SRC; echo
pg_dump --format=custom --no-owner --no-acl "$SRC" -f /tmp/fiora.dump
pg_restore --clean --if-exists --no-owner --no-acl -U fiora -d fiora /tmp/fiora.dump
rm /tmp/fiora.dump; unset SRC
```

Depois, reinicie o `fiora` e rode novamente o deploy para que o pré-deploy confira as migrations. Dados criptografados com chaves anteriores, que eram efêmeras, não são recuperáveis. Não guarde dumps fora do ambiente controlado.

Após a publicação, confira o carregamento de uma rota React direta, a sessão via HTTPS e o retorno 404 de `/api/inexistente`. [Blueprints](https://render.com/docs/blueprint-spec) · [Docker no Render](https://render.com/docs/docker) · [Discos](https://render.com/docs/disks) · [Private Services](https://render.com/docs/private-services)

## Abrir sessões futuras do Codex

Na raiz, escolha o diretório inicial. O CLI lê o contexto da raiz e o contexto específico no caminho de trabalho. O texto entre aspas delimita o escopo da tarefa.

```bash
codex -C frontend "Trabalhe somente no frontend. Use o contrato gerado e preserve os serviços da API."
codex -C backend "Trabalhe somente no backend. Preserve o esquema e os importadores, e descreva qualquer impacto no contrato."
```

A opção `-C` define o diretório de trabalho. Se a alteração depender da outra camada, peça ao agente que identifique a dependência antes de ampliar a tarefa. Para uma tarefa que atravesse as duas camadas, inicie na raiz e consulte os dois AGENTS.md. [Contexto por diretório no Codex](https://developers.openai.com/codex/guides/agents-md/)

## Telas conectadas aos serviços

| Tela | Dados e ações disponíveis |
| --- | --- |
| Visão geral | Indicadores de estoque, compras, notas e reposição, cada um com link para a tela dele, e quatro abas curtas: Críticos, Podem faltar, Parados e Lugar errado. **Ver tudo** abre a tela completa. Regras em [Visão geral](dashboard-bi.md). Contas sem acesso aos módulos veem o diretório autorizado. |
| Itens em estoque | Todos os produtos, um por família, com busca por nome ou código e filtros que se combinam: situação, estoque, local com saldo, tipo, espécie, curva ABC, criticidade XYZ, cobertura, validade, SC aberta e fornecedor. O caminho no topo mostra os filtros e continua ao abrir a Ficha e voltar; só zera ao ir para outra seção. Exporta o resultado para Excel e PDF. Regras em [Itens em estoque](itens-em-estoque.md). |
| Análise de estoque | **Críticos** lista os produtos de uso recorrente com menos de 15 dias e os que não podem faltar zerados ou abaixo do mínimo; o uso esporádico fica em **Sob demanda**, e dá para retirar um produto da lista, do Excel e do PDF por 15 dias, para todos, com motivo. O PDF separa medicamentos e materiais, diz quem gerou e mostra no fim de cada parte o que já chegou em NF e aguarda a entrada no sistema. **Atenção** mostra o que gerou cada alerta: crítico sem SC, estoque que acaba antes da entrega, SC sem prazo, aumento de preço acima do IPCA e estoque alto. **Curva ABC** mostra a classificação por valor consumido e a regularidade do consumo, **Criticidade XYZ** reúne a matriz ABC × XYZ e a fila de classificação da Farmácia, **Vencimentos** mostra lotes e valor em risco, e **Transferências** mostra as sugestões do painel. Regras em [Análise de estoque](analise-estoque.md). |
| Ficha do produto | Em `/Estoque/Produto/{código}`, aberta pelo nome de qualquer produto nas tabelas ou pela busca no topo. Reúne estado, indicadores, regras, alertas, projeção de 3 meses, consumo (12 meses, diário e por setor), estoque por local e lote, compras e a família, onde quem edita confirma, recusa ou desfaz vínculos. O código de um filho abre o mestre com o filho destacado. Detalhes em [Ficha do produto](ficha-produto.md). |
| Atualização de dados | Histórico e importação dos três CSVs, além do espelho PDF. Entradas mensais recebe R_RESUMO_ENTRADA e substitui os movimentos da competência após confirmação. |
| Compras | **Sugestões** lista os pedidos gerados, com a situação: **Aprovado** (todos os produtos estão numa SC vinculada), **Produtos pendentes de aprovação** (mais de 2 dias e ainda faltam produtos) ou **Aguardando vínculo de SC**. A lixeira apaga a sugestão; SCs e entregas não mudam. **Novo pedido**, ao lado do título, cria o pedido e calcula a sugestão de 30 dias, com uma aba para cada **Tipo** de produto do cadastro (Configurações → Classificação). Na revisão: quantidades aprovadas editáveis, filtros (confirmados na SC, pendentes de SC, risco de ruptura, criticidade Z, dados insuficientes, pendências de cálculo), parâmetros por tipo, conclusão de cada tipo e **Concluir revisão**. **Vincular SC** envia o PDF da SC feita no Soul MV: os produtos que estão nela ficam verdes, como **Aprovado**. O maior dos três meses de consumo aparece em vermelho. Clique na linha para ver consumo, saldo por estoque, últimas entradas e SCs em aberto do produto; as setas, na tela ou no teclado, passam para o próximo. **Cálculo e conferência**, no mesmo diálogo, traz cálculo, projeção, lotes, decisão justificada e troca do tipo do produto (para quem também altera o cadastro). Todos os produtos entram no cálculo, menos os marcados como **Pedido pelo setor** em Configurações → Estoques, que ficam na aba **Pedido dos setores**, com atalho para o cadastro do estoque e volta ao pedido. Quando o tipo do produto ou a configuração do estoque muda depois da criação, o pedido avisa e **Aplicar ao pedido** traz a mudança. As quantidades digitadas são gravadas sozinhas, inclusive ao sair da tela; os formulários ainda não confirmados (novo pedido, parâmetros, conferência e decisão) voltam como rascunho. A aba **Solicitações de Compras (SC)** mostra as SCs citadas em entradas de NF e ainda não importadas, lista as emitidas em até 3 meses, busca por produto, e **Atualizar por período** lê do Drive as salvas no período ([solicitações de compra](solicitacoes-compra.md)). Em **Acompanhamento de Entregas**, cada item de SC tem data prevista, situação, fornecedor e observação, preenchidos na própria linha, com histórico de quem mudou; os filtros são destino, produto, número da SC, situação e prazo, e a lista exporta para Excel e PDF ([regras](acompanhamento-entregas.md)). Regras em [Pedido de compras](intelligence/phase-04-pedido-de-compras.md). |
| Reposição | Sugestão diária do 997 e do 998 para 2 dias (4 plantões), calculada com o consumo por setor dos últimos 12 meses. **Separar**, pensada para o celular, lista o que sai do 1059 com os lotes na ordem de vencimento e um botão **Separado** por produto. **Solicitar**, pensada para o computador, agrupa por origem (1059, CAF, Almoxarifado) e tipo, com **Copiar lista**, **Imprimir** e marcação de **Solicitado**. **Fracionamento** monta o pedido do 1059 à CAF e ao Almoxarifado para a cobertura escolhida na hora. **Indicadores** mostra o nível por tipo em cada estoque, os últimos 14 dias e o que repor primeiro. **Avisos** reúne, para o 997, o 998 e o 1059, os lotes vencidos, as saídas fora da ordem FEFO, os lotes que vencem antes de acabar, o saldo negativo, as contagens com erro e o saldo fora do lugar. **Contagens** registra a contagem física do 997, do 998 e do 1059 e mostra a acurácia por produto nos últimos 28 dias. Regras em [Reposição](reposicao.md). |
| Configurações | **Produtos**: a lista tem busca, tipo e situação, e **Mais filtros** traz espécies, criticidade, forma de reposição e estoque. Espécies do mesmo grupo somam; de grupos diferentes, o produto precisa ter as duas. Os filtros ficam no endereço. Clique no nome para abrir o painel, com classificação, criticidade, estoques, mínimo e unidade no espelho; as setas seguem a lista filtrada, e **Salvar produto** grava tudo de uma vez. Um losango (◇) marca sugestão: salvar o produto, ou o ✓ da linha, confirma. Marque vários produtos e use **Mudar em lote** para tipo, espécies, forma de reposição ou confirmar sugestões: a tela mostra o efeito antes e permite **Desfazer** logo depois. O botão **Configurar** da Ficha abre o mesmo painel, com a volta para a Ficha. **Classificação**: crie, renomeie, desative e exclua tipos, espécies e grupos. O tipo diz quem abastece; a espécie pode tirar o produto da Reposição. **Estoques**: cada estoque abre um painel com o nome mostrado nas telas, a pergunta **Entra no pedido de compras?** (Sim, ou Não para carrinho, maleta, kit ou outro estoque) e os produtos vinculados, com busca em todo o catálogo. Num estoque com Sim, **Pedido pelo setor** marca o produto que o próprio setor pede. Estoque sem resposta fica pendente e fora do saldo do pedido e da Visão geral. **Alertas**: limites da aba Atenção. Regras em [Reposição](reposicao.md). **Integrações** reúne pastas, assinatura, Trello e Google Drive. Integrações e Conta seguem as permissões. |

Em **Configurações → Produtos**, marque em **Estoques e reposição** todos os estoques onde o produto fica. A lista traz todos os estoques ativos, com filtro por nome ou código; 997, 998 e 1059 são criados no primeiro vínculo, se ainda não existirem. Escolha entre os marcados o **Estoque padrão** e salve. O primeiro estoque marcado assume como padrão, e desmarcar o padrão passa a função ao seguinte. Desmarcar todos remove os vínculos. O relatório diário de consumo não informa o estoque, por isso a análise atribui o histórico diário somente ao estoque padrão vigente, inclusive quando o espelho omite um produto zerado. Saldos em outro local não criam vínculos. Selecione **Direto no 997** para psicotrópicos e outros produtos fornecidos diretamente. Para os controlados, medicamentos de classe genérica ou produtos com natureza a confirmar, revise a forma de abastecimento antes da primeira sugestão.

Em **Reposição**, escolha **Farmácia Central 997** ou **Centro Cirúrgico 998**. A linha de contexto mostra a hora do espelho, os meses de consumo usados e a meta. No celular a tela abre em **Separar**: cada cartão traz a quantidade e os lotes do 1059 na ordem de vencimento, e o primeiro da lista sai primeiro. Toque **Separado** quando o produto estiver separado, ou **Separei diferente** para informar outra quantidade por lote ou um lote que não estava na sugestão. **Esconder separados** deixa só o que falta. No computador a tela abre em **Solicitar**, com uma solicitação por origem e tipo para digitar no Soul MV: código, quantidade e lotes. **Copiar lista** copia as linhas para colar numa planilha ou mensagem, e **Imprimir** sai com uma coluna para conferir à mão. Depois de pedir, marque **Solicitado** na linha, ou **Marcar todos** no bloco. O bloco **Sem saldo nas origens** reúne o que nem o 1059, nem a CAF ou o Almoxarifado têm, para avisar quem compra. Produtos sem tipo ficam em **Sem tipo** até a classificação em Configurações → Tipos de produto. O que foi marcado sai da lista até o próximo espelho, e **Desfazer** devolve a linha enquanto o espelho não chega.

A aba **Fracionamento** monta o pedido semanal do 1059. Escolha em **Cobrir o 997 e o 998 por** quantos dias o 1059 deve abastecer os dois (5, 7, 10 ou 15), ou digite outro prazo de 1 a 30 dias e use **Calcular**. O endereço guarda o prazo, então recarregar ou mandar o link mantém o mesmo pedido. Cada produto mostra o saldo do 1059, o consumo diário do 997 e do 998 e, quando há, a validade do lote do 1059 que vence no prazo. Os pedidos à CAF e ao Almoxarifado seguem o formato de **Solicitar**, por tipo, com cópia, impressão e **Solicitado**. O bloco **Produtos que faltam para o 1059** reúne o que nem a CAF nem o Almoxarifado têm.

A aba **Indicadores** junta o que antes pedia várias planilhas. Os cartões contam os produtos críticos ou sem saldo e os abaixo da meta no 997 e no 998, os do 1059 que não cobrem a semana e o que foi marcado hoje. **Nível por tipo** mostra, em cada estoque, quantos medicamentos, soros e materiais estão sem saldo, críticos, abaixo da meta ou na meta. **Últimos 14 dias** traz, para o 997 e o 998, a parte dos produtos com saldo para a meta em cada espelho e quantos produtos foram marcados por dia. Em **Repor primeiro**, o nome do estoque abre a lista de **Solicitar** daquele estoque.

A aba **Avisos** poupa o farmacêutico de abrir produto por produto. O filtro **Estoque** mostra todos os avisos ou só os do 997, do 998 ou do 1059, com a contagem de cada um. Os cartões levam ao bloco de cada aviso. **Lotes vencidos com saldo** vem primeiro: retire o lote do estoque de uso. **Lotes que saíram fora da ordem FEFO** mostra o que saiu, de qual lote e em que espelho, e o lote a usar primeiro. **Lotes que vencem antes de acabar** mostra quanto sobra de cada lote no vencimento, no consumo atual, para avaliar o remanejamento. **Saldo negativo e contagens com erro** e **Saldo fora do lugar e unidade do consumo** levam a **Contagens**, já no estoque do aviso, ou à configuração que corrige o cadastro. A comparação FEFO precisa de pelo menos 2 espelhos nos últimos 7 dias.

Em **Reposição → Contagens**, escolha o estoque (997, 998 ou 1059). O endereço guarda o estoque (`?aba=contagens&estoque=`). A tabela mostra, por produto, as contagens dos últimos 28 dias, quantas tiveram erro e a acurácia. Use **Registrar contagem**, escolha o produto, confira o saldo no sistema e informe a quantidade física total no estoque. Se o saldo mudou desde a consulta, o Fiora recusa a contagem e pede para atualizar a lista. Abaixo de 95% de contagens certas, o produto aparece em **Reposição → Avisos**.

Em **Configurações → Produtos**, abra um produto na lista. Use **Para revisão** para ver apenas os produtos com alertas. Quando cada L do PDF representa um galão, use L como origem, galão como destino e quantidade 1. Se o custo já corresponde a um galão, mantenha o multiplicador de preço em 1. Se o custo corresponde a um único litro e o galão contém 50 litros, informe 50. A próxima exportação do PDF aplica a regra a cada lote e local. Uma unidade de origem divergente interrompe a exportação antes da substituição dos saldos.

O estoque mínimo é opcional. Escolha todos os estoques para avaliar o saldo total ou selecione um local para avaliar somente seu saldo. A fila sinaliza saldo abaixo do mínimo ou acima do máximo cadastrado, possível ambiguidade de embalagem e concentração superior a 25% do valor conhecido quando pelo menos cinco produtos têm saldo positivo avaliado. O alerta de movimentação compara consumo completo e entradas com nota da mesma competência e unidade quando um supera o triplo do outro. Os alertas pedem revisão humana.

Os contratos públicos estão em [Contratos HTTP](api.md). As funcionalidades sem serviço no backend aparecem como indisponíveis e não gravam dados no navegador: empréstimos, histórico de conferências, regras de classificação de produtos nas Configurações (meta de acurácia e inclusão no pedido), vínculos de estoques e lista de lotes por validade. A família do produto fica na ficha do produto, e a criticidade XYZ na Análise de estoque.

A antiga tela `/FollowingDanfe/Following` foi removida. As entradas mensais continuam em **Atualização de dados** e as notas fiscais ficam na central de acompanhamento e na captura.

### Atualização de dados

Em `/DataUpdates` ou `/DateUpdates`, escolha o ano e use **Anexar arquivo** ou **Atualizar arquivo** na linha da competência. O diálogo mostra o alcance da substituição e o arquivo anterior quando disponível. **Consumo diário** recebe o CSV R_CONS_DIARIO. **Consumo por estoque** recebe o CSV R_SAI_SETOR_ESP_CONSO para a consolidação dos preços mensais. Clique em **Processar arquivo** para acompanhar a conferência. Ao terminar, o indicador desaparece e as ocorrências e os produtos ficam disponíveis para revisão. A prévia válida libera **Exportar**, que grava os dados no banco. Cancelar descarta a prévia. O perfil Consulta pode ler o histórico dos CSVs.

**Posição de estoque** recebe o espelho em PDF. O processamento local confere o formato. **Exportar** envia o espelho para validação e substituição da posição vigente em todos os locais. Consulte na grade os comprovantes recebidos nesta sessão do navegador.

### Visão geral

A **Visão geral** abre com os indicadores de todas as áreas. Os cartões do estoque abrem a aba do assunto; **SCs em aberto**, **Entregas atrasadas**, **Notas a assinar** e **Faltas na reposição** abrem a tela da área já filtrada. As abas respondem, em ordem de urgência: que produtos têm estoque crítico (uso recorrente com menos de 15 dias pela maior média entre 30 dias e 3 meses, inclusive os zerados), o que pode faltar nos próximos 3 meses, o que está parado ocupando estoque e o que está guardado no lugar errado. O servidor calcula tudo, somando os filhos no produto mestre. O topo informa a hora do espelho de estoque, até quando vai o consumo diário e o período do consumo por setor; **Sobre os dados** explica as regras. Cada aba mostra até 8 linhas e um gráfico que filtra a lista; **Ver tudo** leva à busca, aos filtros e à exportação. Clique no nome de um produto para abrir a ficha. As regras, os limites e os estados estão em [Visão geral](dashboard-bi.md).

O consumo de cada produto fica na [Ficha](ficha-produto.md), e a acurácia, na **Análise de estoque**, aba **Acurácia**. Os limites dos alertas de estoque alto e de preço mudam em **Configurações → Alertas**.

### Acompanhamento de Notas Fiscais

Abra **Operações → Acompanhamento de Notas Fiscais** em `/NotasFiscais/Acompanhamento`. A tela mostra os cartões de nota fiscal da lista do Trello, do vencimento mais próximo ao mais distante. Os cartões do OPME ficam na tela deles.

1. Combine os filtros: quem ainda não assinou, situação e vencimento. Exemplo: **Pendente: Beatriz** com vencimento de hoje até 10/01.
2. **Copiar links pendentes** copia os links dos cartões mostrados. Com um signatário escolhido, só os dele; sem escolha, separados por pessoa. Cada um recebe só o que já está na vez de assinar.
3. **Verificar assinaturas** confere todos os cartões pelo XML ou PDF anexado e atualiza a situação. A tela não faz isso sozinha: a data e a hora da última verificação ficam abaixo do botão.
4. Clique no cartão para ver o andamento da NF, da entrada e da cotação, marcar o checklist (que também muda no Trello), registrar os produtos recebidos, abrir o cartão no Trello ou sincronizar só as assinaturas dele.

Em **Registro de Produtos**, busque o produto pelo código ou nome, informe a quantidade recebida, a data e o número da SC, se houver. Esses registros alimentam o **Acompanhamento de Entregas**. Veja [regras, implantação e permissões](acompanhamento.md).

### Captura de Notas Fiscais

A integração vem desligada. Para ativar, configure a variável de ambiente `PortalDanfe__Enabled=true` no backend e reinicie o serviço. Para desativar, use `false`. Sirva o Fiora por HTTPS e preserve o protocolo original no proxy confiável. O endpoint de captura rejeita HTTP, inclusive no ambiente de desenvolvimento. Ao ativar a consulta, a chave da nota será enviada ao Portal Danfe.

#### HTTPS no desenvolvimento local

Mantenha a API em `http://localhost:5197` no perfil Development. Para a captura, use o comando abaixo na raiz do projeto. A porta 5173 continua disponível para o fluxo HTTP de desenvolvimento.

```bash
npm --prefix frontend run dev:https
```

Abra [Captura de Notas Fiscais em HTTPS](https://localhost:5174/NotasFiscais/Captura). O servidor local do Vite termina o TLS e informa o protocolo HTTPS ao ASP.NET Core somente no proxy desta porta. O certificado vem do SDK .NET e os arquivos temporários de exportação são removidos na inicialização. O comando não altera a confiança do computador.

Se o navegador rejeitar o certificado, verifique com `dotnet dev-certs https --check --trust`. Para confiar no certificado de desenvolvimento de localhost na sua conta, use `dotnet dev-certs https --trust` e reinicie o navegador. Em Linux, a integração com navegadores que usam NSS precisa de `certutil` (pacote `libnss3-tools` no Ubuntu). Consulte a [documentação do SDK .NET](https://learn.microsoft.com/dotnet/core/tools/dotnet-dev-certs). A pasta de destino precisa ser selecionada uma vez na origem HTTPS, mesmo que já tenha sido selecionada em HTTP.

#### Uso da captura

1. Entre com um usuário que tenha **Notas fiscais: Alterar** e abra **Operações → Captura de Notas Fiscais**.
2. Escolha **Gerar no Portal Danfe** ou **Usar um arquivo PDF**. Com o arquivo, o Fiora lê a chave do PDF e só pede para digitar se ele for digitalizado. Clique em **Abrir nota**.
   No Firefox, não é preciso escolher pasta. No Chrome ou Edge, selecione a pasta do ano em **Configurações → Integrações documentais → Pasta padrão das notas fiscais** ou na captura. Conceda acesso de leitura e gravação. A escolha vale para sua conta neste navegador.
3. O nome do fornecedor usado na pasta pode ser editado na etapa 1, até a confirmação dos atestos, que é quando os arquivos são gravados. Notas irregulares mostram um aviso.
4. Leia o código de barras com um leitor USB que emita Enter, ou cole a chave e pressione Enter ou **Buscar NF**. Confira o contador de 44 dígitos.
   No celular ou em um computador com câmera, toque em **Câmera** e alinhe o código de barras do DANFE na faixa, com o celular a uns 20 cm. Quando o aparelho permite, o Fiora aplica zoom de 2× e foco contínuo, porque de muito perto a câmera não foca. A chave preenche o campo e a consulta começa sozinha. O navegador pede permissão para a câmera na primeira vez, e a página precisa estar em HTTPS. A imagem é lida no próprio aparelho, sem envio nem gravação. Antes de consultar, o Fiora confere os 44 dígitos, o modelo 55 e o dígito verificador. O Chrome no Android usa o leitor nativo; o Safari e os demais navegadores usam o ZXing, carregado só quando a câmera é aberta.
5. Se houver subpastas com o número completo da nota, escolha o destino na etapa 1 e clique em **Posicionar atestos**. Por exemplo, para a NF 1234, aparecem `BEE 1234` e `HOSPMED 1234`. Confira o fornecedor e o conteúdo da pasta antes de sincronizar com o Trello.
6. Se não houver correspondência, o Fiora usa o nome do fornecedor e o número para criar a subpasta na confirmação. Sem acesso direto às pastas, o navegador inicia os downloads após a confirmação.

A nota abre em quatro etapas: **1. Nota fiscal**, **2. Assinatura**, **3. Cotação e entrada** e **4. Cartão no Trello**. Passe de uma para outra quando quiser. Só trava o botão do que já terminou, como **Nota enviada** ou **Cartão criado**.

Se a nota já tiver cartão, o Fiora avisa e pergunta se você deseja continuar. **Usar este cartão** segue com o que existe. **Criar outro cartão** leva para o novo só os documentos com todas as assinaturas e os demais arquivos da pasta escolhida.

O XML é uma cópia para consulta. O Fiora não verifica a assinatura digital nem o protocolo de autorização. Veja [limitações e testes](captura-nfe.md).

#### Atestos e recebimento

1. Confira o fornecedor e o número da NF. O editor começa na última página do DANFE com os dois atestos e o recebimento.
2. Arraste os carimbos e ajuste o tamanho pelos cantos ou pelo controle de largura. As setas movem o campo em foco. Use Shift com as setas para deslocamentos maiores.
3. Para mudar um campo de página, altere **Pág.** ao lado dele. Os botões **Em par**, **Pilha** e **Em linha** reposicionam os três na página visível. Use **Desfazer** ou **Refazer** se precisar.
4. Confira todas as páginas utilizadas. É possível cobrir linhas vazias da tabela. Deixe os dados fiscais visíveis. Use **Adicionar folha de atesto** somente se faltar espaço. Remova a folha se ela ficar vazia.
5. Clique em **Confirmar e gerar atestos**. Use **Ver PDF** para revisar o documento em outra aba e **Ir para assinatura** para seguir. Confira o PDF com atestos e o XML, por exemplo `BEE 2849.pdf` e `BEE 2849.xml`. O PDF sem atestos fica apenas em memória.
6. Para interromper, escolha **Cancelar**. **Posicionar atestos** recupera a disposição enquanto o resultado estiver na tela. Depois de sair, use **Retomar da pasta** e selecione a subpasta da nota com o PDF e o XML de mesmo nome. Confira a situação fiscal separadamente, pois a retomada é local.

No Firefox, confira o PDF e o XML em Downloads. A confirmação dos atestos baixa um terceiro PDF. Use os botões de download individuais da nota se o navegador bloquear algum arquivo. Para gravar em subpastas e retomar pela pasta, use o Chrome ou Edge em HTTPS.

#### Envio para assinatura

1. Um administrador pode abrir **Configurações → Integrações documentais** para associar os responsáveis a Recebimento, Atesto 1 e Atesto 2. Informe função, nome e e-mail para cada campo. Escolha **Salvar signatários**.
2. Na etapa 2, clique em **Enviar nota** e confira o ambiente, a nota, o título e o PDF em **Visualizar documento**. Confira especialmente a situação fiscal, o conteúdo visível e a área de assinatura de cada carimbo.
3. Revise os três e-mails distintos. As alterações desta janela afetam apenas a nota atual. **Cancelar** mantém o PDF e a edição na tela.
4. Confirme pelo botão **Enviar para assinatura** no diálogo. Mesmo no Sandbox use apenas documentos fictícios ou autorizados e destinatários de teste. O Fiora solicitará as três assinaturas simultaneamente por e-mail. Cada carimbo reserva espaço para a assinatura e, logo abaixo, para a data em que o responsável assinar. Se o editor avisar que falta espaço, amplie o carimbo indicado.
5. Na etapa 2, clique em **Ver envio** para conferir o identificador e os destinatários. Os links de assinatura são individuais e sigilosos. Compartilhe cada um apenas com seu titular. O envio não comprova a assinatura.
6. Se houver dúvida sobre o resultado, escolha **Conferir envio**. Se persistir a dúvida, confira o painel do Autentique com o administrador. Evite recriar o documento ou apagar o registro.

Veja [configuração segura e validação do Sandbox](autentique.md).

#### Cotação e comprovante de entrada

Ficam na etapa 3, antes ou depois do envio da nota. Os documentos vão para a pasta da NF e para o cartão; no Autentique, cada um recebe só a assinatura do responsável pelo recebimento.

1. Confira o número da cotação e clique em **Buscar no Drive**. Com uma só pasta compatível, ela abre sozinha; com várias, escolha a certa.
2. Revise os documentos marcados (Diário Oficial, pedido, ata, banco de preços, relatório). O Fiora sugere a página do fornecedor da NF pelo CNPJ. Marque outras páginas, se o fornecedor ocupar mais de uma, e ajuste a área da assinatura abaixo do subtotal.
3. Clique em **Salvar e enviar para assinatura**, ou em **Só salvar na pasta**.
4. No comprovante de entrada, o Fiora procura o PDF na pasta das entradas definida em **Configurações → Integrações documentais**. Se o navegador pedir, clique em **Autorizar e procurar**. Confira os dados e a área acima de "Responsável pela entrada", informe o **Código da SC** ou marque **Entrada sem solicitação de compras**, e envie. Se a SC ainda não estiver no Fiora, ela aparece em **Compras → Solicitações de Compras (SC) → SCs não importadas**.
5. Se o cartão já existir, use **Sincronizar anexos** na etapa 4 para levar os documentos salvos depois.

Configuração do Drive e detalhes em [Google Drive](google-drive.md).

#### Criar cartão de pagamento

**Nota já enviada** — informe a chave de acesso ou clique em **Retomar da pasta** e selecione a subpasta da NF. A nota abre na primeira etapa que falta. Pela chave, o sistema abre diretamente a subpasta memorizada e compara a chave do XML. Se os originais estiverem indisponíveis, o fluxo de captura permite obtê-los novamente. **Ver envio** recupera o recibo. Se a situação estiver incerta, use **Conferir envio**. Se a nota já tiver cartão, o aviso pergunta como continuar.

1. Na etapa 4, escolha o **Modelo do cartão** entre os modelos ativos do quadro e revise os campos. Trocar o modelo refaz o título, a descrição, as etiquetas e o checklist. **Mesmo com Autentique em Sandbox, a criação no quadro é real.** Confira a lista de origem definida no acompanhamento.
2. Confira o número da cotação e o vencimento do boleto. Uma única data de duplicata do XML entra como sugestão. Para várias parcelas, escolha a data correta ou digite outra. Esse vencimento preenche VENCIMENTO no título e a data do cartão. Se editar o título manualmente, use **Restaurar título do modelo** para voltar ao preenchimento automático.
3. A cotação deve ter sete dígitos. O Fiora sugere o único número identificado em informações adicionais. Havendo mais de um, escolha uma opção ou digite outro número.
4. Revise os documentos que podem ser compartilhados, o título, a descrição e as etiquetas. Clique em **Criar cartão**. O Fiora anexa os arquivos da subpasta e as versões assinadas por todos. Preencha o checklist no Trello ou na página do cartão, no acompanhamento. Use **Sincronizar anexos** para levar arquivos novos.
5. Se a resposta ficar incerta, escolha **Conferir cartão**. Se faltar completar o checklist, escolha **Concluir checklist**. Ambas as ações preservam o cartão existente. Use **Abrir cartão** para conferir o resultado.

### Notas Fiscais de OPME

No menu lateral, abra **Notas fiscais → Notas Fiscais de OPME**. Antes do primeiro uso, escolha a **Pasta do OPME** e a dos **Relatórios do OPME no Soul MV** em **Configurações → Integrações**. O passo a passo, os nomes dos arquivos e as situações estão em [OPME](opme.md).

## Consultar a integração do Trello

Entre como administrador e abra **Configurações → Trello**. Clique em **Testar conexão** para conferir a conta e o quadro. Confira os nomes das listas, copie os IDs pelos botões ao lado de cada uma e revise as etiquetas e os campos personalizados. O horário indica quando os dados foram verificados. A tela não altera o Trello.

Consulte a [configuração do Trello](trello.md) para preparar as credenciais no backend.
