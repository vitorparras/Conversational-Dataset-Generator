# 056 — Medições do peso da mutação

> Operacional. 2026-12-04.

A [039](039-repartir-a-mutacao.md) reparte a mutação de uma área pelo peso dos trechos. Estas são as
medições que fixaram o peso de um mutante de suíte.

## A medição que fixou o primeiro fator (#683)

Na parte 1 de 5 de `Core.Persistence.Content`, 24 mutantes, todos de texto em inicializadores
estáticos, rodaram 304 testes cada um e levaram 22 min 38 s dos 26 min 38 s da parte. Cada um
levou de 43 s a 74 s, e o tempo cresce a cada mutante. O mesmo peso em tokens, em código comum,
levou de 4 a 11 min. Daí o fator, entre 4 e 5. Se a suíte mudar muito, a medição se repete: o
relatório do Stryker em `--verbosity debug` traz o tempo de cada mutante.

## A medição que trocou o fator pelo mutante de suíte (#849)

Em `Core.Persistence.Content`, o preparo de cada parte leva de 4,5 a 5 min. No run 44636875465
(fator de 5 por token), uma parte juntou três elementos estáticos e levou 17,7 min, e o método que
abria toda transação, sozinho, 15,5; ele foi cortado em dois. No run 44646098427 (1000 por
literal), as partes com dois mutantes de suíte e uns 18 tokens levaram de 8,8 a 9 min, e as com um
e 674 tokens, de 11,1 a 18: um mutante de suíte custa uns 2,1 min, e um token, uns 0,011, cerca de
190 tokens; daí 200. O Stryker testa também o que o passo filtra do relatório, como o
`ConfigureAwait(false)` trocado por `true`, e a contagem de gerados não diz o tempo.

## O que o teste do teto prova

`test_no_content_part_holds_a_mutant_of_the_suite_but_the_suite_methods` confere que o modelo de
peso não dá mutante de suíte às partes de `Core.Persistence.Content` fora das que têm os métodos de
suíte, desde que nenhum estático da área guarda valor com mutante (#1086). Ele não mede tempo: o
teto de 20 minutos só é provado pela execução da parte na CI. Se uma parte passar do teto com o
teste verde, é a medição que se repete.
