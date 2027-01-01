# 008 — O rótulo gravado pertence à taxonomia vigente

> Norma vigente. 2026-10-04.

**Nenhuma anotação é gravada ou exportada com categoria fora da taxonomia carregada, e o sistema não
opera com taxonomia inválida.**

## Por que existe

A [decisão 0004](../decisoes/0004-taxonomia-configuravel.md) tira as categorias do código, e com
isso tira do compilador a verificação dos rótulos. A consequência é explícita: a validação passa a
ser de execução, no carregamento e em cada escrita.

Sem ela, um erro de digitação vira categoria nova em silêncio. O efeito não é um rótulo errado: é a
medida de concordância passar a mentir, porque duas pessoas que concordaram aparecem discordando, e
ninguém procura a causa num lugar que deveria ser impossível.

## Critérios de aceitação

- Dado um arquivo de taxonomia ausente, malformado ou com identificador repetido, quando o sistema
  inicia, então ele não sobe, e a mensagem nomeia o defeito.
- Dado um rótulo que não consta na taxonomia do domínio do item, quando a anotação é gravada, então
  a gravação é recusada.
- Dado um conjunto pronto para exportar, quando a exportação roda, então ela valida os rótulos outra
  vez e para ao encontrar categoria desconhecida.
- Dado uma anotação gravada, quando se pergunta sob qual taxonomia ela foi feita, então a resposta
  identifica a versão exata, e não apenas o domínio.

Para provar que a gravação não depende de categoria escrita no código, os mesmos casos rodam sob
duas taxonomias de ensaio, com identificadores, quantidade de categorias e eixos diferentes. Em
`core/tests/Core.Annotation.Tests/TaxonomyStartTests.cs`,
`SecondRehearsalStartsAndIsTheTaxonomyInForce` falha se a segunda não subir ou não for a que está em
vigor. Em `core/tests/Core.Host.Tests/Annotation/`, os casos de `AnnotationRouteTests`,
`AnnotationProvenanceTests` e `AnnotationTargetRouteTests` falham se a gravação depender de um
identificador. `EachDefectIsNamed` e `LabelOfTheFirstIsRefusedUnderTheSecond` falham se um rótulo
fora da taxonomia em vigor for gravado, ainda que ele valha em outra, e
`AnnotationKeepsTheVersionItWasMadeUnderWhenAnotherComesIntoForce` falha se uma anotação passar a
dizer outra versão quando a taxonomia em vigor muda. `UnknownCategoryRouteTests` falha se a recusa
não nomear o domínio da sessão e a categoria enviada, se responder de outro jeito à categoria que só
o domínio vizinho tem, ou se repetir um texto sem a forma de identificador.
`SecondDomainRouteTests` falha se a anotação do segundo domínio for julgada ou registrada sob a
taxonomia do primeiro, ou se ela exigir dimensão onde o arquivo não declara eixo.
`AnnotationVocabularyTests` falha se um eixo ou um motivo da primeira for gravado sob a segunda, ou
se algum valor de algum eixo não for aceito sob a taxonomia que o declara. Em
`core/tests/Core.Persistence.Content.Tests/Content/`, `AnnotationTableTests` falha se o banco,
sozinho, aceitar sob qualquer das duas um rótulo fora da versão. Em
`core/tests/Core.Tests.Architecture/Boundaries/TaxonomyIdentifierTests.cs`,
`NoTaxonomyIdentifierAppearsInTheCode` falha se um identificador de categoria, de eixo, de motivo ou
de versão das taxonomias de ensaio aparecer em `core/src`, no texto ou no nome de um arquivo. A
palavra `cdg-ensaio-1`, que abre a prova da chave e o recibo da recuperação, fica fora da procura:
ela contém a versão de ensaio por acaso.

Mudar a taxonomia depois de haver anotação também tem prova. Em
`core/tests/Core.Host.Tests/Annotation/TaxonomyChangeStartTests.cs`,
`UndeclaredRedefinitionRefusesStartNamingTheCategory` falha se a partida aceitar uma categoria
redefinida sem declaração. `RemovedCategoryThatComesBackWithAnotherMeaningRefusesStartUntilDeclared`
falha se aceitar a que foi removida e volta com outro texto. Em
`core/tests/Core.Persistence.Content.Tests/Content/TaxonomyChangeRecordTests.cs`,
`AnnotationsStayUnderTheirVersion` falha se uma anotação mudar com a versão nova, e
`FirstAnnotationBeingRecordedIsWaitedForAndSeen` se a comparação ignorar a anotação que está sendo
gravada. Em `core/tests/Core.Tests.Architecture/Boundaries/AnnotationRewriteTests.cs`,
`NoStatementRewritesALabel` falha se algum comando de `core/src` reescrever um rótulo.

## O que não exige

Não exige que domínios compartilhem taxonomia — cada um tem a sua. Não exige que a taxonomia seja
imutável: mudá-la depois de haver anotação é mudança de dado, não de configuração, e a decisão 0004
manda decidir por escrito o que acontece com o que já foi anotado. Não exige validar a qualidade das
definições, que é assunto de método.
