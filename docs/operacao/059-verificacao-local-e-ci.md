# 059 — Verificação local e CI

> Operacional. 2026-12-10.

Os comandos e o que cada passo da verificação confere. A árvore e a tabela de comandos estão em
[020](020-codigo-no-repositorio.md).

## Comandos

```
python tools/verify-docs/verify.py
python tools/verify-docs/verify.py --only data,links
python tools/verify-docs/verify.py --list
```

O código passa pelos mesmos scripts que a verificação contínua chama, um por passo, cada um com o
seu relatório e a saída 0 só quando passa:

```
python tools/ci/tools_tests.py
bash tools/ci/migration_order.sh origin/main
```

O portão do pull request tem uma lista só: os jobs de que o job `gate` depende.
`python tools/dev/check.py` roda, na mesma ordem, os scripts shell de `tools/ci` que esses jobs
chamam, e nomeia como "na CI" os testes de `tools/`
([020](020-codigo-no-repositorio.md)). Um script Python novo nesses jobs, que ele não saiba se
nomeia ou cala, o reprova até ganhar lugar nele. O job do navegador roda só na CI.

A CI tem dois níveis ([decisão 0065](../decisoes/0065-portao-rapido-e-regua-noturna.md)). O pull
request roda o portão rápido, e o job "Portão do pull request" é o único check obrigatório de
`.github/workflows/verify-code.yml`. O agendamento diário e a execução manual (`gh workflow run`)
rodam também a mutação, o `package`, o `offline_start`, a pasta do serviço e o `trivy`; antes de
fechar uma fase, a execução manual tem de passar. O `package` roda também o fuzzing dos leitores da
ingestão (`ReaderFuzzTests`, `CDG_FUZZ_CASES` casos); quando reprova, o artefato `fuzz-leitores`
guarda o arquivo que quebrou o leitor, já reduzido pelo CsCheck, e a mensagem com a semente, sem a
pilha.

Num pull request que só muda Markdown de `docs/` ou da raiz que nenhum código, teste ou ferramenta
lê (`git grep` do caminho, da pasta e do nome em `core/`, `language-service/` e `tools/`), e em
`tools/verify-docs`, o job `changes` dá `heavy=false` e o `if:` dispensa os jobs do build e dos
testes; o portão só aceita `skipped` nesse caso. O `verify-docs` é o único código dispensado:
"Verificações de documentação" roda os testes dele e o `ruff` e o `pyright` sobre ele, nas versões
de `tools/ci/lint-requirements.txt`. O `.github/workflows/codeql.yml` usa a mesma
classificação com `--codeql`, só no pull request, e nela o `verify-docs` é código: a análise só é
dispensada quando o diff é só documento, e então o job `dispensed` responde verde pelos nomes
obrigatórios "Análise CodeQL (csharp)" e "(python)"; o push do main e o agendamento sempre
analisam, e só eles leem também `actions` e `javascript-typescript`. Toda análise usa
`security-extended` e `.github/codeql/codeql-config.yml`, que tira os exemplos das regras do
semgrep em `tools/ci/tests/semgrep`. Outro arquivo, workflow, action, diff vazio ou erro dá
`heavy=true`; a execução agendada não classifica. No push do main, `tools/ci/changes.py
--tested-sha <commit> --repository <dono/nome>` pergunta à API se uma execução de PR registrou
a árvore do commit com os obrigatórios verdes: se sim, só rodam o CodeQL e os jobs leves; se
não, também o build e os testes.
O motivo sai no `stderr`: `python tools/ci/changes.py --base origin/main`.

Com `--base`, como no Build remoto, a mutação roda só nos módulos críticos que o diff alcança
(`tools/ci/mutation/reached.py`): o projeto do módulo, um projeto que ele referencia (o grafo
vem dos projetos .NET), o projeto de teste dele, a área dele em `docs/operacao/areas` e, no serviço,
um pacote que ele importa ou um teste que o importa, no head ou na base; teste apagado roda todos.
`Directory.Build.*`, `global.json`, o lock dos pacotes, `uv.lock`, o workflow, `tools/`,
`core/Core.slnx`, um caminho fora do grafo, o diff vazio e qualquer dúvida rodam todos; a agendada
e a manual, sem `--base`, também. `tools/ci/mutate.py --modules --base origin/main` lista os jobs,
com o motivo de cada módulo no `stderr`, e o job o copia para o resumo da execução. Sem módulo
alcançado a matriz fica vazia e o agregado aceita `skipped`, desde
que o `changes` tenha passado; a lista falhar reprova.

