# 0095 — A régua não roda o argumento de `ConfigureAwait` e reparte pelo tempo medido

> Decisão vigente. 2026-12-23. Exceção à régua congelada da [0065](0065-portao-rapido-e-regua-noturna.md).
> Substituída pela [0107](0107-partes-da-mutacao-de-core-ingestion.md) quanto às partes e ao corte de
> `Core.Ingestion`, pela [0108](0108-partes-da-mutacao-da-exportacao.md) quanto aos de
> `Core.Persistence.Content.Exporting` e pela [0111](0111-partes-da-mutacao-de-content.md) quanto aos
> de `Core.Persistence.Content`.

## Contexto

Na execução agendada 51320623106, 18 das 48 partes de `Core.Persistence.Content`, a de
`Core.Agreement` e uma das 4 de `Core.Persistence.Migrations` passaram dos 20 minutos da
[017](../operacao/017-teste-de-mutacao.md). Nos logs das partes reprovadas de Content:

- 84 dos 348 mutantes testados eram o `false`→`true` do argumento de `ConfigureAwait`, que a 017 já
  tira da conta depois de rodar. Gastaram 54 dos 219 minutos de teste, um quarto do tempo.
- O número de tokens não diz o custo: um mutante com até 50 testes leva 6 s, e um com mais de 400,
  116 s.
- A cada escrita, o Postgres de teste esperava o disco, num banco que o passo descarta ao fim.

A 0065 congela a régua, salvo simplificar ou remover.

## Decisão

**O mutante do argumento de `ConfigureAwait` deixa de rodar.** O passo entrega ao Stryker a faixa
de cada `false` como excluída; os outros mutantes da linha rodam e contam.

**A remoção de bloco que só tinha esse mutante continua fora da conta.** O Stryker 5.0.0 ignora a
remoção de um bloco com outro mutante ativo dentro. Sem o do argumento, o bloco que só tinha ele
passaria a contar, e a nota mudaria. O leitor do relatório tira da conta a remoção de bloco que
contém ao menos um desses argumentos e nenhum outro mutante que o Stryker tenha rodado. Esses
blocos já ficam fora da conta hoje: a regra só mantém isso.

**Três áreas se repartem pelo tempo medido** dos seus membros: Content, de 48 para 64 partes, e
Ingestion e People, com as mesmas 14 e 3. A divisão pesa só o tempo, nunca os sobreviventes.
**Agreement passa de 1 para 4 partes, e Custody, de 2 para 3.** Migrations fica em 4. As outras
áreas mantêm as partes e o corte que têm.

**O membro de mais de 300 segundos se corta por dentro**, em pedaços que rodam em partes
diferentes. Cada mutante dele continua em exatamente uma parte: o que atravessa o corte fica com o
membro. A remoção do bloco cujos mutantes ficaram em outra parte continua fora da conta, como hoje.
A [039](../operacao/039-repartir-a-mutacao.md) diz a regra e o teste que a prova.

**No passo da mutação, o Postgres de teste sobe com `fsync=off`.** Quem o liga é a variável
`CDG_TEST_DATABASE_REUSE`, que só esse passo define. Nos testes do pull request, na máquina de quem
desenvolve e na imagem do produto, o servidor continua a esperar o disco. Dois testes reprovam se o
`fsync` se desligar fora da régua: `DatabaseReuseTests`, no comando do servidor, e
`DatabaseRolesTests`, no servidor que está rodando.

**A parte aprovada que passa de 17 minutos sai como aviso** no resumo da rodada, para a tabela de
tempo ser refeita antes de o teto reprovar. O aviso não reprova.

Não mudam os 20 minutos por parte, os 20 % de sobreviventes, os jobs obrigatórios nem a versão do
Stryker.

## Alternativas recusadas

| Opção | Por quê |
|---|---|
| Só aumentar as partes de Content | Com 126, mais do que cabe na matriz, a pior ainda daria uns 24 minutos |
| Contar os blocos que sobram | Muda a nota de cada área sem que o código ou o teste mude |
| Content em 48 partes | Na execução 51372105541, já sem o argumento, 12 delas ainda passaram dos 20 minutos |
| `fsync=off` em todos os testes | A soma dos testes com banco cai só 1,4 %, e o pull request deixa de provar a escrita em disco |
| Compilar os testes antes do passo | Tira 30 s do relógio sem reduzir trabalho: na prática, afrouxa o teto |
| Só repartir pelo tempo, com os membros inteiros | O maior membro de Content leva 20 minutos de teste, mais os 9 do preparo |
| Subir o teto de 20 minutos | Muda a régua, e a causa é o que ela roda à toa |

## Medição

As execuções manuais 51406399438 (Content) e 51413486279 (Ingestion e People) rodaram com teto de
45 minutos, só para medir todos os mutantes. Tempos na máquina mediana:

| Área | Mutantes | Preparo de cada parte |
|---|---|---|
| Content | 22.938 s | 567 s |
| Ingestion | 3.819 s | 250 s |
| People | 1.522 s | 224 s |

O preparo se repete em cada parte: compilar, rodar os testes e medir a cobertura. Mais partes
dividem só o tempo dos mutantes. A tabela de Content junta a esses os tempos da execução
51441961940, em 64 partes: com ela, a pior parte prevista soma 406 s de mutantes, e a média, 374.

O `fsync=off` foi medido em 8 partes de Content, contra 59 partes da execução 51441961940, com a
velocidade da máquina descontada:

