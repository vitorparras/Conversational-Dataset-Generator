# Conversational Dataset Generator

Ferramenta para construir **bases conversacionais anotadas em português brasileiro**: ingestão de
formatos variados, sanitização, pseudonimização que preserva contexto, anotação humana assistida,
validação por métricas de concordância e exportação de datasets rastreáveis.

O domínio **forense/criminal é o estudo de caso mais restritivo**, não o escopo da ferramenta.

Projeto de pesquisa aplicada em processamento de linguagem natural para o português
brasileiro.

## Estado

Fases 1 e 2 do [roadmap](docs/roadmap/README.md) concluídas: a
[fundação verificável](docs/roadmap/001-fundacao-verificavel.md) (o núcleo em .NET, o serviço de
linguagem em Python, o banco de desenvolvimento e o aparato que os verifica) e a
[custódia e cifra](docs/roadmap/002-custodia-e-cifra.md). A próxima é a
[ingestão](docs/roadmap/003-ingestao.md). Não há ainda módulo de domínio nem material real; a árvore
e os comandos estão em [020](docs/operacao/020-codigo-no-repositorio.md).

O ensaio de subida numa máquina recém-preparada, por uma pessoa, é critério de término da
[fase 10](docs/roadmap/010-segundo-dominio.md) e segue nas issues
[#50](https://github.com/vitorparras/Conversational-Dataset-Generator/issues/50) e
[#264](https://github.com/vitorparras/Conversational-Dataset-Generator/issues/264).

## Como isto funciona

| Onde | O que vive lá |
|---|---|
| `docs/` | **A fonte da verdade.** Requisitos, decisões, políticas, arquitetura |
| Issues | As tarefas para chegar ao que `docs/` descreve |

Toda mudança passa por pull request com aprovação do dono do repositório, e a verificação
automática precisa passar. Ver [`CONTRIBUTING.md`](CONTRIBUTING.md), e [`AGENTS.md`](AGENTS.md) para
a hierarquia de autoridade entre os documentos.

## Verificação local

```
python tools/verify-docs/verify.py
python tools/verify-docs/verify.py --only data,links
python tools/verify-docs/verify.py --list
```

O código passa pelo mesmo comando que a verificação contínua executa, na mesma ordem:

```
python tools/verify-code/verify.py
python tools/verify-code/verify.py --list
python tools/verify-code/verify.py --step pr_size migration_order --base origin/main
```

A CI tem dois níveis ([decisão 0065](docs/decisoes/0065-portao-rapido-e-regua-noturna.md)). O
pull request roda o portão rápido, e o job "Portão do pull request" é o único check obrigatório de
`.github/workflows/verify-code.yml`. O agendamento diário e a execução manual (`gh workflow run`)
rodam também a mutação, o `package`, o `offline_start`, a pasta do serviço, o `ruler_proof`, o
`dependencies` e o `trivy`; antes de fechar uma fase, a execução manual tem de passar.

Num pull request que só muda Markdown de `docs/` ou da raiz que nenhum código, teste ou ferramenta
lê (`git grep` do caminho, da pasta e do nome em `core/`, `language-service/` e `tools/`), o job
`changes` dá `heavy=false` e o `if:` dispensa os jobs do build e dos testes; o portão só aceita
`skipped` nesse caso. Outro arquivo, diff vazio ou erro dá `heavy=true`; a execução agendada não
classifica. No push do main, `--changes --tested-sha <commit> --repository
<dono/nome>` pergunta à API se uma execução de PR registrou a árvore do commit com os obrigatórios
verdes: se sim, só rodam o CodeQL, os jobs leves e a promoção da cobertura; se não, também o build
e os testes.
O motivo sai no `stderr`: `verify.py --changes --base origin/main`.

Com `--base`, como no Build remoto, a mutação roda só nos módulos críticos que o diff alcança
(`tools/verify-code/steps/reach.py`): o projeto do módulo, um projeto que ele referencia (o grafo
vem dos projetos .NET), o projeto de teste dele, a área dele em `docs/operacao/areas` e, no serviço,
um pacote que ele importa ou um teste que o importa, no head ou na base; teste apagado roda todos.
`Directory.Build.*`, `global.json`, o lock dos pacotes, `uv.lock`, o workflow, `tools/verify-code`,
`core/Core.slnx`, um caminho fora do grafo, o diff vazio e qualquer dúvida rodam todos; a agendada
e a manual, sem `--base`, também. `verify.py --mutation-modules --base origin/main` lista os jobs,
com o motivo de cada módulo no `stderr`, e o job o copia para o resumo da execução. Sem módulo
alcançado a matriz fica vazia e o agregado aceita `skipped`, desde
que o `changes` tenha passado; a lista falhar reprova.

A ordem é única: `--step test_core` sozinho, em árvore limpa, falha porque testa com `--no-build`;
`build_core` vem antes, e a execução sem argumento segue essa ordem. Os passos `lint_tools` e
`test_tools` exigem `ruff`, `pyright`, `coverage` e `pyyaml` nas versões de
`tools/verify-code/lint-requirements.txt` (`pip install -r`).

O passo `test_core` deixa de fora os testes que sobem o serviço real (trait `Category=RealService`)
e passa sem `uv`; o passo `test_real_service` roda só esses, com `uv` instalado, lista os testes
pulados com o motivo e escreve a cobertura que o `coverage` soma à do `test_core` antes do
`floors`. O passo `ai_attribution` lê as mensagens dos commits entre a base e o HEAD
(`--base origin/main`) e reprova o trailer `Co-authored-by` de assistente de IA e a linha "Generated
with", nomeando o hash e a linha; co-autoria humana e `dependabot[bot]` passam.

O `test_core` também deixa de fora os testes de banco (trait `Category=Database`), que
`--step test_core_database` roda; cada um exige teste só dos projetos que têm testes da sua parte.
O `test_architecture` deixa os canários (traits `Category=BuildCanary` e
`Category=ProductionCanary`) para `--step test_build_canaries`. Na CI, o job "Testes do núcleo" roda
os quatro em pernas paralelas sobre o pacote do job `build`, e a perna da arquitetura roda também o
`format_core`; o `dotnet` mede a cobertura com os relatórios delas e reprova se uma falhou. Com
`--base`, `--step test_build_canaries` dispensa os canários de build (os de produção sempre rodam)
se o diff não alcança arquivo que o build lê: projeto, .props, .targets, .rsp, .editorconfig,
.globalconfig, `core/BannedSymbols.txt`, `global.json`, nuget.config, o próprio
`Core.Tests.Architecture` e as fixtures de `core/tests/fixtures/code-rules`, o próprio passo e o
`.github/workflows/verify-code.yml`. Um push no main que reprova abre uma issue com o rótulo `bug`,
citando o commit e a execução; a noturna e a execução manual no main que reprovam abrem uma só,
"main vermelho na régua noturna", e comentam nela enquanto segue aberta. O token do job "Issue do
main vermelho" só escreve issues deste repositório (`issues: write`).

O passo `coverage` publica a cobertura por área de `docs/operacao/areas/`
a partir dos relatórios presentes em `.verify-code/`; `test_tools` só mede com o `coverage` do
mesmo arquivo de requisitos instalado. O passo `floors` reprova a área abaixo do piso, o código
medido sem área e o projeto ou pacote sem arquivo de área ou que nenhum relatório leu, como em
`python tools/verify-code/verify.py --step build_service test_service coverage floors`; com
`--previous` apontando para uma cópia do by-area.md de outra execução, avisa a queda que não cruza
o piso.

Na CI, o push no `main` guarda o by-area.md dos jobs `dotnet` e `python` em cache
(`cobertura-<job>-<sha>`) e como artefato (`cobertura-<job>-<sha>`, 90 dias), que é o registro do
número medido. No pull request, cada job restaura o cache mais recente do `main` e roda o `floors`
com `--previous`: a queda por área que não cruza o piso aparece no resumo do job e como aviso do
pull request, sem reprovar. Sem cache (o `main` ainda não guardou, ou o cache expirou depois de 7
dias sem uso), o `floors` roda sem `--previous`, diz no resumo que não há medição para comparar e
não reprova; o artefato permanece, e a comparação volta no próximo push no `main`.

O passo `secrets` roda o `gitleaks` na versão fixada em `tools/verify-code/steps/gitleaks_binary.py`
e recusa um binário cuja soma SHA-256 não confira; sem `--base` varre o histórico inteiro. Os testes
de `tools/` o usam. A única permissão são os marcadores sintéticos `ZQX-…`, em `.gitleaks.toml`.

O passo `trivy`, também de binário fixado, varre lockfiles, segredos e Dockerfile; HIGH e CRITICAL
reprovam, a menos que `tools/verify-code/accepted-risks.toml` os aceite com prazo e motivo.
Nenhum código sai da máquina: ele só baixa o banco de vulnerabilidades e as regras de
configuração, com telemetria e checagem de versão desligadas. Não analisa workflows.

O passo `static_analysis` roda o `semgrep` de `tools/verify-code/static-analysis-requirements.txt`
(`pip install -r`) com as regras próprias de `tools/verify-code/semgrep`, lidas do disco e com
métricas desligadas, sobre `core`, `language-service` e `tools`, testes inclusive. Antes da
varredura, o `semgrep --test` confere cada regra contra os exemplos marcados em
`tools/verify-code/tests/semgrep`. Achado que não é defeito se dispensa no ponto, com
`nosemgrep: <regra> <motivo>` num comentário na linha ou na anterior; em `core/src`, nunca.

O passo `package` clona o commit de HEAD duas vezes numa pasta temporária, nunca a árvore de
trabalho, e publica em cada cópia o executável único de `linux-x64` e o de `win-x64`, com
restauração travada e a propriedade ContinuousIntegrationBuild, que troca o caminho da cópia por
um fixo. Reprova se um arquivo publicado diferir entre as duas, nomeado pelo caminho relativo; se a
pasta de um alvo tiver algo além do executável e do arquivo de configuração
`core/src/Core.Host/appsettings.json`; se o executável não declarar o commit, a árvore limpa e o
alvo, ou não carregar a plataforma de execução; ou se o núcleo construído para um alvo diferente da
máquina, e rodado nela, não recusar subir com o código 69. Fora do passo,
`core/Directory.Build.props` só liga essa propriedade na CI, e a depuração local vê os caminhos
reais.
Na CI, o mesmo job repete o passo sem rede, com o cache HTTP do NuGet vazio: a construção só usa
pacotes já baixados. Por isso `core/Directory.Packages.props` deixa a auditoria do NuGet desligada:
ela consulta a fonte quando o cache de vulnerabilidades vence, em cerca de 30 minutos.

O passo `mutation` roda o teste de mutação sobre exatamente as áreas que o campo Crítica de
`docs/operacao/areas/` marca `sim` e julga, pelos números de
`docs/operacao/017-teste-de-mutacao.md`, a parcela de sobreviventes por módulo e o tempo por
linguagem. Cada sobrevivente sai com arquivo, linha e alteração. A suíte que conta em cada módulo é
a do projeto dele; no serviço, só os arquivos de teste que o importam. No núcleo roda o
Stryker.NET fixado em `core/dotnet-tools.json`; no serviço,
o mutmut de `language-service/uv.lock`, que exige o `uv` de
`tools/verify-code/service-requirements.txt` e **só roda no Linux**: em outra plataforma o passo
pula o serviço com aviso. A configuração das duas ferramentas é gerada a cada execução na pasta de
saída do verificador, a partir da tabela; uma seção `[tool.mutmut]` em
`language-service/pyproject.toml`, ou noutro arquivo igual do serviço, reprova, porque o mutmut a
leria no lugar dela. Cada linguagem é cortada no teto. Com a máquina livre, o passo soma cerca de
4 minutos à execução sem argumento.

O passo `format_core` roda `dotnet format core/Core.slnx --verify-no-changes`: qualquer mudança que
o `.editorconfig` exija reprova. O passo `properties` roda as propriedades das duas linguagens (no
núcleo, a trait `Kind=Property`; no serviço, a marca `property`) e reprova o lado que não executou
nenhuma. O passo `offline_start` sobe o núcleo publicado em contêineres, só com o loopback, sob
`strace`, e reprova a conexão externa, a consulta de DNS e a partida que não chega à linha de
pronto. O passo `ruler_proof` planta, numa cópia descartável, uma propriedade falsa, um defeito em
módulo crítico, código sem teste e testes fracos, e exige que a régua recuse cada um.

O passo `dependencies` audita a árvore completa das duas partes, transitivas inclusive, com a
auditoria do NuGet e o `pip-audit` de `tools/verify-code/audit-requirements.txt`. Lock ausente ou
base de vulnerabilidades fora de alcance reprovam: sem rede e sem base recente em cache, o passo
nunca passa. Achado sem correção só passa com risco aceito naquele mesmo arquivo; no núcleo, também
com o item NuGetAuditSuppress do mesmo aviso em `core/Directory.Packages.props`.

## Núcleo

O núcleo é uma solução .NET em `core/Core.slnx`. A versão exata do SDK está em `global.json`, e a
única fonte de pacotes, em `core/nuget.config`. Os comandos abaixo rodam a partir da raiz do
repositório, nesta ordem:

```
dotnet restore --locked-mode core/Core.slnx
dotnet build core/Core.slnx
dotnet test core/Core.slnx
```

A partida pede o banco de desenvolvimento ([Banco de dados de desenvolvimento](#banco-de-dados-de-desenvolvimento))
de pé e o esquema já aplicado pelo `migrate` ([016](docs/operacao/016-migracao-do-esquema.md)).
Primeiro, sozinha, a senha do papel `app` (a `DATABASE_APP_PASSWORD` do banco), que o `read` pede
sem mostrar e que, sem `export`, só chega ao `dotnet run`:

```
read -rs SENHA_APP
```

Depois:

```
PY="$(uv run --frozen --project language-service python -c 'import sys; print(sys.executable)')"
KEYS="$(mktemp -d)"; ( umask 077; head -c 32 /dev/urandom | base64 > "$KEYS/chave"; : > "$KEYS/rotulos"
  printf '1:%s\n' "$(head -c 32 /dev/urandom | base64)" > "$KEYS/epocas"
  "$PY" -c 'import uuid; print(uuid.uuid4())' > "$KEYS/instalacao" )
SERVERLOG="$(mktemp -d)"; : > "$SERVERLOG/postgresql.csv"
( cd "$KEYS" && MSYS_NO_PATHCONV=1 openssl req -x509 -newkey ec -pkeyopt ec_paramgen_curve:prime256v1 -nodes \
  -subj /CN=localhost -days 30 -keyout tls.key -out tls.crt 2> /dev/null )
export DOTNET_ENVIRONMENT=Development
CDG_DATABASE__PASSWORD="$SENHA_APP" dotnet run --project core/src/Core.Host -- --Host:Urls=https://127.0.0.1:5080 \
  --Installation:Kind=demonstracao --Passwords:WorkFactor=ITERACOES --Session:IdleTimeout=00:30:00 \
  --Session:AbsoluteTimeout=08:00:00 --Ingestion:Conditions=restrita,intermediaria,permissiva --Custody:VerificationInterval=00:05:00 \
  --Custody:SealSituation=Manual --Custody:InstallationId="$(cat "$KEYS/instalacao")" \
  --MasterKey:File="$KEYS/chave" --MasterKey:LabelsFile="$KEYS/rotulos" --MasterKey:EpochsFile="$KEYS/epocas" \
  --Tls:CertificateFile="$KEYS/tls.crt" --Tls:KeyFile="$KEYS/tls.key" \
  --Database:Host=127.0.0.1:5432 --Database:Name=cdg --Database:Username=app --Database:RootCertificateFile="$TLSDB/root.crt" \
  --Audit:ServerLogDirectory="$SERVERLOG" --Audit:CompareInterval=01:00:00 --LanguageService:Executable="$PY"
```

No Git Bash, o `MSYS_NO_PATHCONV=1` impede que o `-subj /CN=localhost` vire caminho do Windows;
como ele desliga a conversão de todos os argumentos, o `openssl` roda dentro de `$KEYS`, com nomes
relativos. Nos outros shells a variável não tem efeito.

`Tls:CertificateFile` e `Tls:KeyFile` são obrigatórias ao servir, sem valor padrão, e levam os
caminhos do certificado e da chave privada, ambos em PEM e a chave sem senha. O núcleo só escuta em
`https://`, também no loopback: não há porta em claro, e um pedido em claro não recebe conteúdo. Um
`Host:Urls` com `http://` recusa a configuração. A partida recusa, nomeando o que viu, arquivo
ausente, PEM ilegível, certificado e chave que não formam par, certificado vencido ou ainda não
válido, e a chave com permissão aberta a quem não é o dono ou dentro da pasta do executável. O
certificado autoassinado serve à instalação local. O `migrate` não os exige. Resposta traz
`Strict-Transport-Security` (suposição, ver [0046](docs/decisoes/0046-material-do-canal-cifrado.md)).

`Installation:Kind` é obrigatória, sem valor padrão, e só aceita `real` ou `demonstracao`, escritos
assim. A demonstração roda sem cópia de guarda da chave e sem recuperação testada, e diz isso no
nome da instalação (`(DEMONSTRAÇÃO)`), em `/versions`, no detalhe de `/status` (só com sessão de
Administração técnica ou Auditoria; sem sessão, só `alive` e `ready`) e numa linha de aviso na
partida.
A instalação real também declara `Custody:LastRecoveryTest` (data ISO) e `Custody:Holder`, e sem os
dois a partida recusa.

`Passwords:WorkFactor` é obrigatória ao servir, sem valor padrão, e leva o fator de trabalho da
derivação das senhas, um número inteiro de iterações que quem instala escolhe: de 600000 a 10000000
na instalação real e de 1 a 10000000 na demonstração ([0047](docs/decisoes/0047-fator-de-trabalho-das-senhas.md)).
`ITERACOES` acima é marcador. A recusa nomeia a chave e o limite; `/configuration` mostra o valor em
vigor e de onde veio.

`Session:IdleTimeout` e `Session:AbsoluteTimeout` são obrigatórias ao servir, sem valor padrão, e
levam cada uma uma duração maior que zero (`00:30:00`, horas:minutos:segundos, ou `1.00:00:00`, com
dias). A primeira conta o tempo sem atividade e cada pedido a renova; a segunda conta desde a
entrada e nada a renova. Faltando uma, a partida recusa e a nomeia. A sessão vive só na memória do
núcleo: reiniciar encerra todas. `POST /session` entra (`name` e `password`) e entrega o cookie
`__Host-sessao`, com Secure, HttpOnly e SameSite=Strict; `DELETE /session` encerra; `GET /session`
confere. Pedido sem sessão viva recebe 401 com `signIn`, a rota da entrada; levar a pessoa até lá
sem perder o que submeteu espera a interface.

`Audit:ServerLogDirectory` é obrigatória ao servir, sem valor padrão, e leva o caminho absoluto da
pasta onde o servidor de banco escreve o registro `csv` (o `/var/log/postgresql` da imagem de
`tools/database`). A partida recusa pasta ausente, sem arquivo `.csv` ou ilegível ao processo, e o
`migrate` não a exige. O núcleo só lê essa pasta. `GET /audit/server?from=...&to=...` (instantes
com fuso, como `2026-11-01T12:00:00Z`, `from` antes de `to` e no máximo 7 dias) lista, de uma sessão
viva, o que o servidor registrou no intervalo: hora, papel, banco, classe, comando e objeto, nunca o
texto do comando; mais de 10000 linhas, ou um intervalo maior, é 400 com o que se aceita. Que a
sessão seja de quem tem a função Auditoria é decisão da fase 6.

O servidor de banco precisa registrar `log_statement = mod`, `log_timezone = UTC` e
`pgaudit.log_relation = on` (a imagem de `tools/database` já faz), e a partida recusa o que falta:
sem o último a linha de auditoria não diz a tabela, e sem os outros o comando recusado, o DDL e o
`TRUNCATE`, não ficam em camada nenhuma, ou o registro não é lido.

`audit-compare` compara esse registro com a cadeia de custódia, sem servir nada:
`nucleo audit-compare --Audit:From=... --Audit:To=... --Audit:ServerLogDirectory=... --Database:...`
(a credencial é a da aplicação). Para cada papel, tabela e comando, confere quantas vezes o
servidor viu o que a cadeia registrou, pelo mapa de `AuditMap` (passo da cadeia ↔ tabela e
comando), e imprime cada diferença com os passos envolvidos. Sai com 0 quando não há diferença
nova e com 20 quando há; uma diferença marcada como conhecida sai com o motivo e não reprova.

`Audit:CompareInterval` é obrigatória ao servir, sem valor padrão, e leva a duração (de `00:01:00`
a `49.00:00:00`, como `01:00:00`) entre duas comparações, feitas pelo próprio núcleo sobre o que
passou desde a anterior, com um minuto de folga para o registro alcançar. Diferença nova vira aviso
no log do núcleo (papel, tabela, comandos, contagens e passos, nunca um comando ou valor), e
`GET /status`, com sessão de Administração técnica ou Auditoria, traz em `auditComparison` o
resultado da última (`Pending`, `Agreed`, `Different` ou `Failed`), quando terminou e quantas
diferenças novas e conhecidas achou; sem sessão, só `alive` e `ready`. O `migrate` não a exige.

`Ingestion:Conditions` é obrigatória ao servir, sem valor padrão, e leva as condições de origem
que a instalação reconhece, separadas por vírgula, da mais restrita para a mais permissiva
(`restrita` acima é exemplo): a posição na lista é a ordem de restrição. Lista vazia, nome repetido
ou que não seja de letras minúsculas, algarismos e sublinhado recusam a partida; o `migrate` não a
exige. Lote aberto sem condição declarada recebe a primeira da lista, e `/configuration` mostra a
lista em vigor, de onde veio, com a mais restrita marcada.

`Ingestion:MaxBytes` é opcional e vale 10485760 (10 MiB): o maior arquivo, em bytes, que uma
submissão aceita. Um arquivo maior é registrado como rejeitado (413) sem ser lido além do limite;
o valor tem de ser inteiro, de 1 a 1073741824, senão recusa a partida.

`Replication:MinLength` e `Replication:MinSenders` são opcionais e valem 20 e 2: o critério do
conteúdo replicado, o mesmo para todo domínio. Um texto vira replicado (é marcado, sem sair do
conjunto) quando tem ao menos `MinLength` pontos de código (de 1 a 100000) e foi enviado por ao
menos `MinSenders` remetentes distintos (de 2 a 1000); valor fora disso recusa a partida.
`/configuration` mostra os dois valores em vigor, com a origem.

`Custody:VerificationInterval` é obrigatória ao servir, sem valor padrão, e leva uma duração maior
que zero, no mesmo formato dos prazos da sessão (`00:05:00`, ou `1.00:00:00`, com dias); o `migrate`
não a exige. Faltando ela, ou levando outra coisa, a partida recusa e a nomeia. O núcleo verifica a
cadeia de custódia assim que sobe e depois uma vez a cada intervalo, uma de cada vez. Não é checagem
de partida: cadeia quebrada não impede a subida, nem muda o `ready`, nem tira a leitura; o veredito
vai ao registro do núcleo, como erro, com a sequência do primeiro evento inconsistente e a
informação de ter ficado registrado ou não. Verificação que não chega ao fim (banco fora, por
exemplo) também vai ao registro, com o tipo da falha, e a próxima sai no intervalo seguinte.
`GET /custody/verification`, de uma sessão viva, devolve a última verificação que a cadeia registrou
(instante, se passou, quantos eventos leu e, se falhou, a sequência do primeiro inconsistente; nada
do conteúdo dos eventos), o intervalo em vigor e `overdue`, verdadeiro quando não há nenhuma
registrada ou quando a última é mais velha que duas vezes o intervalo: "nunca rodou" e "parou de
rodar" não se confundem com "passou". Sem nenhuma registrada, `last` vem nulo. O intervalo também
aparece em `/configuration`.

`Custody:SealSituation` é obrigatória ao servir, sem valor padrão, e declara onde a instalação
guarda o selo da cadeia: `External`, `Internal` ou `Manual`; o `migrate` não a exige. As duas
primeiras exigem `Custody:SealDestination`, um endereço `https`; a manual não tem destino e o
recusa. O núcleo não vê o destino, e a recusa pega só o que a configuração deixa reconhecer como sob
o mesmo controle da base: esquema que não é `https`, caminho de arquivo, `localhost` ou loopback, o
nome ou o endereço da própria máquina, o mesmo servidor do banco e endereço com usuário (que não
aparece na mensagem); a recusa diz qual regra pegou. Qualquer outro destino é declaração da
instalação. `Custody:InstallationId`, também obrigatória ao servir, é o UUID que os selos da
instalação levam; gere um, uma vez, e mantenha o mesmo ao restaurar ou trocar de máquina
([030](docs/operacao/030-selo-manual.md)). `POST /custody/verification`, de uma sessão viva, recebe
`{"seal": "<texto do selo>"}` (a forma `CDG-SELO-2|...`, ou a antiga, `CDG-SELO-1|...`), verifica a
cadeia e a compara com o selo: devolve se os elos fecharam, como a cadeia está contra o selo
(`Holds`, `CountBelowSealed`, contagem menor que a selada, `DigestDiffers`, resumo diferente,
`OtherInstallation`, selo de outra instalação, ou `NotAuthentic`, código que a chave mestra daqui
não dá) e o que essa verificação protege na situação declarada, nunca integridade sem qualificar.
Texto que não é um selo recebe 400 com o motivo, sem verificar nada. Selo desta instalação, com
código que confere, que a cadeia não sustenta grava a verificação como falha, com o motivo, e a
escrita fica bloqueada até a restauração de uma cópia ([009](docs/operacao/009-incidente-cadeia-quebrada.md));
selo de outra instalação, não autêntico, sem identificador ou de antes da restauração registrada
só avisa. O `GET /custody/verification`
traz a situação, o mesmo texto e a data do último selo registrado (`lastSeal`, nula quando não há
nenhum). Na situação `Manual`, `GET /custody/seal` emite o selo do topo, sem gravar nada, e
`POST /custody/seal/confirmation` grava o selo que quem opera guardou, em nome da pessoa da sessão,
se a cadeia tiver aquele evento com aquele resumo; senão, 409 com o motivo e nada gravado. Nos dois
`POST` com selo, corpo acima de 1 KiB recebe 413 sem ser lido. A verificação traz `warning` quando
não há selo ou o último tem mais de 7 dias, e o `/status` traz só esse aviso (`sealWarning`), sem a
data nem o selo, e só com sessão de Administração técnica ou Auditoria; sem sessão, só `alive` e
`ready`.

No `External` e no `Internal`, o núcleo envia o selo ao destino uma vez por dia, por `https` com a
validação padrão do certificado, sem seguir redirecionamento e com 30 s de limite, e só depois do
envio grava o evento `SealRecorded`, que aponta o selo que foi enviado, ainda que a cadeia tenha
crescido entre o envio e a gravação. Se o envio falha (rede, certificado, resposta que não seja 2xx
ou tempo esgotado), nada é gravado, o log diz o motivo e a contagem do selo, nunca o selo, e a
próxima tentativa vem no intervalo seguinte. Ao subir, o núcleo espera o que resta do dia desde o
último selo registrado. A situação `Manual` não envia nada.

Se o servidor de banco cai enquanto grava, o arquivo `csv` que ele escrevia fica terminado numa
linha cortada, sem a quebra de linha, e o servidor segue em outro arquivo. Essa última linha de um
arquivo que já não é o mais recente não vira entrada nem erro: a leitura a deixa de fora e nomeia o
arquivo, em `cutOffFiles` na resposta de `GET /audit/server`, em uma linha `aviso:` do
`audit-compare`, em `auditComparison.cutOffFiles` de `GET /status` (só com sessão de Administração
técnica ou Auditoria; sem sessão, só `alive` e `ready`) e em um aviso no log do núcleo.
Na resposta de `GET /audit/server` e no `audit-compare`, o nome aparece enquanto o arquivo estiver
na janela lida. No `/status`, os nomes ficam até o núcleo reiniciar, cada um uma vez só, na ordem em
que foram vistos, e uma rodada que falha não os apaga; a lista vive só na memória do processo e
volta vazia quando o núcleo sobe de novo. O log tem um aviso por arquivo, na rodada que o lê pela
primeira vez. É só um aviso, e o código de saída do `audit-compare` não muda por causa dele. Não se
mexe no arquivo: o núcleo nunca o escreve, renomeia nem remove, e o que se queira fazer com ele é
decisão de quem opera o servidor. Uma linha ilegível no meio de um
arquivo continua sendo erro, e a última linha do arquivo mais recente, que o servidor ainda pode
estar escrevendo, é lida inteira na leitura seguinte, sem aviso.

`MasterKey:File`, `MasterKey:LabelsFile` e `MasterKey:EpochsFile` são obrigatórias ao servir, sem
valor padrão, e levam os caminhos dos arquivos da chave, dos rótulos e das épocas, nunca a chave. O
núcleo recusa arquivo ausente, com permissão aberta a quem não é o dono do processo, dentro da
pasta do executável, ou fora do formato, e a recusa não mostra o conteúdo. O `migrate` não os
exige. Detalhes em [024](docs/operacao/024-arquivos-de-custodia-da-chave.md).

O núcleo inicia o serviço de linguagem e só abre a porta depois que ele responde. A chave
`LanguageService:Executable` é opcional e serve só ao desenvolvimento: vale apenas com
`DOTNET_ENVIRONMENT=Development`, e fora desse ambiente a chave, se escrita, recusa a partida e é
nomeada na recusa; nenhuma configuração dispensa a conferência da pasta. A chave é o interpretador
do ambiente virtual de `language-service/`, em caminho absoluto, porque `dotnet run` roda a partir
da pasta do projeto; o `$(...)` acima o obtém, e o `uv run --frozen` já cria ou completa o ambiente
a partir de `uv.lock`, com o modelo de português do spaCy. Com a chave, em Development, o
núcleo usa esse executável e não confere a pasta (o registro de inicialização diz que ela não foi
conferida). Sem a chave, usa o interpretador da pasta `language-service/` dentro da pasta do
executável (uma pasta irmã não vale) e, antes de iniciar, confere cada arquivo contra o
`SHA256SUMS`; manifesto ausente, vazio ou ilegível, arquivo ausente ou soma divergente recusa a
partida e nomeia o arquivo (o manifesto, pelo caminho absoluto). O núcleo inicia o interpretador em
modo isolado (`-I`): `PYTHONHOME` e `PYTHONPATH` herdados do ambiente não alcançam o serviço. Os
testes do núcleo usam o mesmo comando para achar o interpretador.
`LanguageService:AnalyzeTimeoutSeconds` (padrão 10, de 1 a 3600 segundos) limita cada análise:
vencido o prazo, o desfecho é serviço indisponível, nunca lista vazia; valor fora desse intervalo
recusa a configuração.

`Recognizer:Kind` escolhe o reconhecedor, e só aceita `http` (padrão) ou `fake`, escritos assim.
Com `http`, o núcleo pergunta ao serviço de linguagem. Com `fake`, não inicia o serviço e decide
pelo próprio texto: cada `ZQX-FAKE-PERSON` vira uma ocorrência; `ZQX-FAKE-NOTHING` dá análise sem
ocorrência; qualquer outro texto fica sem análise, como serviço inalcançável. Com `fake`, a chave
`LanguageService:Executable` e a pasta `language-service/` são dispensáveis. Os testes do núcleo
sobem o host com `fake`; o ensaio contra o serviço real tem `Category=RealService` e é saltado
com aviso quando o `uv` não resolve o ambiente do serviço.

A chave opcional `Host:LogFile` grava o registro também no arquivo que ela nomeia, em caminho
absoluto ou relativo à pasta do executável, com as linhas e a redação do console. Sem ela, o
registro vai só ao console; com ela, um arquivo que não abre para escrita impede a inicialização.
Se a escrita no arquivo falhar depois, por disco cheio, o núcleo avisa uma vez na saída de erro e
segue registrando só no console.

SIGTERM ou CTRL+C encerra o núcleo: ele conclui as requisições em curso, encerra o serviço de
linguagem, fecha o registro e sai com código 0. Uma conferência de inicialização que falha sai com
69, e a configuração recusada, com 78. Uma falha que o encerra ao abrir a porta ou ao servir, como a
porta já ocupada, sai com 70 (salvo memória esgotada ou corrompida, que o processo não relata) e a
saída de erro nomeia o tipo da falha, nunca a mensagem.

Com o núcleo de pé, `https://127.0.0.1:5080/status` responde, sem sessão, só `alive` e `ready`.
Com sessão de Administração técnica ou Auditoria, responde o detalhe: `alive`, `ready`,
`recognizer`, `languageService`, `checkedAt` e `checks[]`, com o reconhecedor em vigor, o estado
atual do serviço de linguagem, quando as conferências terminaram e o resultado de cada conferência
de inicialização; com sessão de outro papel, a mesma 404 da rota inexistente. O resultado de cada
conferência também sai no log da partida, uma linha por conferência, com o nome e o resultado. Se
o processo do serviço termina, `languageService` passa a `Unavailable` e `ready` a falso, e o
núcleo não o reinicia sozinho. Com `fake`, nenhum serviço é vigiado: `languageService`
é `null`, e `ready` depende só das conferências.
`https://127.0.0.1:5080/versions` responde a versão do núcleo, o commit de que ele foi construído e
se a árvore tinha mudança não registrada (`workingTree`, que vale `Unknown` se a construção não
conseguiu perguntar ao `git`); versão que o núcleo não obteve vem `null`, nunca vazia. A
`contractVersion`, a `languageServiceVersion` e a `modelVersion` são as que o serviço de linguagem
informa em `/version`, lidas a cada consulta sem guardar a anterior, e cada uma vem `null` por
conta própria quando o serviço não a informa (campo vazio ou só com espaços conta como ausente).
Com `fake` (sem conexão), com o serviço indisponível, recusando o segredo, fora do tempo ou
respondendo algo que não é versão, as três vêm `null`. O contrato que o serviço informa pode
diferir do que o núcleo fala nas requisições; o relatório mostra o do serviço. A `schemaVersion` é
a versão que a conferência de inicialização confirmou no banco, fixada na partida e não relida a
cada consulta. A mesma lista sai no registro, na linha
`Versões em execução`, com o esquema já preenchido e as três do serviço lidas uma vez, depois que
o serviço tem porta e segredo, sem esperar além do limite de leitura; ausentes aparecem como
`<absent>`.

`POST /analysis` recebe `text` e `language` e analisa o texto pelo reconhecedor em vigor. Análise
concluída responde 200 com `reference`, `occurrences`, `kinds` (contagem por tipo, escrito como o
reconhecedor o escreve) e `modelVersion`. Sem análise, responde 503 com `reference`, `reason` e
`cause`, e nada é gravado. Retomar é pedir de novo com `resumes` igual à `reference` da recusa, e o
registro liga as duas pela referência; `resumes` que não seja um GUID recusa com 400, sem corpo.
Campo desconhecido, ou `text` e `language` ausentes ou nulos, recusam o pedido com 400. `language`
aceita qualquer texto: o núcleo o repassa, e o reconhecedor da Fase 1 o ignora. Como subir e
conferir o núcleo publicado sem cliente HTTP: [021](docs/operacao/021-subir-o-nucleo-publicado.md),
[023](docs/operacao/023-iniciar-o-nucleo-publicado.md) e
[022](docs/operacao/022-conferir-o-nucleo-publicado.md).

Publicado para um alvo, o núcleo é um executável único, com a plataforma de execução dentro dele, e
só o `core/src/Core.Host/appsettings.json` ao lado; o `.github/workflows/package.yml`, disparado à
mão, guarda os dois como artefatos do workflow. O mesmo, para `linux-x64`, a partir da raiz:

```
dotnet restore core/src/Core.Host/Core.Host.csproj --locked-mode -p:RuntimeIdentifier=linux-x64
dotnet publish core/src/Core.Host/Core.Host.csproj --no-restore --configuration Release \
  -p:ContinuousIntegrationBuild=true --runtime linux-x64 --output publish/linux-x64
```

O executável grava o alvo para o qual foi publicado e, posto num destino de outra arquitetura,
como `win-x64` sob emulação num Windows ARM, recusa subir com o código 69, nomeando o alvo e o
destino. Tamanho e tempo de subida medidos estão em
[002](docs/historico/002-medidas-do-artefato.md).

O teste de arquitetura em `core/tests/Core.Tests.Architecture` impõe as regras de código a cada
construção; as fixtures que ele reprova de propósito ficam em `core/tests/fixtures/code-rules`, fora
de qualquer projeto.

As chaves `Database:Host`, `Database:Name` e `Database:Username` e a senha em
`CDG_DATABASE__PASSWORD` (a caixa não importa) são obrigatórias para servir: o núcleo confere as
garantias do banco com o papel `app` antes do serviço de linguagem e recusa iniciar, com o código
78, se faltar alguma, nomeando as que faltam. A porta vai junto, em `Database:Host`
(`servidor:5432`).

A conexão com o banco é sempre cifrada, e o certificado do servidor tem de valer para o nome ou
endereço de `Database:Host` e vir de uma autoridade confiável. `Database:RootCertificateFile`,
opcional, leva o caminho do PEM dessa autoridade; sem ela, vale a confiança do sistema. Arquivo
ausente ou sem certificado recusa a configuração, e um servidor sem TLS ou com certificado que não
se verifica faz a partida recusar. O `$TLSDB` do comando acima vem da seção seguinte.

## Banco de dados de desenvolvimento

A imagem de `tools/database/Dockerfile` é PostgreSQL 17, fixado por digest, com a extensão pgaudit
pré-carregada. O script de `tools/database/init/01-database.sh` cria o banco `cdg`, o papel `owner`,
dono do banco e do esquema, e o papel `app`, que só conecta e não é dono de nada. O compose publica
a porta só em `127.0.0.1` e exige três senhas no ambiente, sem valor em arquivo algum:
`POSTGRES_PASSWORD` (superusuário), `DATABASE_OWNER_PASSWORD` e `DATABASE_APP_PASSWORD`, fora do
prefixo `CDG_`, que o núcleo lê do ambiente e recusa quando não reconhece.

O servidor só sobe com TLS e, pela rede, recusa conexão em claro: `DATABASE_TLS_DIR` nomeia a pasta
com `server.crt` e `server.key`, que o compose copia para um volume com o dono e o modo que o
PostgreSQL exige. Uma autoridade local e o
certificado do servidor para `localhost` e `127.0.0.1` saem assim, e a chave da autoridade se apaga:

```
TLSDB="$(mktemp -d)"; ( cd "$TLSDB" && export MSYS_NO_PATHCONV=1 \
  && openssl req -x509 -newkey ec -pkeyopt ec_paramgen_curve:prime256v1 -nodes -days 30 \
    -subj /CN=cdg-autoridade-local -keyout root.key -out root.crt \
  && openssl req -newkey ec -pkeyopt ec_paramgen_curve:prime256v1 -nodes -subj /CN=localhost \
    -keyout server.key -out server.csr \
  && echo subjectAltName=DNS:localhost,IP:127.0.0.1 > san.ext \
  && openssl x509 -req -in server.csr -CA root.crt -CAkey root.key -CAcreateserial -days 30 \
    -extfile san.ext -out server.crt && rm root.key root.srl server.csr san.ext ) 2> /dev/null
export DATABASE_TLS_DIR="$TLSDB"
```

O servidor registra em `csvlog`, no volume `database-log` (`/var/log/postgresql`, fora do volume
de dados), o que o papel `app` lê e escreve, sem parâmetro de comando nem detalhe de erro. A
partida do núcleo recusa um servidor que registre de outro modo.

```
docker compose -f tools/database/compose.yml up
```

O pgaudit, o TLS e os papéis só entram quando o volume nasce vazio. Um volume criado por imagem
anterior fica como estava, e se recria com `docker compose -f tools/database/compose.yml down -v`,
que apaga os dados.

O esquema é aplicado pelo modo `migrate` do mesmo executável, com a credencial de dono, descrito em
[016](docs/operacao/016-migracao-do-esquema.md); a partida normal só confere a versão.

Os testes de banco dos projetos `Core.Persistence*.Tests` de `core/tests`, um por área mais o da
área-mãe, e de `core/tests/Core.Tests.Integration` constroem a mesma imagem com Testcontainers e
senhas aleatórias. Sem Docker, os testes de banco saltam com o aviso "Docker indisponível: teste de
banco saltado", e `--step test_core_database` lista o projeto e o motivo, passe ou não; com
`CI=true`, como na verificação contínua, eles rodam sempre, e a falta de Docker reprova.

## Serviço de linguagem

O serviço é um projeto Python 3.12 em `language-service/`, com dependências fixadas em
`language-service/uv.lock`; o estilo e a tipagem vêm de `ruff.toml` e `pyrightconfig.json` na
raiz. Ele escuta só em `127.0.0.1` e lê o segredo de inicialização da entrada padrão.
O `uv sync` e o `uv run` instalam os grupos padrão de `language-service/pyproject.toml`:
`dev` e `pt-core-news-md`, o modelo de português do spaCy, sem opção a mais.

```
uv sync --locked --directory language-service
uv run --directory language-service pytest
```

A pasta `language-service/` que o núcleo publicado confere dentro da pasta do executável é
montada por `tools/build-service`, como descreve [018](docs/operacao/018-pasta-do-servico.md).

No comando único, são os passos `build_service`, `test_service` e `lint_service`: exigem `uv` na
versão de `tools/verify-code/service-requirements.txt`; o segundo grava o relatório de testes e a
cobertura dentro da pasta de saída do verificador; o terceiro vem depois do primeiro, que cria o
ambiente que o `pyright` lê.

## Licença

O software é [AGPL-3.0](LICENSE): qualquer um pode usar, estudar, modificar e redistribuir,
inclusive comercialmente, e quem modificar — ou oferecer o sistema como serviço pela rede —
publica as alterações sob a mesma licença.

**O material e os datasets não acompanham o software e não se licenciam.** O acesso é concedido
caso a caso, por contrato que restringe o uso a finalidade acadêmica ou de pesquisa.

## Privacidade

Nenhum dado real acompanha este repositório. Exemplos usam identificadores sintéticos. Nome de
pessoa, texto bruto de amostra, chave e credencial não entram em nenhum arquivo — nem em teste. A
verificação automática reprova o pull request que os contenha.
