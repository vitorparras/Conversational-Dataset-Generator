# 0061 — A reexecução numa conversa segue a regra da entrada

> Decisão vigente. 2026-11-30. Complementa a [0057](0057-escopo-do-marcador-e-a-conversa.md) na reexecução numa conversa.

## Contexto

A [0057](0057-escopo-do-marcador-e-a-conversa.md) põe o escopo do marcador na conversa, e a
[0060](0060-correferencia-na-resposta-da-fronteira.md) dá à entrada a regra que diz quais menções
são a mesma pessoa. A reexecução de uma mensagem que já tem mapa só abria o mapa dela: um nome que
a reexecução trazia e o mapa não tinha ganhava marcador novo, mesmo quando outra mensagem da
conversa já dava um à pessoa. A mesma pessoa ficava com dois marcadores na conversa.

## Decisão

**A reexecução de uma mensagem segue a mesma regra da entrada, a da 0060: a mesma pessoa tem um só
marcador na conversa.** Não é exceção ao
[requisito 006](../requisitos/006-pseudonimizacao-preserva-contexto.md): é a regra dele aplicada à
reexecução.

Conversa é o lote de forma declarada conversa; em outro lote, cada item vale como uma conversa e só
o seu mapa abre. Com um nome sem par no mapa da mensagem, abrem os mapas das outras mensagens, na
ordem de chegada, até cada nome ter par de mesmo original e mesmo tipo. O que sobra sem par vai ao
serviço com os brutos e os autores da conversa, e toma o marcador que a própria mensagem tem no
grupo, o do autor do grupo, para pessoa, ou o da primeira mensagem do grupo que tenha um, sempre do
mesmo tipo. Um grupo sem marcador ganha um só marcador novo, mesmo com duas grafias na mesma
mensagem: uma pessoa nova tem um só código. Como na entrada, o apelido ou uma grafia que difere em
mais que caixa ou acento só toma o marcador da pessoa quando o serviço o põe no grupo dela; o
apelido, que a regra por nome da 0060 não liga ao nome, ganha código próprio. É a regra do 006 como
a entrada a aplica, não exceção a ele.

Fundir duas pessoas é o pior erro. Por isso a mensagem é recusada, sem pseudonimizado e com o
motivo, quando outra mensagem pode guardar a pessoa com outra grafia: uma entrada órfã do mesmo tipo
no mapa (ocorrência sem marcador; a de outro tipo não recusa), uma mensagem que não se leu ou, para
pessoa, um autor de mesmo nome sem caixa nem acento. Uma conversa com texto esvaziado desde a
entrada recusa a mensagem com nome sem par, mesmo sem fusão à vista, porque o texto que some pode
ser o que separava duas pessoas. Serviço sem resposta nunca dá marcador novo: a mensagem gasta uma
tentativa.

Cada conteúdo aberto, de qualquer mensagem, grava antes o evento de leitura do sistema, em
definitivo, e o evento fica mesmo se a transação for desfeita. Dois trabalhadores na mesma conversa
terminam com um só marcador: a transação serializável desfaz um, que lê de novo.

## Alternativas recusadas

- **Marcador novo para o nome sem par no mapa da mensagem**, como antes: dá dois marcadores à mesma
  pessoa na conversa, contra a 0057.
- **Recusar todo nome sem par quando outra mensagem tem marcador do mesmo tipo**: recusaria também
  a pessoa realmente nova, e a 0060 já põe o agrupamento no serviço.

## Consequências

A reexecução abre mais conteúdo. No pior caso, num lote de 150, são de cerca de 24.600 a cerca de
25.050 eventos de leitura com dois trabalhadores. É uma conta, sem medição: até 22.500 de mapas
(cada item abrindo os 149 outros), até 447 da carga da conversa por trabalhador, até 450 da recarga
de mensagem cujo mapa mudou e até 150 dos brutos do lote dos itens gravados antes da F3.

## O que reabre

Uma medição que mostre a reexecução de uma conversa grande lenta demais pela leitura dos mapas, ou
um índice sem o original que dê o par sem abrir o mapa, devolve a ordem das leituras à mesa.
