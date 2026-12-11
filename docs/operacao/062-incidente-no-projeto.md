# 062 — Incidente no projeto

> Operacional. 2026-12-10.

Os procedimentos [008](008-incidente-vazamento.md) e [009](009-incidente-cadeia-quebrada.md) valem
para uma instalação com material. Este vale para o projeto: o repositório, as contas que o mantêm e
o que ele publica. Quem conduz é o dono do repositório ([governança](../../GOVERNANCE.md)); quem
relata usa o contato do [SECURITY.md](../../SECURITY.md).

## Em todo caso

Os primeiros passos são os do [008](008-incidente-vazamento.md): anotar a descoberta e não apagar
o que delimita o escopo, aqui o log de execução, o alerta e o histórico. A conversa vai para um
Security Advisory privado do repositório, nunca para issue, pull request ou comentário. Se houver
suspeita de que dado pessoal saiu, vale o [008](008-incidente-vazamento.md) inteiro, com a
comunicação da [0021](../decisoes/0021-comunicacao-de-incidente.md).

## Vulnerabilidade no produto

A triagem atribui a gravidade e o prazo do [SECURITY.md](../../SECURITY.md). A correção chega com
o teste que a prova, e a ameaça entra no [modelo de ameaça](../arquitetura/023-modelo-de-ameaca.md)
com esse teste. O advisory é publicado depois que a correção está nas versões suportadas, com
crédito a quem relatou, se quiser.

## Segredo no repositório

O segredo conta como exposto desde o commit, mesmo em branch apagada ou pull request fechado.
Primeiro revogue e troque na origem; só depois remova. A remoção do histórico segue o
[SECURITY.md](../../SECURITY.md). O `tools/ci/secrets.sh` barra token no pull request
(`test_a_token_in_the_pull_request_fails_naming_rule_file_line_and_commit`) sem levar o valor à
saída (`test_the_secret_value_never_reaches_the_output`).

## Conta ou token comprometido

Revogue sessões, tokens e chaves da conta e troque a senha. No log de auditoria, levante o que a
conta fez desde a última hora confiável: push, workflow, proteção de branch, segredo, aplicativo
instalado, chave de deploy. Cada commit do `main` nesse intervalo é conferido contra o pull request
revisado que o trouxe; o que não tiver origem revisada sai por reversão, em pull request.

## Dependência maliciosa

A versão travada não muda sozinha: a restauração do núcleo é em modo travado
(`test_the_build_job_restores_locked_builds_warnings_as_errors_and_packs_it`), o serviço confere o
`language-service/uv.lock`
(`test_the_environment_comes_from_the_lock_without_changing_it_before_the_tests`) e cada
ação é fixada por SHA (`test_every_action_is_pinned_by_sha_with_a_version_comment`). Volte à
versão anterior por pull
request, troque o que o job que a instalou alcançava e confira se ela entrou em artefato do
`package`; se entrou, o artefato sai e o advisory avisa quem o baixou. Relate o pacote ao registro
de onde veio.

## Fechar

O incidente fecha com a contenção conferida, a correção no `main` e o que mudou escrito: no
procedimento, no modelo de ameaça ou numa regra. O advisory fica como registro.
