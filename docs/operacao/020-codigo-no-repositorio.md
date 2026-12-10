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
| `tools/` | `verify-code`, `verify-docs`, `build-service`, `database` e os testes deles |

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
| `python tools/dev/check.py` | Antes do push: os passos do portão do pull request, lidos do job `gate` de `.github/workflows/verify-code.yml` e na mesma ordem, depois a documentação e o título dos commits novos (Conventional Commits, até 72); build, testes e formato só nos projetos que o diff alcança, um por vez, pela trava `maquina.lock` da pasta temporária, que `CDG_MACHINE_LOCK` desloca para dividi-la com outra ferramenta; o passo que pede banco, o serviço ou ferramenta fixada da CI sai nomeado como "na CI" |
| `python tools/verify-code/verify.py` | Todos os passos que não pedem `--base`, na ordem da CI |
| `python tools/verify-code/verify.py --list` | Lista os passos |
| `python tools/verify-code/verify.py --step <nome>` | Um passo; veja a ordem em `--list` |
| `python tools/verify-code/verify.py --step pr_size migration_order ai_attribution --base origin/main` | Tamanho, migração e atribuição; o teto vem da issue do `CDG_PR_BODY` (`gh` autenticado), e editar a issue ou o corpo do PR não roda o job de novo: refaça-o ou empurre outro commit |
| `python tools/verify-code/verify.py --changes --base origin/main` | Se o diff pede os jobs pesados da CI |
| `python tools/verify-code/verify.py --mutation-modules --base origin/main` | Os módulos de mutação que o diff alcança |
| `python tools/verify-docs/verify.py` | A verificação de texto |
| `dotnet test core/Core.slnx` | Os testes do núcleo, inclusive o `Core.Tests.Architecture`; na CI, `test_core` (sem banco), `--step test_core_database`, `test_architecture` e `--step test_build_canaries` rodam em pernas paralelas |
| `uv run --directory language-service pytest` | Os testes do serviço |
| `DATABASE_TLS_DIR=<pasta> docker compose -f tools/database/compose.yml up` | O banco de desenvolvimento; a pasta tem o `server.crt` e o `server.key` que o [README](../../README_PT-BR.md) ensina a gerar |

## O que reprova

- A régua de código, pelo `Core.Tests.Architecture` e pelo `ruff`, salvo o tamanho, só relatado
  ([0066](../decisoes/0066-limites-viram-relatorio.md)); formatação por `dotnet format` e `ruff`.
- A cobertura abaixo do piso da [014](014-modulos-criticos-e-pisos.md), lida pelo passo `floors`.
- A mutação de módulo crítico acima do teto de sobreviventes ou de tempo, da
  [017](017-teste-de-mutacao.md).
- O teste que sobe o serviço real sem a marca `Category=RealService`.
- A migração fora de ordem ou alterada (`migration_order`); o teto da fatia (`pr_size`) é relatado.
- O commit com `Co-authored-by` de assistente de IA ou a linha "Generated with" (`ai_attribution`).
- Segredo (`secrets`), dependência vulnerável (`dependencies`) e achado do `trivy` ou do
  `static_analysis`, salvo risco aceito em `tools/verify-code/accepted-risks.toml`.
- Uma régua que aceita o defeito semeado: o passo `ruler_proof` planta o defeito e exige a recusa.
