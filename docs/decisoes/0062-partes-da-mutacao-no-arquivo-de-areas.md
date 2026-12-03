# 0062 — O número de partes da mutação vive no arquivo de áreas

> Decisão vigente. 2026-12-03. Substitui a [0059](0059-mutacao-do-diff-e-noturna.md) quanto ao
> número de partes do módulo.

## Contexto

O contexto da [0059](0059-mutacao-do-diff-e-noturna.md) diz que `Core.Persistence.Content` muta em
48 partes. A medição do #912 (issue #101) levou a área a 96 partes e a da escrita,
`Core.Persistence.Content.Writing`, de 7 a 24, porque partes passaram dos 20 minutos da
[017](../operacao/017-teste-de-mutacao.md). A medição do #991 levou a escrita a 68. Cada número,
com a medição que o fixou, está no motivo do arquivo da área
([Content](../operacao/areas/Core.Persistence.Content.md),
[escrita](../operacao/areas/Core.Persistence.Content.Writing.md)), e o [README](README.md) proíbe
editar o texto de uma decisão.

## Decisão

**O número de partes de cada área fica só no arquivo da área; decisão cita o arquivo, nunca o
número.** O resto da 0059 vale.

## Alternativas recusadas

| Opção | Por quê |
|---|---|
| Editar o número na 0059 a cada medição | Muda decisão sem substituí-la, contra o README |
| Uma decisão nova a cada medição | A escrita foi de 7 a 24 e a 68 sem mudar o que a 0059 decide |

## Consequências

O texto da 0059 traz 48 partes, que não valem; a linha de autoridade dela aponta para esta. O
número de partes se lê no arquivo da área, campo da [014](../operacao/014-modulos-criticos-e-pisos.md),
e a [039](../operacao/039-repartir-a-mutacao.md) diz como ele reparte a mutação. Piora: quem lê só
a decisão não sabe quanto o módulo pesa hoje.

## O que reabre

Uma regra de decisão que dependa do número de partes de uma área, e não só do arquivo dela, reabre
esta.
