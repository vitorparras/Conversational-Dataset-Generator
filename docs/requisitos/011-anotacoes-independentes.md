# 011 — Anotações independentes antes da comparação

> Norma vigente. 2026-10-04.

**Enquanto duas pessoas anotam o mesmo item, nenhuma alcança a anotação da outra, por tela ou por
qualquer outra via do sistema.**

## Por que existe

Concordância só mede alguma coisa se as anotações foram produzidas em separado. Ver o rótulo alheio
antes de decidir transforma medida de concordância em medida de conformidade, e o resultado é um
número alto que não autoriza nenhuma conclusão.

O problema não se resolve com instrução a quem anota. Se o sistema permite a consulta, ela acontece
— por curiosidade, por dúvida genuína ou por pressa — e não deixa rastro de que aconteceu. Por isso
a independência é garantia do sistema, e não regra de conduta.

## Critérios de aceitação

- Dado um item atribuído a duas pessoas, quando uma delas o abre, então nada da anotação da outra
  está acessível a ela, nem por tela, nem por consulta, nem por exportação parcial.
- Dado um item com uma anotação já concluída, quando a segunda pessoa conclui a sua, então as duas
  ficam gravadas em separado, e a segunda não teve como se ancorar na primeira.
- Dado uma pessoa que já anotou um item, quando o mesmo item lhe é atribuído de novo, então a
  segunda passagem não conta como anotação independente.
- Dado o encerramento das anotações de um item, quando a comparação acontece, então as anotações
  passam a ser mutuamente visíveis a quem arbitra, conforme [012](012-divergencia-arbitrada.md).

A prova está em testes de banco e do servidor. `AnnotationIndependenceTests`, em
`core/tests/Core.Persistence.Content.Tests/Content/AnnotationIndependenceTests.cs`, consulta sem
filtro como cada pessoa e falha se uma alcançar a anotação de outra antes de duas pessoas anotarem o
item, se quem arbitra não alcançar as duas depois, ou se a segunda passagem da mesma pessoa não for
gravada como não independente pelo banco. `SecondPassTests`, na mesma pasta, falha se a segunda
passagem no mesmo trecho não for marcada, se outro trecho for, ou se duas passagens simultâneas da
mesma pessoa ficarem as duas como independentes. `CampaignReturnTests`, em
`core/tests/Core.Persistence.Content.Tests/Campaigning/CampaignReturnTests.cs`, falha se a segunda
leitura de um item que voltou entrar na medida entre pessoas ou abrir divergência.
`PendingAnnotationTests`, em `core/tests/Core.Host.Tests/Privacy/PendingAnnotationTests.cs`, falha
se o item servido a quem anota mudar um byte por ter anotação pendente de outra pessoa, e
`ReadSweepFindsNoAnnotationOfAnother`, em `core/tests/Core.Host.Tests/Privacy/ReadSweepTests.cs`, se
alguma leitura do servidor trouxer o rótulo dela.

## O que não exige

Não exige que todos os itens tenham mais de uma anotação: quanta cobertura dupla existe é escolha de
método, e esta garantia vale para os itens que a tiverem. Não exige anonimato entre anotadores
depois da arbitragem, nem impedir que pessoas conversem fora do sistema.
