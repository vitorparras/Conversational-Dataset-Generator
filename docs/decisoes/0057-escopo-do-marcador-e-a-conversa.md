# 0057 — O escopo do marcador é a conversa

> Decisão vigente. 2026-11-23, emendada em 2026-11-25 e em 2026-11-30.

## Contexto

O [requisito 006](../requisitos/006-pseudonimizacao-preserva-contexto.md) punha o escopo do
marcador no domínio: a mesma pessoa, em qualquer conversa do domínio, com o mesmo marcador. Ligar
conversas exige saber que dois nomes são a mesma pessoa, e o material só traz o nome salvo por quem
exportou: o mesmo contato aparece com nomes diferentes em exportações diferentes, e pessoas
diferentes aparecem com o mesmo nome. Nenhuma fonte do sistema diz quem é quem entre conversas.

A [0012](0012-pseudonimizacao-reversivel.md) pede marca estável para a mesma entidade e a justifica
pelo fio que atravessa a conversa (linhas 19 e 20), sem fixar o escopo. A correferência do serviço
de linguagem diz quais menções são a mesma entidade dentro do texto que recebe, e uma conversa
inteira cabe nesse texto.

## Decisão

**O escopo do marcador é a conversa: as mensagens da mesma conversa compartilham os marcadores,
e um marcador nunca se repete em outra conversa, de nenhum domínio.** O marcador fica preso ao
lote em que a conversa entrou, não a uma mensagem. Nas formas sem fio de conversa
([0005](0005-unidades-de-analise.md)), cada item vale como uma conversa. O requisito 006 passa a
dizer isso no escopo, no primeiro critério e na propriedade; o critério dos dois domínios continua.

## Recusados

**Escopo no domínio.** Ligaria conversas pelo nome salvo, que funde pessoas distintas de mesmo
nome e separa a mesma pessoa salva com dois nomes. A fusão é a pior das duas: dá a duas pessoas o
mesmo marcador, e quem anota lê uma pessoa onde há duas.

**Escopo na mensagem.** Perde quem responde a quem dentro da conversa, que é o que torna a conversa
analisável (0005).

## Consequências

A mesma pessoa em duas conversas recebe dois marcadores: a análise entre conversas (quem intermedia,
quem aparece nas duas pontas) não se faz no acervo, e fica como melhoria futura. Piora o que o
requisito 006 defendia ao pôr o escopo no domínio.

A troca resolve a conversa nela mesma, num só sorteio para todas as mensagens, e não procura
marcador em outros mapas; a reexecução abre o mapa do item e, numa conversa, os das outras mensagens
dela, como diz a emenda de 2026-11-30. Os marcadores em uso ficam numa tabela única na instalação,
sem o original, cada um preso ao seu lote: nunca vale em outra conversa.

## Emenda de 2026-11-25

O texto anterior dava a cada item os seus marcadores. Com uma mensagem por item, a mesma pessoa
recebia um marcador em cada mensagem, contra o primeiro critério do
[requisito 006](../requisitos/006-pseudonimizacao-preserva-contexto.md) (linha 28) e a
[fatia F](../arquitetura/fases/005-pseudonimizacao/fatia-f-correferencia.md), cujo grupo cobre a
conversa inteira. O resto não muda: nenhum marcador em outra conversa ou domínio, nem mapa alheio.
Limite: os itens gravados antes da F3 não compartilham marcador entre si, porque não guardam o
autor e recebem o primeiro pseudonimizado cada um no seu pedido, que leva os brutos do lote
e só melhora o grupo dentro da mensagem.

## Emenda de 2026-11-30

A reexecução de uma mensagem segue a mesma regra da entrada, a da
[0060](0060-correferencia-na-resposta-da-fronteira.md): a mesma pessoa tem um só marcador na
conversa. Antes, um nome que a reexecução trazia e o mapa da mensagem não tinha ganhava marcador
novo, mesmo quando outra mensagem da conversa já dava um à pessoa.

Conversa é o lote de forma declarada conversa; em outro lote, cada item vale como uma conversa e só
o seu mapa abre. Com um nome sem par no mapa da mensagem, abrem os mapas das outras mensagens, na
ordem de chegada, até cada nome ter par de mesmo original e mesmo tipo. O que sobra sem par, como o
apelido ou uma grafia que difere em mais que caixa ou acento, vai ao serviço com os brutos e os
autores da conversa, e toma o marcador que a própria mensagem tem no grupo, o do autor do grupo,
para pessoa, ou o da primeira mensagem do grupo que tenha um, sempre do mesmo tipo. Um grupo sem
marcador ganha um só marcador novo, mesmo com duas grafias na mesma mensagem.

Fundir duas pessoas é o pior erro. Por isso a mensagem é recusada, sem pseudonimizado e com o
motivo, quando outra mensagem pode guardar a pessoa com outra grafia: um texto da conversa esvaziado
desde a entrada, uma ocorrência do mesmo tipo sem marcador no mapa, uma mensagem que não se leu ou,
para pessoa, um autor de mesmo nome sem caixa nem acento. Serviço sem resposta nunca dá marcador
novo: a mensagem gasta uma tentativa. Cada conteúdo aberto, de qualquer mensagem, grava antes o
evento de leitura do sistema, em definitivo, e o evento fica mesmo se a transação for desfeita.

## O que reabre

Uma fonte que identifique o participante entre conversas sem depender do nome salvo, como um
identificador estável que o material passe a trazer, devolve a ligação entre conversas à mesa.