O `tools/ci/tools_tests.py` e o lint das ferramentas, que a CI chama direto (`ruff format
--check`, `ruff check` e `pyright` estrito sobre `tools`), exigem `ruff`, `pyright`, `coverage` e
`pyyaml` nas versões de `tools/ci/lint-requirements.txt` (`pip install -r`).

Na CI, o núcleo é restaurado travado e construído com aviso como erro (`dotnet build -warnaserror`),
e os testes rodam com `dotnet test --zero-tests-policy strict`: projeto cujos testes foram todos
pulados não executou teste, e reprova. A perna sem banco testa a solução sem os testes que sobem o
serviço real (trait `Category=RealService`), sem os de banco (`Category=Database`) e sem o
`Core.Tests.Architecture`; `tools/ci/core_tests_by_trait.sh` roda, projeto a projeto, os que têm
teste de uma dessas duas marcas: com banco, cada projeto tem de executar teste; com o serviço real,
basta um. Na perna sem banco, `tools/ci/core_test_reports.sh` confere que cada projeto de teste de
`core/Core.slnx`, fora o que diz `<IsTestProject>false</IsTestProject>`, deixou relatório; por isso,
projeto só com testes de banco reprova ali. A escolha por marca lê o texto: teste marcado
`Category=Database` ou `Category=RealService` fora de arquivo com `[Fact]` ou `[Theory]`, como numa
classe base, não roda em perna nenhuma; hoje os projetos escolhidos coincidem com os que têm esses
testes (8 com banco, 3 com o serviço real). Cada perna escreve Cobertura e TRX na pasta de
`.verify-code/` que o job `dotnet` junta. O `tools/ci/ai_attribution.sh` lê as
mensagens dos commits entre a base e o HEAD e reprova o trailer `Co-authored-by` de assistente de IA
e a linha "Generated with", nomeando o hash e a linha; co-autoria humana e `dependabot[bot]` passam.

A perna da arquitetura verifica também o formato com `dotnet format` em três partes sobre
`core/Core.slnx` (espaço, estilo e analisadores, estes fora de `core/tests`, pela
[0076](../decisoes/0076-analisadores-nos-testes-ao-fim-da-fase.md)): qualquer mudança que o
`.editorconfig` exija reprova. O
job "Testes do núcleo" roda as três pernas em paralelo sobre o pacote do job `build`; ao lado
delas, o job `tools` roda os testes com o serviço real, o lint das ferramentas e
`tools/ci/tools_tests.py`, e o `dotnet` mede a cobertura com os relatórios de todos e reprova se
um falhou. Um push no main que reprova abre uma issue com o rótulo `bug`,
citando o commit e a execução; a noturna e a execução manual no main que reprovam abrem uma só,
"main vermelho na régua noturna", e comentam nela enquanto segue aberta. O token do job "Issue do
main vermelho" só escreve issues deste repositório (`issues: write`).

A action `restore-dotnet-tools` instala na CI as ferramentas .NET dos dois manifestos, o
ReportGenerator e o Stryker.NET: baixa o nupkg de cada uma, recusa o que não confira com a soma
SHA-512 fixada nela e restaura só dessa pasta local. Versão nova no manifesto pede a soma nova na
action, ou a instalação reprova.

