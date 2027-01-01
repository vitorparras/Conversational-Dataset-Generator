# Glossário do domínio

> Operacional. 2026-12-16.

- Projeto/pacote: `Core.Persistence.Content.Glossary`
- Piso: 90 %
- Crítica: sim
- Fase: 7
- Partes da mutação: 10
- Motivo: Guarda as entradas e as dúvidas do glossário, seladas e só de inclusão, confere cada
  entrada em segundo plano e recusa a que tem o exemplo inteiro no material do domínio, confere os
  exemplos da versão nova da taxonomia e retira o que aparece no material que chega; cada leitura
  dessa busca é um evento da cadeia antes de o texto ser aberto (requisito 019); separada de
  `Core.Persistence.Content` para que cada mutante rode só os testes dela, dentro do teto da 017.
  Projeto de teste próprio: `Core.Persistence.Content.Glossary.Tests`.
  Com 12 partes, uma ficou com 4 mutantes, e 1 vivo entre eles já passa do limite de sobreviventes,
  e outra passou dos 20 min (run 50043443611); com 10, levaram de 3,2 a 10,6 min
  (run 50116939949).
  Mutantes equivalentes: em `GlossaryDoubts.ReadOpenAsync` e `GlossaryEntries.ReadAsync`, o bloco
  vazio no `catch` que devolve `null` no fim do método, porque o método então devolve o valor
  padrão, que também é `null`;
  em `ExampleTurn.TakeAsync`, o valor lido de cada linha, `true` por `false`, porque quem espera a
  vez ignora o resultado
