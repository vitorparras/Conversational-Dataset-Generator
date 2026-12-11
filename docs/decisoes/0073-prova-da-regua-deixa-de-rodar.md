# 0073 — A prova da régua deixa de rodar à noite

> Decisão vigente. 2026-12-11. Substitui a [0065](0065-portao-rapido-e-regua-noturna.md) quanto à
> prova da régua entre os jobs da régua pesada. Substituída pela
> [0074](0074-verificacao-em-tools-ci.md) na pasta do executor.

## Contexto

A [0065](0065-portao-rapido-e-regua-noturna.md) pôs a prova da régua na régua pesada, que roda no
agendamento e na execução manual. O job plantava defeitos conhecidos numa cópia descartável do
repositório, uma propriedade falsa, a comparação do segredo invertida, código sem teste e testes
vazios, e reprovava se a régua aceitasse algum. Ele chamava os passos do executor próprio,
`tools/verify-code`, que dá lugar a ferramentas prontas e scripts curtos
([#1106](https://github.com/vitorparras/Conversational-Dataset-Generator/issues/1106)). A mesma 0065
congela a régua "salvo simplificar ou remover" (linha 34).

## Decisão

**A prova da régua deixa de existir na régua pesada.** O job, o passo que plantava os defeitos e os
seus testes saem. Os demais jobs da régua pesada continuam como a 0065 diz.

## Alternativas recusadas

- **Reescrever a prova sobre as ferramentas prontas:** seria uma verificação nova, e a régua
  congelada só admite simplificar ou remover.
- **Manter o executor só para a prova:** deixa o executor vivo por um job que roda à noite.

## Consequências

Os defeitos plantados passam a ser conferidos no pull request de ensaio de cada troca de peça, nunca
mesclado, e não mais a cada noite. **Piora:** uma régua que deixe de reprovar algum deles depois da
troca só aparece quando um defeito real passar.

## O que reabre esta decisão

Um defeito da lista que chegue ao main sem que a régua o tenha reprovado.

Ver [regras de escrita](../regras-de-escrita.md).
