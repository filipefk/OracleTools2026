# Oracle Tools 2026

Conjunto de utilitários para administração e gestão de mudanças em bancos de dados Oracle.

É a reescrita completa do [OracleTools](../OracleTools) original (.NET Framework 2.0, x86, 2013), agora em **.NET 10**, **x64**, com driver Oracle 100% gerenciado e práticas atuais de desenvolvimento. As funcionalidades estão sendo migradas aos poucos.

## Tecnologias

| Item | Detalhe |
|------|---------|
| Linguagem | C# (nullable habilitado) |
| Interface | WinUI 3 / [Windows App SDK](https://learn.microsoft.com/windows/apps/windows-app-sdk/) 2.6 (`net10.0-windows10.0.26100.0`), Fluent Design do Windows 11 (Mica, NavigationView, TitleBar, InfoBar, ContentDialog), temas claro e escuro |
| Padrão | MVVM com [CommunityToolkit.Mvvm](https://learn.microsoft.com/dotnet/communitytoolkit/mvvm/) |
| Listas | [WinUI.TableView](https://github.com/w-ahmad/WinUI.TableView) (ordenação, filtro e redimensionamento de colunas) |
| Plataforma | x64, app não empacotado (sem MSIX), com o Windows App SDK incluído na pasta do programa |
| Acesso ao Oracle | [Oracle.ManagedDataAccess.Core](https://www.nuget.org/packages/Oracle.ManagedDataAccess.Core) (não exige Oracle Client instalado) |
| Injeção de dependência | `Microsoft.Extensions.Hosting` (Generic Host) |
| Active Directory | `System.DirectoryServices` (LDAP) |
| Preferências | Registro do Windows (`HKCU\Software\ORACLE_Tools\Parametros`) |

O app não é empacotado em MSIX de propósito: o MSIX virtualiza o `HKCU`, e as preferências deixariam de ser compartilhadas com o OracleTools original.

## Estrutura do projeto

```
OracleTools2026.slnx
Release.cmd                     # Compila em Release e gera o instalador
OracleTools2026.Core/           # Biblioteca sem interface
├── Models/                     # Records de domínio (DatabaseObject, DatabaseSession, SchedulerJob, DatabaseLink...)
├── Settings/                   # Preferências no registro, conexões salvas e criptografia compatível com o original
├── Data/                       # Acesso ao Oracle: sessão, listagens, DDL, usuários, recompilação, sessões, jobs, DBLINKs, scripts, artefatos Senior
├── Services/                   # Saída da DDL, arquivos auxiliares, nomes reais, Active Directory, nova instância, aviso sonoro, Git (só leitura), leitura do repositório Senior
├── Formatting/                 # Formatos das listas (datas, durações, valores, texto separado por TAB), YAML e linguagem do realce de código
├── Presentation/               # Interfaces usadas pelos ViewModels (IToolHost, IClipboardService, IToolNavigator...)
└── ViewModels/                 # Um ViewModel por ferramenta e diálogo (base ToolViewModelBase)
OracleTools2026/                # App WinUI 3
├── Instalador/Instalador.iss   # Script do Inno Setup
├── App.xaml(.cs)               # Host + DI, roteamento por argumento de linha de comando
├── ToolCatalog.cs              # Ferramentas do menu e da linha de comando
├── Views/                      # MainWindow (menu lateral), ToolWindow (ferramenta em janela própria), HomePage, SettingsPage
│   ├── Tools/                  # Uma página por ferramenta (base ToolPage)
│   └── Dialogs/                # Login no Oracle e no AD, informações do banco
├── Controls/                   # ToolStatusBar (status, progresso e Cancelar) e CodeView (visualizador de código)
├── wwwroot/                    # Página do visualizador de código e o Monaco Editor (local, sem internet)
├── Styles/                     # Estilos e cores das listas
└── UI/                         # Janelas, diálogos, área de transferência, navegação entre ferramentas, utilitários das listas
```

## Funcionalidades

### Janela principal
- Aberta ao executar o programa sem parâmetros. Menu lateral com a página **Início** (as ferramentas em cartões, agrupadas em Objetos de banco, Usuários e Monitoramento), as ferramentas e, no rodapé, **Parâmetros**.
- As ferramentas abrem como páginas na janela principal e **mantêm o estado** ao trocar de uma para outra. Com o botão direito numa ferramenta do menu, **Abrir em nova janela** permite usar duas ferramentas lado a lado.
- Todas as ferramentas do processo (na janela principal ou em janelas próprias) **compartilham a conexão**: conectar (botão de conexão na barra de título, Ctrl+L, ou por qualquer ferramenta) troca a conexão de todas. Ao trocar, cada ferramenta descarta os dados do banco anterior e recarrega as listas (se houver uma operação em andamento, ao final dela). A barra de título mostra a conexão atual.
- Para usar outro banco ao mesmo tempo, **Nova instância** (Ctrl+N ou botão na barra de título) abre outro processo do programa, com a sua própria conexão. Ferramentas chamadas pela linha de comando também rodam em processo isolado.
- Fechar a janela principal fecha também as ferramentas abertas em outras janelas (com confirmação).
- Cada ferramenta tem no topo o banco conectado e os comandos, uma barra de avisos (InfoBar) para mensagens e erros, e no rodapé o status, o progresso e o botão **Cancelar** (Esc) da operação em andamento.
- Nas listas: ordenação, filtro e redimensionamento pelo cabeçalho das colunas; Ctrl+A seleciona tudo; Ctrl+C copia as linhas selecionadas (com o cabeçalho, separadas por TAB); o botão direito abre o menu da linha, que muda conforme a linha e sempre oferece "Copiar célula", "Copiar linhas selecionadas" e "Copiar toda a lista".
- A lista de ferramentas fica em `ToolCatalog.cs`, usada também pelo roteamento da linha de comando.

### Extrair DDL de objetos de banco (`ExtractDdlPage`)
- Lista objetos filtrando por owner, tipo, parte do nome e, opcionalmente, **compilados após** uma data e hora (`LAST_DDL_TIME` do objeto, spec + body; criação no job).
- Lista as **últimas compilações** (objetos alterados nos últimos N dias) e os **objetos inválidos**, com as mensagens de erro de compilação.
- **Recompila objetos inválidos** em tentativas sucessivas (types, packages, procedures, functions, triggers, views e sinônimos) e gera um relatório do que foi compilado.
- Extrai a DDL de procedures, functions, packages (spec + body), triggers (inclusive `DISABLE`), types (spec + body), views, sequences, jobs do `DBMS_SCHEDULER`, Java sources, sinônimos e grants.
- Extrai dos **objetos marcados**, de **toda a lista** ou de uma **lista digitada** (`OWNER.NOME`, um por linha).
- Destino: **arquivos** numa pasta (`Owner\Tipo\OWNER.NOME.ext`, em UTF-8), **área de transferência** ou **editor de texto** padrão do Windows.
- Opções de incluir um **cabeçalho** (dados da conexão, datas e status do objeto) e as **mensagens de erro de compilação** nas linhas correspondentes.
- Um arquivo que já tem o mesmo conteúdo não é regravado (a data de alteração não muda).
- **Pasta versionada pelo git** (opção habilitada só quando a pasta destino está num repositório git; a ferramenta só consulta o git, não faz commit):
  - O cabeçalho fica só com o título, os **dados de conexão sem data e hora** e a **data de criação do objeto**, e a sequence sai com `START WITH` igual ao `MINVALUE` (`MAXVALUE` na decrescente). Assim o arquivo só aparece alterado no git quando o objeto muda.
  - **Objetos removidos do banco:** para cada owner extraído, os arquivos em `OWNER\<TIPO>\` que não correspondem a nenhum objeto existente (ou visível para o usuário conectado) são listados numa pergunta com **Sim**, **Copiar lista** (copia a lista e mantém a pergunta aberta) e **Não**. Com Sim, os arquivos e as pastas que ficaram vazias são apagados.
  - **Filtro pela última extração:** o "Compilados após" é preenchido com o início da última extração do owner escolhido, lido do `relatorio-extracao-ddl.txt` da pasta (até o minuto). Sem o relatório, sem a seção do owner ou com Todos os owners, o filtro é retirado e o Listar traz tudo. A data do relatório é a do computador e a comparação é com a data do servidor.
  - **Relatórios** na pasta escolhida: `relatorio-extracao-ddl.txt` (para versionar; uma seção `Owner <OWNER>` por owner, em ordem alfabética, e cada extração troca só as seções dos seus owners; início, fim, duração, conexão, opções, quantidades por tipo, gravados/sem alteração/com erro e removidos encontrados/apagados; UTF-8 sem BOM e LF) e `<data-hora> Relatório de extração DDL.txt` (detalhe com os erros, os removidos e os objetos gravados, não versionado).
- Ordenação por coluna, cópia das linhas da lista (Ctrl+C), menu de contexto e cancelamento das operações em andamento.

Extensões dos arquivos gerados:

| Tipo | Extensão |
|------|----------|
| PROCEDURE | `.prc` |
| FUNCTION | `.fnc` |
| PACKAGE | `.pkb` |
| TRIGGER | `.trg` |
| VIEW | `.vw` |
| TYPE | `.typ` |
| JAVA SOURCE | `.jsp` |
| SEQUENCE, JOB | `.sql` |

### Exportar artefatos Senior (`ExtractSeniorPage`)
- Exporta os artefatos customizados do Senior ERP para versionar no Git: gera a árvore `<SCHEMA>/` (com o nome do schema escolhido) dentro da pasta escolhida, para separar as exportações de schemas diferentes.
- O **schema** é escolhido na tela, entre os owners que têm a tabela `R960SRV` (padrão: o usuário conectado).
- Tipos marcáveis:
  - **Webservices**: `R960SRV`, `R960PRT` e `R960RUL`, exceto os serviços padrão `com.senior.*`. O fonte LSP das regras (`RULDAT`) é decodificado. Gera também o `dependencias.yaml`, com os serviços chamados (`Definir interno.<serviço>`) e as tabelas `USU_T*` usadas por cada porta.
    - Cada registro da `R960SRV` é um provedor + serviço (`PRVID` + `SRVID`). Com porta com `TIPSER` preenchido ou com regra, é **publicado** (código do sistema) e vai para `webservices/`. Sem nenhum dos dois, é **consumido** (WSDL importado de um serviço externo ou de outro sistema Senior, que o sistema chama) e vai para `webservices-consumidos/`.
    - O mesmo nome pode existir em vários provedores. Registros idênticos viram um item só, e o `servico.yaml` lista os `provedores`. Quando o conteúdo é diferente, o principal fica com o nome puro: primeiro o que tem regra, depois a versão repetida em mais provedores, depois a com mais portas publicadas e, por fim, a de menor `PRVID`. Os demais viram a pasta `<serviço> (provedor N)`, mas o campo `servico` do `servico.yaml` e do `porta.yaml` continua com o nome real. Registros com regra nunca são unidos.
  - **CBDS**: tabelas `USU_T*` com campos e índices (`R998TBL`, `R998FLD`, `R998IND`, `R998FND`), campos e índices `USU_*` de tabelas padrão, listas (`R998LST`, `R998LSF`) e visões (`R998VIW`, com o SQL concatenado na ordem de `VIWSEQ`).
    - **Ligações de campos** (`R998LNK`, `R998LNF`) e **relacionamentos** (`R998REL`, `R998RFL`) vão para o YAML da tabela ou visão de origem, nas seções `ligacoes` e `relacionamentos`, que só aparecem quando há conteúdo.
    - **Scripts** (`R998SCP`) que o CBDS roda no início ou no fim da personalização da base, com as partes unidas por `SCPSEQ`.
    - Ficam de fora `R998CTG` e `R998UFM` (preferências de tela por usuário) e `R998SPN` e `R998USP` (catálogo de procedures padrão). Se outra tabela `R998*` tiver dados, a tela e o relatório mostram um aviso.
  - **Vínculos de regras** (`E098REG`), agrupados por módulo e identificador.
  - **DDL de referência** das tabelas `USU_T*` (`DBMS_METADATA.GET_DDL`, sem parâmetros de armazenamento).
  - **Agendamentos** (`E000AGE`), com a periodicidade (`R999AGE`). A senha do usuário de execução (`SENUSU`) nunca é lida. Ficam fora do arquivo as datas e horas que mudam a cada execução ou gravação. O VETORH não tem a `E000AGE`: aparece um aviso.
  - **Menu** (`R999MEN`), só o geral (`CODUSU = 0`), um arquivo por módulo.
- **Histórico (quem alterou):** checkbox próprio, marcado por padrão. Vale para Webservices e Vínculos de regras. Só é lido na exportação, não na lista.
  - Portas: o `<changeHistory>` do `PRMDEF` (JSON em Base64, data do Delphi) vira `historico.yaml` na pasta da porta, com data, usuário, código do usuário, versão e motivo. O nome do computador e o usuário do Windows ficam de fora.
  - Regras: a `E098LOG`, com o nome do usuário da `R999USU`, vira `historico.yaml` na pasta do identificador, da alteração mais antiga para a mais nova.
  - Só é gravado quando há histórico. Se o `<changeHistory>` não decodificar, o aviso vai para o relatório.
  - O Senior grava o `PRMDEF` em partes de até 8000 caracteres, uma linha do `R960PRT` por parte (`PRMSEQ` 0, 1, 2…). A extração junta as partes em ordem antes de separar o histórico; o `PRMSEQ` não vai para o `porta.yaml`.
  - Desmarcado, os `historico.yaml` que já existem não são alterados nem apagados como órfãos.
- Só lê o banco (`SELECT`). A `R960PRV` e a `E000AGE.SENUSU`, que guardam credenciais, nunca são lidas.

```
<SCHEMA>/
  webservices/<serviço>/servico.yaml
  webservices/<serviço>/<porta>/porta.yaml · parametros.xml · regra.lsp · historico.yaml
  webservices-consumidos/<serviço>/...   (mesma estrutura)
  cbds/tabelas/<tabela>.yaml · <tabela>.oracle.sql
  cbds/campos/<tabela padrão>.yaml
  cbds/listas/<lista>.yaml
  cbds/visoes/<visão>.yaml
  cbds/scripts/inicio-<ordem>.yaml · fim-<ordem>.yaml
  regras/<módulo>/<identificador>/vinculos.yaml · historico.yaml
  agendamentos/<código>.yaml
  menu/modulo-<módulo>.yaml
  dependencias.yaml
```

- **Arquivos para um diff limpo:**
  - UTF-8 sem BOM, com fim de linha LF.
  - Ordem sempre igual: por nome, depois ordem ou sequência.
  - Ficam de fora os campos voláteis (`PRMDTM`, `LASUPD`, `CODUSU`, `USUGER`, `DATGER`, `HORGER`) e o trecho `<changeHistory>` do `PRMDEF`.
  - Arquivos sem alteração não são regravados.
- **Nomes das colunas:** as que têm nome conhecido usam o nome do YAML das amostras, com a coluna de origem em comentário. As outras saem com o nome da própria coluna, em minúsculas.
- **Listar (F5):** mostra antes da exportação os itens que seriam gravados:
  - As colunas são tipo, nome, detalhe (portas, campos, índices, vínculos), última alteração, situação e mensagem.
  - A lista vem com a quantidade por tipo e pode ser ordenada e filtrada pelas colunas.
  - A última alteração é a maior data entre `LASUPD`, `PRMDTM`, `DATGER` + `HORGER` e `DATALT` + `HORALT` da linha e das linhas filhas. Essas colunas continuam fora dos arquivos.
  - A listagem não lê o fonte das regras nem extrai DDL.
  - Trocar o schema, os tipos ou a conexão limpa a lista.
- **Exportar** grava só os itens marcados na lista. Se a lista não foi carregada, ou se todos estão marcados, a exportação é completa. O banco é lido de novo na exportação, e o DDL é extraído só das tabelas marcadas.
  - A exportação parcial não procura órfãos, porque eles seriam os itens desmarcados.
  - O `dependencias.yaml` é sempre montado com todos os serviços.
- **Andamento:**
  - A barra de status avança por consulta, por tabela no DDL e por item gravado.
  - A coluna Situação de cada item mostra Aguardando, Gravado, Sem alteração, Erro (com a mensagem), Não marcado ou Não encontrado.
  - Acima da lista aparece o total de cada situação.
- **Arquivos órfãos:** o que está nas pastas dos tipos exportados (só na pasta do schema exportado) e não veio desta exportação, ou seja, o que foi removido no banco, é apagado após confirmação (a pergunta tem **Copiar lista**, que copia os caminhos). Isso vale só na exportação completa. Os arquivos de um item com erro são mantidos, como uma regra que não decodificou ou uma DDL que falhou.
- **Relatórios:** ao final, grava dois arquivos na pasta escolhida (fora da `<SCHEMA>/`). A tela mostra só os caminhos. Os avisos não bloqueiam a exportação.
  - `relatorio-extracao.txt` (para versionar): resumo da última extração de cada schema, uma seção por schema (`Schema <SCHEMA>`), em ordem alfabética. Cada extração troca ou inclui só a seção do seu schema. Tem início, fim, duração, conexão, servidor, schema, tipos, exportação completa/parcial, quantidades extraídas por tipo e arquivos gravados/sem alteração/com erro/órfãos. UTF-8 sem BOM e LF, como os artefatos; commitado junto com eles, registra no Git quando houve extração e se algo mudou.
  - `AAAAMMDD-HHMMSS <SCHEMA> Relatório de extração.txt` (não versionado): o detalhe — nomes repetidos no banco, avisos de possíveis credenciais no fonte das regras (`senha`, `password`, `token`... com valor fixo), avisos, erros por item, itens não encontrados, órfãos e a lista dos itens alterados.

### Auditar artefatos Senior (`SeniorAuditPage`)
- Ferramenta de auditoria do repositório gravado por **Exportar artefatos Senior**. **Não usa o banco** e **só lê** a pasta e o Git: nada é gravado no repositório (nem commit, nem índice).
- **Pasta do repositório**: a pasta com o `relatorio-extracao.txt` e as pastas dos schemas (preferência `PastaArtefatosSenior`; na primeira vez, a pasta da exportação, se já tiver o relatório). **Atualizar** (F5) lê de novo tudo. O topo mostra a branch, o último commit e quantos arquivos estão alterados e ainda sem commit (o resultado de uma extração não commitada). Esse bloco fica recolhido numa linha depois de abrir o repositório (expanda para trocar a pasta).
- Os divisores entre cada lista e o seu diff (e entre a árvore e o detalhe do artefato, e entre os cartões e o histórico das extrações) podem ser arrastados para mudar o tamanho de cada parte.
- O Git é lido pelo `git.exe` instalado (Git for Windows no `PATH`), só com comandos de consulta (`rev-parse`, `log`, `status`, `show`, `diff`). Sem o git, ou fora de um repositório, a tela mostra os artefatos e os relatórios com um aviso.
- **Última extração**: um cartão por schema com o resumo do `relatorio-extracao.txt` (início, fim, duração, conexão, tipos, quantidades e arquivos), destacando itens com erro, órfãos e arquivos gravados. Abaixo, as seções do relatório detalhado mais recente do schema (possíveis credenciais, erros — repetidos agrupados com a contagem —, avisos, nomes repetidos, itens gravados), com link para abrir o artefato citado. Ao lado, o histórico das extrações (commits do `relatorio-extracao.txt`) e o que mudou no resumo em cada uma.
- **Alterações recentes**: o que mudou no Git, filtrável por período, schema e texto:
  - **Pendente** (em amarelo, commit "sem commit"): arquivos alterados ainda sem commit (`git status`), agrupados por artefato;
  - **Commit**: cada artefato alterado em cada commit (incluído, alterado ou removido); um commit com mais de 200 artefatos (ex.: a carga inicial) vira uma linha só;
  - **Gravações no Senior**: a linha selecionada abre abaixo dela as 3 últimas gravações do `historico.yaml` do artefato (quem gravou a porta ou o vínculo da regra, e quando, segundo o próprio Senior) anteriores ao commit (na pendência, à data do arquivo). As já registradas por um commit anterior do artefato aparecem pálidas (sem gravações, o painel avisa). A coluna **Usuário / autor** mostra quem fez a gravação mais recente; sem histórico, o autor do commit. O filtro de texto também procura nessas gravações.
  - **Gravado sem alteração** (em cinza claro): commits e pendências em que só o `historico.yaml` mudou (a porta foi salva no Senior sem alteração no conteúdo exportado); **Mostrar gravações sem alteração** (marcado ao abrir) esconde essas linhas.
  - Arquivos da raiz que não são artefatos (`.gitignore`, `CLAUDE.md`, `README.md`) ficam fora da lista e da contagem de pendências; commits só com eles também. O `relatorio-extracao.txt` também fica fora da lista (o histórico dele está na aba **Última extração**).
  - **Só depois de** (data e hora de corte, com o botão **Agora**): mostra só o que aconteceu depois do corte — commits e arquivos sem commit (pela data de gravação do arquivo) —, para ignorar extrações e ajustes anteriores. Vale junto com o período e só nesta aba (Última extração e Artefatos não mudam). O corte e se ele está ligado ficam no registro (`DataCorteAuditoriaSenior` e `UsarCorteAuditoriaSenior`).
  - Selecionar a linha mostra a diferença lado a lado (escolhendo o arquivo, quando o commit altera mais de um; o `historico.yaml` fica por último). Duplo clique ou o menu de contexto levam ao artefato.
- **Artefatos**: árvore por schema (Webservices › serviço › porta, Tabelas `USU_T*`, Personalizações em tabelas padrão, Listas, Visões, Scripts do CBDS, Regras por módulo, Agendamentos, Menu, `dependencias.yaml`) com filtro instantâneo pelo nome. **Procurar no conteúdo dos arquivos** procura o texto dentro dos arquivos (ex.: uma tabela citada no fonte LSP) e lista arquivo, linha e trecho. Ao escolher um resultado, o arquivo abre na linha encontrada, com o texto procurado em destaque. Para o artefato selecionado: os arquivos (conteúdo), as gravações no Senior (`historico.yaml`) e os commits que o alteraram, com a diferença de cada um (as pendências aparecem primeiro).
- Conteúdo e diferenças aparecem no **Monaco Editor** (o editor do VS Code, copiado localmente, somente leitura), com realce de sintaxe para XML, YAML, SQL e LSP (regras Senior), números de linha, busca (Ctrl+F) e as cores do tema claro/escuro. As diferenças são lado a lado (versão anterior à esquerda): num commit, entre o commit anterior e ele; nas pendências, entre o último commit e o arquivo na pasta. O diff abre na primeira alteração, e as setas ↑/↓ na faixa acima do diff (ou Alt+↑/Alt+↓) vão à alteração anterior e à próxima, mostrando "Alteração 2 de 5". Requer o WebView2 Runtime (já presente no Windows 11); sem ele, o texto aparece sem realce.

### Extrair script de criação de usuários (`ExtractUserPage`)
- Lista os usuários do banco filtrando por owner (todos, que sejam owner de objetos ou que não sejam), profile, parte do nome e um **filtro SQL** livre opcional (condição extra, sem `WHERE` nem o primeiro `AND`, guardada na preferência `FiltroPesquisaUsuarios` do original).
- Colunas: nome, criação, profile, status, data de lock, data de expiração e último login. O último login vem de `DBA_USERS.LAST_LOGIN` (Oracle 12c+; em versões anteriores fica em branco). Usuários bloqueados aparecem em cinza.
- Gera o script DDL de criação do usuário: `CREATE USER` (senha `<SENHA_USUARIO>` a definir), tablespaces, profile, cotas, `ACCOUNT LOCK`/`PASSWORD EXPIRE` conforme o status, privilégios de sistema, roles (com as roles default), grants de objetos e de colunas concedidos diretamente ao usuário.
- Extrai dos **usuários marcados**, de **toda a lista** ou de uma **lista digitada** (um por linha), para **arquivos** (`<pasta>\USUARIOS\NOME.sql`, em UTF-8), **área de transferência** ou **editor de texto**. Duplo clique abre o script do usuário no editor.
- Menu de contexto: ver/copiar o script, abrir os detalhes (permissões) do usuário e copiar linhas.
- Correções em relação ao original: grants de objetos usam `WITH GRANT OPTION` (o original gerava `WITH ADMIN OPTION`, inválido), grants de diretório saem sem owner (`ON DIRECTORY NOME`) e o tipo do objeto vem do dicionário (o original tratava todo `READ`/`WRITE` como diretório).

### Detalhes de um usuário (`UserDetailsPage`)
- **Permissões no banco**: árvore com status, tablespaces, profile (limites `KERNEL`/`PASSWORD`, mostrando o valor efetivo dos limites `DEFAULT`), datas de criação, lock, expiração e último login, cotas, privilégios de sistema, roles e grants diretos agrupados por tipo de objeto.
- Roles mostram seus privilégios de sistema, roles concedidas a elas e grants por tipo de objeto. Os nós são carregados sob demanda; **Expandir tudo** carrega e expande a árvore inteira.
- **Gerar relatório** abre no editor os dados do banco e os nós expandidos, indentados; **Extrair script do usuário** gera o script de criação. Botão direito em um grant de procedure, function, package, view, sequence, trigger ou type abre a DDL do objeto.
- **Localizar usuário**: procura por nome ou login (aceita `*` e `%`) no **Active Directory** (nome de exibição, login, descrição, e-mail, departamento, cargo, conta desabilitada/bloqueada, senha nunca expira, trocar senha no próximo logon, datas de último logon e troca de senha, grupos) e no **banco** (`DBA_USERS`).
- A conexão com o AD pede domínio, porta, usuário e senha; com usuário em branco usa a conta do Windows. As conexões podem ser salvas (chave `ConexoesAD`, no mesmo formato encriptado do original).
- A busca no SVN do original não foi migrada (o projeto não terá vínculo com SVN).

### Procurar lock de banco (`LockMonitorPage`)
- Executa periodicamente `ScriptLock01.sql` (botão Script 1) ou `ScriptLock02.sql` (Script 2) e mostra o resultado; o script é relido a cada início. O botão **Pasta dos scripts** abre `%APPDATA%\OracleTools2026` no Explorer.
- Intervalo configurável na tela (padrão de 5 segundos, como no original).
- Com **Avisar caso encontre lock** marcado, traz a janela para frente e emite um aviso sonoro quando o script retorna linhas.
- Um erro na verificação aparece na barra de avisos, sem interromper o monitoramento (no original, a mensagem modal parava as verificações até ser fechada).
- Aceita scripts no formato do SQL*Plus (`;` ou `/` no final) e arquivos em ANSI ou UTF-8.
- Botão direito nos botões de script copia o script.

### Sessões ativas (`SessionsPage`)
- Lista as sessões de `GV$SESSION` (inclusive a instância, em RAC) com usuário, usuário do SO, máquina, programa, módulo, logon e estado.
- Preenche automaticamente o **nome real** do usuário do banco e do usuário do SO a partir de `Lista_Usuarios2.txt`, guardando o que encontrar em `ListaNomesAd.txt` (mesmos arquivos do original).
- Destaca com fundo cinza as sessões em que o usuário do banco e o do SO são de pessoas diferentes.
- **Mata** as sessões marcadas e/ou selecionadas (botão, menu de contexto ou tecla Delete), com confirmação e relatório dos erros. Na instância da conexão usa `ALTER SYSTEM DISCONNECT SESSION ... IMMEDIATE`; em outra instância do RAC, `KILL SESSION 'sid,serial#,@inst_id'`.

### Jobs de banco (`SchedulerJobsPage`)
- Lista os jobs de `ALL_SCHEDULER_JOBS` com criação, última alteração, ação, status, tipo, programa, agenda, intervalo, última/próxima execução, duração, quantidade de execuções e falhas, comentários e estado.
- Coluna **Situação** e cores: desabilitado (cinza), atrasado/possivelmente travado (vermelho) e rodando há mais de 1 hora (laranja). As comparações de datas são feitas no banco, respeitando o fuso horário.
- Duplo clique abre a ação do job no editor de texto; menu de contexto para copiar a ação ou as linhas.

### DBLINKs (`DatabaseLinksPage`)
- Lista os database links de `ALL_DB_LINKS` e testa a conectividade de **todos** ou dos **selecionados**, mostrando "TESTE OK" (verde) ou a mensagem de erro (vermelho) em cada linha conforme os testes terminam.
- Cada link é fechado após o teste, evitando o erro de limite de links abertos (ORA-02020) ao testar muitos de uma vez.

### Arquivos auxiliares
Os arquivos `ScriptLock01.sql`, `ScriptLock02.sql`, `Lista_Usuarios2.txt` e `ListaNomesAd.txt` são procurados primeiro em `%APPDATA%\OracleTools2026` e depois na pasta do executável. Como a pasta de instalação não tem permissão de escrita, o `ListaNomesAd.txt` é sempre gravado em `%APPDATA%\OracleTools2026`. O instalador copia `ScriptLock01.sql` e `ScriptLock02.sql` (fontes em `OracleTools2026\Instalador\AppData\`) para `%APPDATA%\OracleTools2026` do usuário que executa a instalação, sem sobrescrever versões já existentes.

**Log de diagnóstico:** o arquivo `%APPDATA%\OracleTools2026\diagnostico.log` registra os erros das operações, as exceções não tratadas e, com a pilha de chamadas, toda exceção .NET no momento em que é lançada. As exceções lançadas são limitadas a 1000 por execução. Isso serve para investigar falhas do WinUI que fecham o programa sem mensagem. Os argumentos da linha de comando (usuário e senha) não são gravados, só o nome da ferramenta. Acima de 5 MB, o log vai para `diagnostico.old.log` na próxima abertura.

### Ainda não migradas
Detalhes de role, controle de concorrência, backups de objetos, alerta baseado em consulta, agendamento de scripts.

## Execução por linha de comando

```
OracleTools2026.exe <FERRAMENTA> [usuario senha alias_tns] [nome]
```

| Argumento | Ferramenta |
|-----------|------------|
| `EXTRACT_DDL_SOURCE` | Extrair DDL de objetos |
| `EXTRACT_DDL_USER` | Extrair script de usuários |
| `DETALHES_USER` | Detalhes de um usuário (aceita o nome do usuário como 5º argumento) |
| `PROCURA_LOCK_BANCO` | Procurar lock |
| `SESSOES` | Sessões ativas |
| `JOBS_DE_BANCO` | Jobs de banco |
| `DBLINKS` | DBLINKs |
| `EXTRACT_SENIOR` | Exportar artefatos Senior |
| `AUDITORIA_SENIOR` | Auditar artefatos Senior (não usa o banco) |

Sem argumento ou com um argumento desconhecido, abre a janela principal. Com uma ferramenta, ela abre sozinha numa janela própria. Com usuário, senha e alias, a ferramenta já abre conectada (Sessões, Jobs e DBLINKs já listam ao abrir; Detalhes de um usuário já pesquisa o usuário informado).

## Conexão e preferências

- O login tem três formas de informar o banco, nenhuma exige Oracle Client instalado:
  - **Básico**: host, porta e service name ou SID (com SID o programa monta o descritor, pois o EZConnect não aceita SID).
  - **TNS (tnsnames.ora)**: aliases do `tnsnames.ora`, cujo caminho o usuário seleciona na primeira vez (a pasta do arquivo é usada como `TNS_ADMIN` do driver).
  - **EZConnect / Descritor**: `host:porta/serviço` (ex.: `localhost:1521/ORCLPDB1`) ou o descritor completo `(DESCRIPTION=(ADDRESS=...)(CONNECT_DATA=...))`, útil para RAC/failover.
- **Conectar como** Normal, `SYSDBA` ou `SYSOPER` (ex.: `SYS` num banco local no Docker). Também é aceito `SYS AS SYSDBA` no campo usuário e na linha de comando (entre aspas).
- Na linha de comando, o 4º argumento pode ser um alias TNS, um EZConnect ou um descritor.
- As preferências ficam no registro em `HKEY_CURRENT_USER\Software\ORACLE_Tools\Parametros`, **as mesmas chaves do OracleTools original**: caminho do tnsnames, último login, pasta padrão de extração, opções de cabeçalho e de mensagens de erro, filtro SQL de usuários, conexões salvas do Oracle e do Active Directory (encriptadas, no mesmo formato do original). A auditoria Senior guarda a pasta aberta na chave nova `PastaArtefatosSenior`.
- As telas de usuários consultam as views `DBA_*` (`DBA_USERS`, `DBA_TS_QUOTAS`, `DBA_SYS_PRIVS`, `DBA_ROLE_PRIVS`, `DBA_TAB_PRIVS`, `DBA_COL_PRIVS`, `DBA_PROFILES`), o que exige `SELECT_CATALOG_ROLE` ou privilégio equivalente.
- Os parâmetros podem ser editados em **Parâmetros**, no rodapé do menu lateral da janela principal (as conexões salvas, encriptadas, aparecem só para leitura).

## Requisitos

- Windows 10 (versão 2004 ou superior) ou Windows 11, x64.
- .NET 10 Runtime x64 (o .NET 10 Desktop Runtime também serve, pois o inclui). O Windows App SDK vai junto com o programa.
- Acesso de rede ao banco Oracle (o `tnsnames.ora` é opcional).

## Compilação

Abra `OracleTools2026.slnx` no Visual Studio 2026 (ou superior), com a carga de trabalho de desenvolvimento de aplicativos WinUI, e compile na plataforma **x64**. Os pacotes NuGet são restaurados automaticamente.

```bash
dotnet build OracleTools2026.slnx -c Release -p:Platform=x64
```

## Instalador

Instalador para Windows x64 gerado com [Inno Setup](https://jrsoftware.org/isinfo.php). Instala em `C:\Program Files\OracleTools2026`, cria atalho no menu Iniciar (e, opcionalmente, na área de trabalho). A desinstalação remove tudo isso; as preferências no registro (`HKCU\Software\ORACLE_Tools`) são mantidas, pois são compartilhadas com o OracleTools original.

O computador de destino precisa ter o **.NET 10 Runtime** x64 (ou o Desktop Runtime) instalado. O Windows App SDK é copiado junto com o programa (instalação self-contained do Windows App SDK), sem instalador separado.

Para gerar (requer o `iscc` do Inno Setup no PATH):

1. Atualize a versão em `OracleTools2026\Instalador\Instalador.iss` (`AppVersion` e `OutputBaseFilename`) em `OracleTools2026\OracleTools2026.csproj` (`AssemblyVersion`, `FileVersion` e `InformationalVersion`) e em `OracleTools2026\app.manifest` (`assemblyIdentity version`, no formato `X.Y.Z.0`).
2. Execute `Release.cmd` na raiz: compila a solução em Release, apaga o instalador anterior e gera `OracleTools2026\Instalador\OracleTools2026-X.Y.Z.exe`.
