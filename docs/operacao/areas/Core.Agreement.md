# Concordância

> Operacional. 2026-12-18.

- Projeto/pacote: `Core.Agreement`
- Piso: 90 %
- Crítica: sim
- Fase: 8
- Partes da mutação: 4
- Motivo: Só contas, sem banco e sem texto: a concordância observada sobre o conjunto de categorias,
  a principal, cada dimensão e a fronteira, o kappa por par de pessoas e o alfa da campanha, com a
  base e o que ficou fora dela por motivo (requisito 013), a concordância de cada pessoa consigo,
  tudo com e sem sugestão aceita (requisito 010), o texto que se guarda da medição, onde a
  divergência se concentra e o que dela se pode mostrar, o sorteio da dupla, da carga, da ordem e
  do que volta por semente (requisito 016), e a regra que diz em que duas leituras divergem
  (requisito 012); um número errado sai com a mesma aparência de um certo e
  sustenta a conclusão de quem o lê. É testado pelo `Core.Agreement.Tests`, contra um conjunto
  sintético com respostas calculadas à mão. Inteira, a área passou dos 20 min da noturna (execução
  51320623106), e por isso muta em 4 partes (decisão 0095); com elas, a mais longa levou 13,3 min
  (execução 51478004059).
  Mutantes equivalentes: em `DrawShares.GiveToTwo`, a escolha que aceita não achar dupla, porque
  o sorteio só passa item com duas pessoas livres; em `HiddenRows.Of`, `All` por `Any` na linha
  toda zerada, porque quem pede essa conferência dá uma contagem só por linha.
