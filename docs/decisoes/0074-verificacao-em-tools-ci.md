# 0074 — A verificação de código mora em tools/ci

> Decisão vigente. 2026-12-11. Substitui a [0070](0070-tamanho-do-pr-deixa-de-ser-medido.md) e a
> [0073](0073-prova-da-regua-deixa-de-rodar.md) só na frase que cita a pasta do executor próprio.

## Contexto

A 0070 e a 0073 nomeiam, no contexto, a pasta do executor próprio da verificação de código, que
dá lugar a ferramentas prontas e scripts curtos. Na troca, a pasta sai: os passos que ficam viram
scripts de `tools/ci`, chamados direto pelos workflows
([#1105](https://github.com/vitorparras/Conversational-Dataset-Generator/issues/1105)). As duas
decisões citam um caminho que deixa de existir, e o texto de decisão vigente só muda por decisão
nova.

## Decisão

**Onde a 0070 e a 0073 citam a pasta tools/verify-code, leia-se `tools/ci`.** O resto das duas
continua como está.

## Alternativas recusadas

- **Tirar as crases do caminho nas duas decisões:** é editar o texto de decisão vigente, que só
  muda por decisão nova.
- **Isentar as decisões da checagem de referências:** enfraquece um check para acomodar um
  caminho.

## Consequências

O caminho da verificação de código passa a ser `tools/ci` também para as duas decisões.
**Piora:** quem lê a 0070 ou a 0073 encontra um caminho que não existe e precisa desta decisão
para achar o atual.

## O que reabre esta decisão

A verificação de código sair de `tools/ci`.

Ver [regras de escrita](../regras-de-escrita.md).
