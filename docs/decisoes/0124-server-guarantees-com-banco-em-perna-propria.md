# 0124 — Os testes de `Core.Persistence.ServerGuarantees` com banco rodam numa perna própria

> Decisão vigente. 2027-01-01. Exceção à régua congelada da [0065](0065-portao-rapido-e-regua-noturna.md).

## Contexto

A [0097](0097-core-host-com-banco-em-perna-propria.md) deu perna própria a `Core.Host.Tests` e
deixou numa perna só os outros projetos com teste de banco, hoje 21. Ela se reabre quando uma das
duas voltar a passar de 25 minutos sem teste com defeito. De 31/12/2026 a 01/01/2027, 17 execuções
da perna dos 21 foram até o fim, em 13 a 29 minutos, e 2 foram canceladas no teto de 30. Numa
delas, os 21 projetos já tinham terminado, sem nenhum teste reprovado
([#1709](https://github.com/vitorparras/Conversational-Dataset-Generator/issues/1709)).

`Core.Persistence.ServerGuarantees.Tests` é o projeto mais longo dela: de 7 a 22 minutos nas
execuções lidas, disputando a máquina com os outros.

## Decisão

**Os testes de banco de `Core.Persistence.ServerGuarantees.Tests` rodam numa perna própria da
matriz.** Os de banco passam a ter três pernas: a dele, a de `Core.Host.Tests` e a de todos os
outros projetos. Os testes são os mesmos, cada um roda uma vez, e o teto continua em 30 minutos por
perna.

O resto da 0097 vale para as três. A perna dos outros nomeia os dois projetos que têm perna própria
e roda todos menos eles: o projeto novo cai nela sem que ninguém edite uma lista. Se um projeto
nomeado sumir ou ficar sem teste de banco, a perna dele e a dos outros reprovam.

## Alternativas recusadas

| Opção | Por quê |
|---|---|
| Subir o teto só dessa perna | A 0097 já recusa: esconde a espera e deixa o pull request mais lento |
| Repartir os projetos em duas listas | O projeto novo fica fora das duas até alguém lembrar da lista |

## Consequências

Cada pull request ocupa mais uma máquina, que baixa o build e monta a imagem do banco de novo, e
mostra uma verificação a mais. As verificações obrigatórias não mudam: a perna nova é do job que o
"Portão do pull request" já exige.

## O que reabre esta decisão

Uma das três pernas voltar a passar de 25 minutos sem teste com defeito.
