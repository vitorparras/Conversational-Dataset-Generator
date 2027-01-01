# 0123 — O parecer conta a leitura escolhida que não decidiu como o conjunto conta

> Decisão vigente. 2027-01-01. Substitui a 0121 só quanto a como o parecer e o andamento contam.

## Contexto

A [0121](0121-leitura-sem-decisao-escolhida-pela-arbitragem.md) diz que é não decidível no conjunto
o item em que a arbitragem escolheu a leitura que não decidiu. O parecer e o acervo seguiam contando
esse item como divergência resolvida, e o manifesto podia ter mais não decidíveis que o parecer da
mesma campanha.

## Decisão

**O parecer e o acervo contam esse item como não decidível, pela mesma regra do conjunto: a
divergência só é resolvida quando a leitura escolhida decidiu.**

- No parecer, ele conta entre os excluídos, com o motivo da leitura escolhida, e sai das
  divergências resolvidas (`OpinionAndFileCountTheSameUndecided`).
- A coluna, o filtro e a página do item do acervo dizem "não decidível"
  (`ListingFiltersByEachStateOfDivergence`).
- No andamento nenhum número muda. "Decididos por todos" já inclui os não decidíveis, e a tela passa
  a dizer isso. Um número só deles, ao lado desse total, daria o dos outros por subtração.
- O parecer já emitido de uma campanha com item desses passa a desatualizado, sem números, e a tela
  diz que o conjunto, ou a forma de contá-lo, mudou. O das outras campanhas continua valendo
  (`OnlyTheOpinionOfACampaignWithAnUndecidedChosenIsOutdatedByTheNewCount`).
- O parecer guarda por qual regra contou, e a regra das contagens pequenas compara os pareceres da
  campanha sabendo disso (`OpinionsAreWeighedEachByWhereItCountsTheChosenThatDidNotDecide`). O
  parecer sem essa marca é lido como da regra antiga
  (`OpinionWithoutTheMarkIsWeighedAsOneThatCountsTheChosenThatDidNotDecideAsResolved`).
- O teste sorteado das telas passou a cobrir um parecer da regra antiga seguido de um da nova
  (`OpinionsOfBeforeAndAfterTheUndecidedWereLeftOutGiveNoSmallGroupBack`).

O arquivo do conjunto não muda, e o resto da 0121 continua valendo.

## Alternativas recusadas

| Opção | Por quê |
|---|---|
| Mostrar os não decidíveis no andamento | Devolve por subtração o que a regra das telas esconde |
| Manter válido o parecer antigo | Ele diria um número, e o conjunto entregue, outro |
| Desatualizar todos os pareceres | Obrigaria a emitir de novo onde nenhuma contagem mudou |

## Consequências

- O parecer e o manifesto da mesma campanha contam os mesmos não decidíveis.
- **Piora:** o parecer emitido antes da mudança, em campanha anterior com item desses, trava a
  exportação dela sem conserto, porque só a última campanha do domínio recebe parecer. A conferência
  a fazer antes do primeiro dado real está na
  [057](../operacao/057-abrir-o-envio-numa-instalacao-nova.md#se-a-instalação-já-teve-campanha).
- **Piora:** na última campanha com item desses, a Avaliação precisa emitir outro parecer.

## O que reabre esta decisão

- Aparecer campanha anterior, com dado real, travada por um parecer da regra antiga. Aí volta a
  opção de permitir parecer novo em campanha anterior.
