# 0063 — O tipo dado pelo reconhecedor separa pessoa de lugar

> Decisão vigente. 2026-12-05. Substitui as decisões 0018 e 0056 quanto ao que separa pessoa de
> lugar.

## Contexto

A [0018](0018-contrato-da-fronteira.md), no contexto (linhas 8 a 11), diz que pessoa e lugar se
separam pela função da palavra na frase, e a [0056](0056-toponimo-vira-marcador.md) (linhas 20 e
21) que é a gramática que separa nome de pessoa de nome de lugar. Em "falei com NOME_A" e "fui para
NOME_A", a ocorrência chega com a mesma classe e a mesma função (nome próprio, oblíquo); o que as
distingue é a preposição, que o contrato não leva.

Desde a 0056, o lugar também vira marcador: as duas ocorrências têm o mesmo destino
(`core/src/Core.Ingestion/Deciding/DestinationPolicy.cs`, linhas 28 a 33). O que muda entre elas
é só o prefixo, PESSOA ou LUGAR, tirado do tipo
(`core/src/Core.Ingestion/Pseudonymizing/MarkerKinds.cs`), e o grupo da
[0060](0060-correferencia-na-resposta-da-fronteira.md) não mistura tipos
(`language-service/src/language_service/recognizers/name_rule.py`).

## Decisão

**O tipo que o reconhecedor dá à ocorrência é o que separa pessoa de lugar; a preposição não
atravessa a fronteira.** A classe gramatical segue separando nome próprio de substantivo comum, e a
função sintática segue no contrato. O tipo vem de uma lista fechada, a mesma no núcleo
(`core/src/Core.Boundary.Contracts/OccurrenceKinds.cs`) e no serviço
(`language-service/src/language_service/recognizers/occurrence_kind.py`), e um teste do serviço
compara as duas.

## Alternativas recusadas

**Levar a preposição no contrato e desempatar por ela no núcleo.** Exige versão nova do contrato,
o campo no serviço, uma regra de preposições no núcleo e mudança na regra do grupo da 0060, que não
mistura tipos. E a preposição não decide sozinha: em "mandei para NOME_A", NOME_A pode ser pessoa. O
reconhecedor já pesa a frase inteira para dar o tipo.

**Deixar a 0018 e a 0056 como estão.** Ficam duas decisões vigentes dizendo que a gramática separa
o que, no código, o tipo separa.

## Consequências

O erro de tipo do reconhecedor vira erro de marcador: uma pessoa lida como lugar recebe LUGAR e fica
fora do grupo do nome dela, mas é pseudonimizada do mesmo jeito. Piora: nada no núcleo corrige o
tipo errado, e a separação vale o que vale o modelo do serviço.

Tipo fora da lista: o núcleo recusa a resposta inteira, e o modelo da resposta do serviço a
recusa.

## O que reabre

Se a medição de um modelo mostrar que ele confunde pessoa e lugar onde a preposição desempataria,
ou se o destino de pessoa e o de lugar voltarem a diferir, a preposição volta à mesa, com versão
nova do contrato.
