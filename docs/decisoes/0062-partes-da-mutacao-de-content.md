# 0062 — As partes da mutação de Content e da escrita

> Decisão substituída por [0082](0082-mutacao-so-do-modulo-inteiro.md). 2026-12-03. Substitui a
> [0059](0059-mutacao-do-diff-e-noturna.md) quanto ao número de partes do módulo.

## Contexto

A [0059](0059-mutacao-do-diff-e-noturna.md) conta com `Core.Persistence.Content` em 48 partes. Na
medição do #912, com 48, quatro das partes do diff passaram dos 20 minutos da
[017](../operacao/017-teste-de-mutacao.md). Na do #991, uma parte da escrita também passou. As
medições estão nos arquivos de área de [Content](../operacao/areas/Core.Persistence.Content.md) e da
[escrita](../operacao/areas/Core.Persistence.Content.Writing.md).

## Decisão

**Mute `Core.Persistence.Content` em 96 partes e `Core.Persistence.Content.Writing` em 68.** O resto
da 0059 vale.

## Alternativas recusadas

| Opção | Por quê |
|---|---|
| Manter as 48 partes de Content | Partes do diff passam do teto da 017 |
| Menos partes na escrita | Cada parte fica com mais mutantes, e uma já passou do teto |

## Consequências

Cada parte leva menos mutantes, e a mutação completa abre mais jobs. A escrita fica no limite do
teto, com o limite conhecido que o arquivo da área descreve.

## O que reabre

Uma medição que peça outro número de partes em uma das duas áreas.
