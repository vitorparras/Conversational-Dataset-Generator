# 006 — A pseudonimização preserva o contexto

> Norma vigente. 2026-11-25.

**Trocar identidade por marcador mantém o material legível: a mesma pessoa é o mesmo marcador em
todo o escopo, pessoas distintas nunca compartilham marcador, salvo os homônimos da mesma conversa
([0060](../decisoes/0060-correferencia-na-resposta-da-fronteira.md)), e o tipo de cada menção
continua reconhecível.**

## Por que existe

Pseudonimizar por ocorrência — marcador novo a cada aparição — protege e destrói ao mesmo tempo: sem
correferência não se sabe mais quem responde a quem, e uma conversa sem isso não é conversa, como a
[decisão 0005](../decisoes/0005-unidades-de-analise.md) observa a propósito da autoria.

O inverso também falha. Marcador derivado do nome sem escopo faz o mesmo marcador reaparecer em
domínios diferentes, e a [decisão 0006](../decisoes/0006-dominios-coexistem.md) mantém domínios na
mesma instalação precisamente para que se possa compará-los — não para que se ligue uma pessoa de um
ao outro por acidente.

**O escopo é a conversa** ([0057](../decisoes/0057-escopo-do-marcador-e-a-conversa.md)). As
mensagens da mesma conversa compartilham os marcadores, e um marcador nunca se repete em outra
conversa; nas formas sem fio de conversa, cada item vale como uma. Ligar conversas exige saber
que dois nomes são a mesma pessoa, e o material só traz o nome salvo por quem exportou. A análise
entre conversas fica como melhoria futura.

## Critérios de aceitação

- Dado o mesmo participante em duas mensagens da mesma conversa, quando ela é pseudonimizada,
  então ele recebe o mesmo marcador nas duas, e esse marcador não aparece em nenhuma outra conversa.
- Dado dois participantes distintos, quando são pseudonimizados, então os marcadores são distintos,
  ainda que os nomes de origem coincidam, salvo os homônimos da mesma conversa (abaixo).
- Dado o mesmo participante em dois domínios, quando é pseudonimizado em cada um, então os
  marcadores não permitem ligar um ao outro sem passar pela reversão autorizada.
- Dado um marcador exibido, quando alguém tenta deduzir dele a identidade, então ele não carrega
  nada do original — nem inicial, nem tamanho, nem posição alfabética.
- Dado um texto pseudonimizado, quando ele é lido, então menção a pessoa, a lugar e a organização
  continuam distinguíveis entre si.

A prova é uma propriedade, em três testes. `MarkerScopeTests`, em
`core/tests/Core.Tests.Properties/Pseudonymizing/MarkerScopeTests.cs`, falha se um referente tiver
dois marcadores na conversa, se um marcador já em uso sair em outra conversa, do mesmo domínio ou de
outro, se os números das mesmas pessoas em dois domínios tiverem correlação, ou se os arquivos
exportados dos dois tiverem marcador em comum ou algum nome. `ReversalMapKeyTests`, em
`core/tests/Core.Tests.Properties/Pseudonymizing/ReversalMapKeyTests.cs`, falha se o mapa de um
domínio abrir com a chave do outro. `MarkerPropertiesTests`, em
`core/tests/Core.Ingestion.Tests/Pseudonymizing/MarkerPropertiesTests.cs`, falha se dois referentes
da conversa dividirem um marcador, mesmo com o sorteio repetindo número, ou se o marcador carregar
inicial, tamanho ou posição alfabética do original.

## O que não exige

Não exige marcador legível ou pronunciável por pessoa. Não exige estabilidade entre instalações
diferentes — a consistência é dentro do escopo, não universal.

Não exige separar homônimos na mesma conversa: pela regra por nome da
[0060](../decisoes/0060-correferencia-na-resposta-da-fronteira.md), dois participantes com o mesmo
nome de origem na mesma conversa dividem o marcador. É limite declarado; em conversas distintas, os
marcadores seguem distintos.

Não exige o mesmo marcador entre as mensagens de uma conversa gravada antes da F3
([0057](../decisoes/0057-escopo-do-marcador-e-a-conversa.md), emenda): cada mensagem antiga recebe
os seus. É limite declarado; a conversa gravada depois segue o primeiro critério.
