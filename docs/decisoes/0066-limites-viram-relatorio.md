# 0066 — Limites de tamanho viram relatório

> Decisão vigente. 2026-12-09. Substitui a [0040](0040-principios-de-codigo.md) e a
> [0054](0054-teto-por-fatia-e-migracao-por-data.md) quanto a reprovar por tamanho. Substituída
> pela [0070](0070-tamanho-do-pr-deixa-de-ser-medido.md) no item 3, o teto do pull request, e no
> pr_size que reprova sem base ou com o diff ilegível, e pela
> [0072](0072-um-modulo-por-assunto-no-servico.md) quanto a uma classe pública por arquivo no
> Python do serviço de linguagem.

## Contexto

Os limites numéricos da [0040](0040-principios-de-codigo.md) e o teto da
[0054](0054-teto-por-fatia-e-migracao-por-data.md) reprovavam o PR. Para caber neles, o código
passou a picar classes em parciais, trocar parâmetros por tuplas e criar constantes sem sentido.
O número passou a pesar mais que a leitura, e o PR esperava por ajuste que não melhorava nada.

## Decisão

**Tamanho é medido e relatado; não reprova.** Valem como relatório, no log do passo e, na
verificação contínua, no resumo do job:

1. Arquivo até 250 linhas, método até 40, até 4 parâmetros e aninhamento até 2 níveis, no núcleo
   (`Core.Tests.Architecture`), no serviço (`language-service/tests/architecture/`) e em `tools/`
   (`tools/tests/architecture/`).
2. Documento até 60 linhas (a verificação `size` de `tools/verify-docs`).
3. O teto do PR (pr_size): o teto da fatia, o limite duro de 1.500 linhas e a issue ilegível.
   Substituído pela [0070](0070-tamanho-do-pr-deixa-de-ser-medido.md): o tamanho do PR deixa de ser medido.

Os números continuam sendo a referência da revisão. Seguem reprovando: uma classe pública por
arquivo, tipo nomeado em vez de tupla em assinatura pública, pr_size sem base ou com o diff
ilegível (substituído pela [0070](0070-tamanho-do-pr-deixa-de-ser-medido.md)), e a ordem das migrações (`tools/ci/migration_order.sh`). No ruff, os parâmetros saem
da conta (`PLR0913`, `PLR0917`). Seguem também os limites padrão do Sonar no núcleo (S104, S107,
S134, S138: 1.000 linhas, 7 parâmetros, 3 níveis, 80 linhas por método), bem acima destes; decidir
é outra issue.

## Alternativas recusadas

- **Subir os números:** o código voltaria a encostar no teto novo, com as mesmas distorções.
- **Apagar a medição:** perde o sinal de onde a leitura está pesando, que a revisão usa.

## Consequências

Um arquivo grande passa no PR e aparece no relatório. **Piora:** sem barreira, o tamanho depende
da revisão; o relatório de cada PR é o que a revisão lê para decidir.

## O que reabre esta decisão

Arquivos e métodos crescendo de PR em PR sem que a revisão os aponte.

Ver [regras de escrita](../regras-de-escrita.md).
