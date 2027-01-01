# 0097 — Os testes de `Core.Host` com banco rodam numa perna própria

> Decisão vigente. 2026-12-23. Exceção à régua congelada da [0065](0065-portao-rapido-e-regua-noturna.md).
> Substituída pela [0124](0124-server-guarantees-com-banco-em-perna-propria.md) quanto ao número de
> pernas dos testes com banco e ao que a perna dos outros projetos deixa de fora.

## Contexto

O job "Testes do núcleo (com banco)" roda numa só máquina todos os projetos com teste de banco, um
por processador. Em 25 execuções de pull request, as 16 aprovadas levaram de 16 a 25 minutos, três
reprovadas passaram de 26, outras três reprovaram antes de 23, duas foram canceladas perto dos 9, e
uma foi cortada no teto de 30 com `Core.Host.Tests` ainda rodando
([#1544](https://github.com/vitorparras/Conversational-Dataset-Generator/issues/1544)). Havia nela
um teste vermelho de outro projeto, que já tinha terminado e não explica o corte.

`Core.Host.Tests` decide esse tempo: nas cinco execuções lidas em que terminou, começou entre os
primeiros, acabou por último ou a menos de meio minuto do último e levou de 18 a 25 minutos,
disputando a máquina com os outros. O segundo mais longo, `Core.Persistence.ServerGuarantees.Tests`,
levou de 7 a 13.

A 0065 congela a CI, salvo simplificar ou remover.

## Decisão

**Os testes de banco de `Core.Host.Tests` rodam numa perna própria da matriz, ao lado da perna com
todos os outros projetos.** Os testes são os mesmos, cada um roda uma vez, e o teto continua em 30
minutos por perna.

As duas pernas nomeiam o mesmo projeto: uma roda só ele, e a outra, todos menos ele. O projeto novo
com teste de banco cai na segunda sem que ninguém edite uma lista. Se o projeto nomeado sumir ou
ficar sem teste de banco, as duas pernas reprovam.

A cobertura junta os relatórios de todas as pernas, e o job que a mede só passa com todas verdes.

## Alternativas recusadas

| Opção | Por quê |
|---|---|
| Subir o teto de 30 minutos | Esconde a espera e deixa o pull request mais lento |
| Listar os projetos de cada perna | O projeto novo fica fora das duas até alguém lembrar da lista |
| Dividir `Core.Host.Tests` por classe | Pede uma lista de classes, com o mesmo defeito |

## Consequências

Cada pull request ocupa uma máquina a mais, que baixa o build e monta a imagem do banco de novo. O
tempo da perna de `Core.Host.Tests` cresce com o projeto: dividir de novo pede outra decisão.

## O que reabre esta decisão

Uma das duas pernas voltar a passar de 25 minutos sem teste com defeito.
