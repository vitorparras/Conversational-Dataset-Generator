# 0082 — A mutação muta só o módulo inteiro

> Decisão vigente. 2026-12-14. Substitui a [0059](0059-mutacao-do-diff-e-noturna.md) quanto à
> mutação no Build remoto e a [0062](0062-partes-da-mutacao-de-content.md) quanto ao número de
> partes de Content e da escrita. Substituída pela
> [0095](0095-argumento-fora-da-regua-e-partes-pelo-tempo.md) quanto ao corte das partes de Content.

## Contexto

A [0065](0065-portao-rapido-e-regua-noturna.md) tirou a mutação do pull request, e a mutação do
diff da 0059 ficou só na opção de mutação do Build remoto. As partes de três áreas subiram por
medições feitas nela: `Core.Persistence.Content` de 48 para 96 e `Core.Persistence.Content.Writing`
de 24 para 68, as duas fixadas pela 0062, e `Core.Persistence.Ingestion` de 12 para 30. Com elas, a
matriz da régua noturna chegou a 256 jobs, o limite da matriz do GitHub que a
[014](../operacao/014-modulos-criticos-e-pisos.md) dá, e uma área crítica nova não cabe mais.

## Decisão

**A mutação muta sempre o módulo inteiro, só na régua noturna e na execução manual da 0065.** O
modo do diff sai inteiro: a opção `--base` de `tools/ci/mutate.py` e a mutação do Build remoto.

**`Core.Persistence.Content` muta em 48 partes, `Core.Persistence.Content.Writing` em 24 e
`Core.Persistence.Ingestion` em 12**, as contagens da noturna inteira que o arquivo de cada área
registra. A matriz cai para 146 jobs.

O resto da 0059 que a 0065 manteve, a mutação noturna e a issue por módulo, continua valendo.

## Alternativas recusadas

| Opção | Por quê |
|---|---|
| Partir a matriz em duas | É acréscimo à régua, que a 0065 congela |
| Manter a mutação do diff no Build remoto | Fixa partes por um run que nenhum portão exige, e a matriz não comporta área nova |

## Consequências

Antes do merge, só a execução manual da régua muta; o Build remoto confere build, formato e
testes. Uma parte que volte a passar dos 20 minutos da [017](../operacao/017-teste-de-mutacao.md)
na noturna inteira sobe só a sua área, como a [039](../operacao/039-repartir-a-mutacao.md) manda.

O que piora: medir a mutação de um arquivo antes do merge exige a execução manual inteira, que
ocupa as máquinas com centenas de frações, como a 0065 descreve.

## O que reabre esta decisão

Uma parte de uma das três áreas acima dos 20 minutos na noturna inteira, ou área nova que leve a
matriz de novo perto dos 256 jobs.