| Fase | Ganho | Faixa de 95 % |
|---|---|---|
| Primeira rodada dos testes | 13 % | 8 a 17 % |
| Cobertura | 5 % | 2 a 9 % |
| Mutantes | 17 % | 12 a 22 % |

Os 475 mutantes comparados têm o mesmo veredito com e sem ele. Nos testes com banco, foram 4.679
aprovados e 1 pulado nas duas formas.

Dependem do disco do servidor, e deram o mesmo resultado, os testes que:

- leem os arquivos dele depois de um `CHECKPOINT`: `OpaqueStorageTests`, os outros `Opaque*Tests` e
  `RotationCountTests`;
- leem uma cópia tirada por ele: `ReplicationDumpTests`, `KeyInDatabaseDumpTests`,
  `MapStorageTests`, `SanitizationStorageTests`, `DateShiftStorageTests`, `BatchOriginTests`,
  `ReversalRequestsTests`, `ReversalRevealRoutesTests`, `IngestionSubmissionsTests`,
  `SubmissionOriginTests`, `SubmissionPathTests`, `SubmissionProofsTests`, `PeopleEmailTests`,
  `PeopleEmailCorrectionTests` e `PeopleSecretTests`;
- deixam transação preparada: `OrphanPreparedTransactionTests`, `ReversalDeadlockTests` e
  `ReversalDirectAuthorizationTests`;
- leem o log dele: `CustodyImmutableServerTests`, `AuditCompareTests`, `AuditCompareIntervalTests` e
  `ServerAuditLogTests`.

Sem o `fsync`, só a queda da máquina perde o que já foi escrito. Nenhum teste derruba nem reinicia o
Postgres.

### A nota com e sem o argumento

Cada comparação prova uma coisa:

| Execuções comparadas | O argumento | O código | O que prova |
|---|---|---|---|
| 51320623106 e 51372105541 | roda só na primeira | commits diferentes | O efeito da exclusão, misturado ao do código, nas partes que terminaram |
| 51371794021 e 51372105541 | roda só na primeira | o mesmo do produto | A exclusão, em 39 das 48 partes de Content e em Migrations |
| 51398559846 e 51441961940 | não roda em nenhuma | commits diferentes | Só o efeito do código e dos testes; nada sobre a exclusão |
| 51460208945 e 51441961940 | roda só na primeira | o mesmo commit | A exclusão, em `Core.Ingestion` e People inteiras |
| 51459642633 e 51441961940 | roda só na primeira | o mesmo commit | A exclusão, num arquivo de Content |

No mesmo commit, sem e com a exclusão, pela conta da régua:

| Área | Contados | Vivos sem | Vivos com | Mudaram de veredito |
|---|---|---|---|---|
| `Core.Ingestion` | 1.776 | 148 | 150 | 12: 11 por tempo esgotado e 1 por sorteio |
| People | 367 | 50 | 50 | nenhum |
| Arquivo de Content | 62 | 3 | 4 | 1, por tempo esgotado |

O arquivo é `core/src/Core.Persistence/Content/Measuring/Measurements.cs`.
O tempo esgotado conta como morto, e o mesmo mutante ora esgota, ora termina vivo. O do sorteio é
o da linha 44 de `core/src/Core.Ingestion/Sanitizing/NumberShapes.cs`: quem o matou foi um teste de
propriedade, cuja semente muda a cada execução. `IdentifierStepTests` passou a conferir um valor
fixo que o mata, e o veredito dele deixa de depender do sorteio.

A exclusão também muda o que o Stryker faz com a remoção de um bloco. Ele a ignora quando outro
mutante dentro do bloco já o cobre; sem o do argumento, sete blocos ficam sem nenhum e passam a
rodar. São seis em People e um no arquivo de Content, todos mortos. A conta da régua os deixa de
fora, como antes: ela ignora a remoção de um bloco cujos outros mutantes saíram todos pela exclusão
ou rodam noutra parte. Contá-los somaria sete mortos e baixaria a proporção de vivos sem teste novo.

## Consequências

O tempo por membro envelhece com o código. Membro novo pesa no máximo 10 segundos até ser medido, e
a parte que o recebe pode levar mais que o previsto; o aviso de 17 minutos é o sinal. Quem muda a
declaração de um membro medido acerta a entrada dele na tabela, e o teste acusa a que sobrou. A
parte que passar do teto pede medição nova.

As máquinas da CI variam. O preparo de uma parte de Content levou de 6,6 a 11,4 minutos na mesma
execução, e uma parte com os mesmos mutantes foi de 15,8 a mais de 20 minutos. A folga da pior
parte tem de cobrir essa diferença. A parte que, numa noite, só passar do teto por isso se
reexecuta sozinha, como diz a 039.

Na execução 51478004059, uma das 64 partes de Content passou do teto por 4 s e terminou em 18,7
minutos ao ser reexecutada. A causa não era só a máquina: a tabela contava uma vez só os mutantes
diferentes que ficam no mesmo trecho, e a parte pesava 510 s, não os 374 previstos. Com eles
somados, a pior das 64 partes, que pesava 526 s, passou a pesar 406.

## O que reabre

- Versão nova do Stryker, que pode mudar como ele exclui a faixa ou ignora o bloco.
- Parte que passe dos 20 minutos também quando reexecutada.
- Teste que derrube ou reinicie o Postgres, restaure os arquivos dele ou dependa do registro de
  escrita (WAL): com `fsync=off`, a régua não o provaria.
