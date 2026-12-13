# 018 — Material de um domínio não aparece em consulta de outro

> Norma vigente. 2026-10-04.

**Material, anotação e métrica pertencem a exatamente um domínio, e consulta que não declare o
domínio não devolve nada, em vez de devolver tudo.**

## Por que existe

A [decisão 0006](../decisoes/0006-dominios-coexistem.md) aceita domínios na mesma instalação com uma
condição: o isolamento não pode depender de cada consulta estar correta. Basta um filtro esquecido
para vazar material entre domínios, e o filtro esquecido não dá sinal — devolve resultado a mais,
que parece resultado.

Por isso a garantia é formulada pelo pior caso: a consulta omissa devolve conjunto vazio. Vazio é
erro que aparece na primeira execução; resultado a mais é erro que aparece quando já é tarde.

## Critérios de aceitação

- Dado uma consulta que não declare domínio, quando ela é executada, então devolve conjunto vazio.
- Dado uma consulta que declare um domínio, quando ela é executada, então nenhum item de outro
  domínio aparece, ainda que a consulta não filtre nada explicitamente.
- Dado quem administra o armazenamento, quando consulta diretamente, então a mesma regra se aplica a
  essa pessoa.
- Dado uma métrica calculada, quando se pergunta a que domínio ela pertence, então a resposta é um
  domínio, ou um conjunto declarado deles.

A prova está em dois testes de banco. `ActorDeclarationTests`, em
`core/tests/Core.Persistence.Content.Tests/Content/ActorDeclarationTests.cs`, consulta sem filtro e
falha se aparecer lote ou item de domínio não declarado, também com a credencial de dono da tabela.
`SecondLayerTests`, em `core/tests/Core.Tests.Integration/Database/SecondLayerTests.cs`, desliga a
autorização da aplicação e falha se uma pessoa alcançar ou esvaziar material do domínio de outra.

## O que não exige

Não exige que o isolamento se apoie na cifra. A
[decisão 0013](../decisoes/0013-chave-de-cifra-por-dominio.md) deriva chave por domínio, e com isso
material de um domínio não se decifra com a chave de outro — mas consulta correta é outro problema,
e é dele que esta garantia trata. Não exige isolamento físico: se algum domínio passar a exigi-lo, a
decisão 0006 diz que ele deixa de caber na mesma instalação.
