# 0083 — A principal derivada do empate é gravada como valor

> Decisão vigente. 2026-12-14. Substitui a 0031 quanto à principal derivada quando a ordem muda.

## Contexto

A [0031](0031-desempate-da-principal.md) decide que, no empate, a principal é a primeira do conjunto
na ordem da taxonomia, e tira daí uma consequência: reordenar a taxonomia muda a principal das
anotações anteriores cuja principal foi derivada. A
[0016](0016-mudanca-de-taxonomia-com-anotacao-existente.md) diz o contrário: a anotação é imutável,
atada à versão sob a qual foi feita, e mudar a taxonomia nunca a reescreve. As duas vigentes não
cabem juntas, e a gravação da anotação ([fase 7](../roadmap/007-anotacao.md)) precisa de uma.

## Decisão

**A principal derivada do empate é gravada como valor na anotação, atada à versão da taxonomia
sob a qual foi feita.** O núcleo a deriva no momento da gravação, pela ordem dessa versão, e a
anotação guarda a principal e o fato de ter sido derivada. Reordenar a taxonomia depois não muda
nenhuma anotação gravada.

O restante da 0031 continua: quem anota escolhe a principal ou declara empate, o empate deriva a
primeira na ordem da taxonomia, e a anotação registra se a principal foi escolhida ou derivada.

## Alternativas recusadas

| Opção | Por quê |
|---|---|
| Recalcular sempre pela ordem atual, como diz a 0031 | Contraria a 0016, e a principal recalculada deixa de ser a que a pessoa viu ao gravar |
| Substituir a 0016 para admitir a reescrita | Toda anotação passaria a depender da versão atual, e a medida de concordância perderia a base fixa |

## Consequências

Duas anotações do mesmo conjunto, feitas sob versões de ordem diferente, podem ter principais
derivadas diferentes. A comparação entre versões segue o regime da 0016, e a ordem continua sendo
parte versionada da taxonomia.

O que piora: quem quiser a principal pela ordem nova precisa derivá-la de novo na leitura, a partir
das categorias e do fato de ter sido derivada, e não a encontra pronta.

## O que reabre esta decisão

Uma necessidade de análise que exija a principal pela ordem atual em toda anotação, sem a versão
sob a qual foi feita.
