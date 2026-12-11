# 020 — O código no repositório

> Operacional. 2026-10-29.

Onde cada parte do código vive, os comandos que a verificam e o que reprova. Os limites estão nas
[regras de código](../regras-de-codigo.md); o detalhe de cada passo, na
[059](059-verificacao-local-e-ci.md).

## Árvore

| Pasta | O que vive lá |
|---|---|
| `core/` | O núcleo .NET: a solução `core/Core.slnx`, `core/src` e `core/tests` |
| `language-service/` | O serviço de linguagem Python: `language-service/src/language_service` |
| `tools/` | `ci`, `verify-docs`, `build-service`, `database` e os testes deles |

O núcleo tem projetos em `core/src`: `Core.Platform` (registro, configuração, partida),
`Core.Boundary.Contracts` e `Core.Boundary` (a fronteira com o serviço), `Core.Ingestion` e
`Core.Ingestion.Contracts` (a ingestão), `Core.Persistence` (o banco) e `Core.Host`, o executável
que os compõe. Cada um tem o teste de mesmo nome em `core/tests`, e os `Contracts` são testados com
o módulo; há ainda `Core.Tests.Architecture`, `Core.Tests.Integration`, `Core.Tests.Properties` e
`Core.Tests.Support`. Os testes do serviço ficam em `language-service/tests`.

## Fronteiras

O desenho está em [fronteiras e contratos](../arquitetura/002-fronteiras.md). No código, o
`Core.Tests.Architecture` impõe: um módulo alcança outro só pelo `Contracts` ou pela plataforma, a
plataforma não alcança módulo, e só o `Core.Host` alcança todos. Núcleo e serviço só se falam por
HTTP em `127.0.0.1`, e o segredo da conversa entra no serviço pela entrada padrão.

## Comandos

Da raiz do repositório. Cada script de `tools/ci` é o mesmo que a verificação contínua chama.

| Comando | O que faz |
|---|---|
| `python tools/dev/check.py` | Antes do push: os scripts de `tools/ci` que chamam os jobs de que depende o job `gate` de `.github/workflows/verify-code.yml`, na mesma ordem, a documentação e o título dos commits novos (Conventional Commits, até 72); build, testes e formato só nos projetos que o diff alcança, um por vez, pela trava `maquina.lock` da pasta temporária, que `CDG_MACHINE_LOCK` desloca para dividi-la com outra ferramenta; o script ou job que pede banco, o serviço ou ferramenta fixada da CI sai nomeado como "na CI" |
| `python tools/ci/canaries.py --base origin/main` | Os canários do `Core.Tests.Architecture`; com `--base`, os de build só se o diff alcança arquivo que o build lê |
| `python tools/ci/tools_tests.py` | Os testes de `tools/`, sob o `coverage` quando instalado |
| `python tools/ci/package.py` e `python tools/ci/offline_start.py` | Os passos da noite: a publicação reproduzível de cada alvo e a partida sem rede |
| `bash tools/ci/ai_attribution.sh origin/main` e `bash tools/ci/migration_order.sh origin/main` | A atribuição a IA nos commits e a ordem das migrações, contra a base |
| `python tools/ci/changes.py --base origin/main` | Se o diff pede os jobs pesados da CI |
| `python tools/ci/mutate.py --modules --base origin/main` | Os jobs de mutação que o diff alcança; `--module <job>` muta um deles |
| `python tools/verify-docs/verify.py` | A verificação de texto |
| `dotnet test core/Core.slnx` | Os testes do núcleo, inclusive o `Core.Tests.Architecture`; na CI, as pernas sem banco, com banco, da arquitetura e dos canários (`tools/ci/canaries.py`) rodam em paralelo |
| `uv run --directory language-service pytest` | Os testes do serviço |
| `python -m ruff check --config ruff.toml tools language-service` e `python -m pyright tools language-service` | O lint e os tipos das ferramentas e do serviço; o formato, com `python -m ruff format --check --config ruff.toml` |
| `docker compose up -d --wait` | A instalação inteira pelo `compose.yml` da raiz, com o `.env` copiado do `.env.example`; `database` no fim sobe só o banco, como no [README](../../README_PT-BR.md) |

## O que reprova

- A régua de código, pelo `Core.Tests.Architecture` e pelo `ruff`, salvo o tamanho, só relatado
  ([0066](../decisoes/0066-limites-viram-relatorio.md)); formatação por `dotnet format` e `ruff`.
- A cobertura abaixo do piso da [014](014-modulos-criticos-e-pisos.md), julgada por
  `tools/ci/floors.py`.
- A mutação de módulo crítico acima do teto de sobreviventes ou de tempo, da
  [017](017-teste-de-mutacao.md).
- O teste que sobe o serviço real sem a marca `Category=RealService`.
- A migração fora de ordem ou alterada (`tools/ci/migration_order.sh`).
- O commit que credita um assistente de IA (`tools/ci/ai_attribution.sh`).
- Segredo (`tools/ci/secrets.sh`) e achado de `tools/ci/static_analysis.py`.
- Dependência vulnerável, segredo ou configuração achados por `tools/ci/trivy.sh`, salvo risco
  aceito em `.trivyignore.yaml`, e aviso do `pip-audit` (`tools/ci/pip_audit.sh`).