Os jobs `dotnet` e `python` juntam os relatórios de `.verify-code/` com o ReportGenerator na
versão de `.config/dotnet-tools.json`, instalado por essa action: ele escreve o Cobertura
mesclado e o resumo por projeto ou pacote, posto no resumo do job; `tools/ci/tools_tests.py` só mede
com o `coverage` do mesmo arquivo de requisitos instalado. Depois, `python tools/ci/floors.py
<Cobertura mesclado> <relatórios lidos>...` reprova a área de `docs/operacao/areas/` abaixo do piso,
o código medido sem área, o projeto ou pacote sem arquivo de área ou que nenhum relatório leu, e o
relatório que não se lê. Cada linha conta uma vez, coberta se rodou em algum relatório. Nenhuma
medição de outra execução é guardada nem comparada: a queda que não cruza o piso não aparece.

O job `secrets` roda `tools/ci/secrets.sh` com o `gitleaks` que a action `install-gitleaks` baixa
na versão fixada, recusando o pacote cuja soma SHA-256 não confira. No pull request ele lê
`<base>..HEAD`, todos os commits da branch, inclusive os trazidos por merge; no push, só o
histórico de HEAD; sem argumento, o histórico inteiro. O comentário `gitleaks:allow` não dispensa
nada. Os testes de `tools/` usam o mesmo binário. A única permissão são os marcadores sintéticos
`ZQX-…`, em `.gitleaks.toml`.

O job `trivy` roda `tools/ci/trivy.sh` com o `trivy` que a action `install-trivy` baixa na versão
fixada, recusando o pacote cuja soma SHA-256 não confira. Ele varre a árvore inteira em duas
passadas: os lockfiles das duas partes, transitivas e de desenvolvimento inclusive, em toda
severidade; segredos e Dockerfile em HIGH e CRITICAL. Achado sem correção só passa com risco
aceito em `.trivyignore.yaml`, num caminho exato, com prazo e motivo; o script aceita só a forma
do exemplo no arquivo, recusa o risco a que falte um deles ou que venha em outra, e lista cada
risco aceito antes da varredura. Exceção só vale ali: antes da varredura, ele recusa os arquivos
trivy.yaml e trivy-secret.yaml na raiz e o comentário `trivy:ignore` ou `tfsec:ignore` em qualquer
outro. Vencido o prazo, o achado volta a reprovar. O segredo sai mascarado. Nenhum código sai da
máquina: ele só baixa o banco de vulnerabilidades e as regras de configuração, com telemetria e
checagem de versão desligadas. Não analisa workflows. No mesmo job,
`tools/ci/pip_audit.sh` audita a árvore travada do serviço com o `pip-audit` de
`tools/ci/audit-requirements.txt`, a segunda fonte de avisos; ele não lê risco aceito, e o
aviso que só ele vê se corrige no lock.

