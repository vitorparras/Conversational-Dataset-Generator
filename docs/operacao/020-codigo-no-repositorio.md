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
| `tools/` | `verify-code`, `verify-docs`, `ci`, `build-service`, `database` e os testes deles |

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

Da raiz do repositório. Cada passo do `verify-code` é a mesma conferência da verificação contínua.

| Comando | O que faz |
|---|---|
| `python tools/dev/check.py` | Antes do push: os passos do portão do pull request, lidos do job `gate` de `.github/workflows/verify-code.yml` e na mesma ordem, depois os scripts de `tools/ci` que esses jobs chamam, a documentação e o título dos commits novos (Conventional Commits, até 72); build, testes e formato só nos projetos que o diff alcança, um por vez, pela trava `maquina.lock` da pasta temporária, que `CDG_MACHINE_LOCK` desloca para dividi-la com outra ferramenta; o passo que pede banco, o serviço ou ferramenta fixada da CI sai nomeado como "na CI" |
| `python tools/verify-code/verify.py` | Todos os passos que não pedem `--base`, na ordem da CI |
| `python tools/verify-code/verify.py --list` | Lista os passos |
| `python tools/verify-code/verify.py --step <nome>` | Um passo; veja a ordem em `--list` |
| `bash tools/ci/ai_attribution.sh origin/main` e `bash tools/ci/migration_order.sh origin/main` | A atribuição a IA nos commits e a ordem das migrações, contra a base |
| `python tools/verify-code/verify.py --changes --base origin/main` | Se o diff pede os jobs pesados da CI |
| `python tools/ci/mutate.py --modules --base origin/main` | Os jobs de mutação que o diff alcança; `--module <job>` muta um deles |
| `python tools/verify-docs/verify.py` | A verificação de texto |
| `dotnet test core/Core.slnx` | Os testes do núcleo, inclusive o `Core.Tests.Architecture`; na CI, as pernas sem banco, com banco, da arquitetura e dos canários (`--step test_build_canaries`) rodam em paralelo |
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