À noite, depois que `tools/ci/compose_up.sh` sobe a instalação, o job `offline_start` roda
`tools/ci/trivy.sh --images` nas imagens do compose da raiz. A imagem reprova só em
vulnerabilidade HIGH ou CRITICAL que já tenha correção, porque a base traz toda noite achados sem
correção; o risco aceito vem do mesmo `.trivyignore.yaml`. O pacote do sistema da imagem não tem
caminho exato e não cabe ali: a correção vem do `apt-get upgrade` do estágio final de cada imagem,
até que um digest novo da base a traga (#1224). A dependência de linguagem achada na imagem
tem o caminho de dentro dela, e é esse que a exceção leva, nunca o do repositório: no serviço,
`language-service/python/lib/python3.12/site-packages/<pacote>.dist-info/METADATA`, e não o
`uv.lock`. A licença não reprova,
porque não há política de licenças. O SBOM CycloneDX e a tabela de licenças de cada imagem ficam
no artefato `trivy-imagens` por 14 dias.

No mesmo job, `tools/ci/compose_up.sh --keep` deixa a instalação de pé e `tools/ci/zap.sh` roda a
linha de base passiva do OWASP ZAP (o zap-baseline.py da imagem oficial, fixada por digest), contra
o núcleo em `https://127.0.0.1:5000`: um minuto de spider sem login, e só as regras passivas julgam
o que voltou; nada é atacado. Reprova alerta em WARN ou FAIL e o ZAP que não conclui. A exceção vive
só em `tools/ci/zap-regras.tsv`, que rebaixa a regra a IGNORE ou INFO com um motivo que cite a issue
ou a decisão que a aceita; o script recusa outra forma e lista cada exceção antes da varredura. O
ZAP aceita qualquer certificado do alvo; quem confere o do núcleo contra a autoridade gerada é o
curl de `tools/ci/compose_up.sh`. Os relatórios em HTML, JSON e Markdown ficam no artefato `zap`
por 14 dias; se o `zap.sh` cai antes de criar a pasta, o upload só avisa, e a falha a ler é a dele.

O job `static_analysis` roda `tools/ci/static_analysis.py`, que chama o `semgrep` de
`tools/ci/static-analysis-requirements.txt` (`pip install -r`) com as regras próprias de
`tools/ci/semgrep`, lidas do disco e com métricas desligadas, sobre `core`,
`language-service` e `tools`, testes inclusive. Antes da
varredura, o `semgrep --test` confere cada regra contra os exemplos marcados em
`tools/ci/tests/semgrep`. Achado que não é defeito se dispensa no ponto, com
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

A mutação roda sobre exatamente as áreas que o campo Crítica de `docs/operacao/areas/` marca
`sim`, um job da matriz por módulo ou parte (`tools/ci/mutate.py --module <job>`), e julga, pelos
números de `docs/operacao/017-teste-de-mutacao.md`, a parcela de sobreviventes por módulo e o
tempo por linguagem. Cada sobrevivente sai com arquivo, linha e alteração. A suíte que conta em
cada módulo é a do projeto dele; no serviço, só os arquivos de teste que o importam. No núcleo
roda o Stryker.NET fixado em `core/dotnet-tools.json`; no serviço,
o mutmut de `language-service/uv.lock`, que exige o `uv` de
`tools/ci/service-requirements.txt` e **só roda no Linux**: em outra plataforma a mutação
pula o serviço com aviso. A configuração das duas ferramentas é gerada a cada execução na pasta de
saída do verificador, a partir da tabela; uma seção `[tool.mutmut]` em
`language-service/pyproject.toml`, ou noutro arquivo igual do serviço, reprova, porque o mutmut a
leria no lugar dela. Cada linguagem é cortada no teto.

O job `properties` roda as propriedades das duas linguagens (no núcleo, `dotnet test` com a trait
`Kind=Property`; no serviço, `pytest -m property`), e `tools/ci/tests_ran.py` reprova o lado que não
executou nenhuma. O passo `offline_start` sobe o núcleo publicado em contêineres, só com o loopback,
sob `strace`, e reprova a conexão externa, a consulta de DNS e a partida que não chega à linha de
pronto.

O teste de arquitetura em `core/tests/Core.Tests.Architecture` impõe as regras de código a cada
construção; as fixtures que ele reprova de propósito ficam em `core/tests/fixtures/code-rules`, fora
de qualquer projeto.

Os testes de banco dos projetos `Core.Persistence*.Tests` de `core/tests`, um por área mais o da
área-mãe, e de `core/tests/Core.Tests.Integration` constroem a mesma imagem com Testcontainers e
senhas aleatórias. Sem Docker, os testes de banco saltam com o aviso "Docker indisponível: teste de
banco saltado"; com `CI=true`, como na verificação contínua, eles rodam sempre, e a falta de
Docker reprova.

## Serviço de linguagem

Na CI, o job `python` chama as ferramentas direto: `uv sync --locked` cria o ambiente a partir do
`uv.lock`, sem alterá-lo; o `pytest` roda sob o `coverage` e grava o relatório de testes e a
cobertura em `.verify-code/`, na pasta `service`, onde o ReportGenerator e o
`tools/ci/floors.py` os leem;
`tools/ci/tests_ran.py` reprova a execução em que todo teste saltou. Depois, mesmo que um reprove,
rodam `tools/ci/noqa_reason.py` (o `# noqa` de regra S sem motivo), `ruff format --check`, `ruff
check` e o `pyright` estrito, que lê o ambiente criado pelo `uv sync`. Exigem `uv` na versão de
`tools/ci/service-requirements.txt`.
