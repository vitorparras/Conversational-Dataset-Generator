# 039 — Repartir a mutação de uma área em partes

> Operacional. 2026-11-06.

A [017](017-teste-de-mutacao.md) dá o teto de 20 minutos por módulo. A área que não cabe nele
declara `- Partes da mutação: N` no seu arquivo de áreas (a [014](014-modulos-criticos-e-pisos.md)
diz o campo), e `tools/ci/mutate.py` a reparte em N jobs, cada um com o mesmo teto, projeto de
teste e limite de sobreviventes.

A matriz da noturna está quase cheia. Por isso, módulo novo que não couber no teto pede solução que
não aumente a matriz, e não mais partes
([0111](../decisoes/0111-partes-da-mutacao-de-content.md)).

## A unidade e o peso

A mutação corta cada arquivo C# entre os membros dos seus tipos e passa os trechos ao Stryker como
`arquivo.cs{a..b}`. O Stryker 5.0.0 só conta o mutante cujo nó cabe inteiro na faixa. O corte cai
entre membros, com as duas exceções das seções abaixo: cada nó está em uma só parte e a soma das
partes é a da área. Os trechos vão dos mais pesados aos mais leves, cada um à parte de menos peso, e
a divisão só depende dos arquivos (#585: por contagem, uma parte teve 40 mutantes).

O peso mede o custo de testar o trecho, não só o tamanho. É o número de tokens, sem comentário,
**mais o peso de um mutante de suíte (`SUITE_MUTANT`, 200) por mutante de um inicializador
estático**: cada texto, cada `true` ou `false`, cada operador (aritmético, lógico, `==`, `!=` e
`??`) e cada inicializador de array ou de `new Tipo` de um campo ou propriedade estática com valor,
ou de um construtor estático. O Stryker não sabe quais testes alcançam o que roda uma vez, antes de
qualquer teste, e roda a suíte inteira para cada mutante dele. Um método por onde passa todo teste
da área, ou que um inicializador estático chama (#857), é declarado pela assinatura em `SUITE_WIDE`
(`tools/ci/mutation/mutation_cost.py`), porque nada no texto o diz; cada token dele pesa um
mutante de suíte, e ele fica sozinho numa parte. O tempo de uma parte segue os mutantes de suíte.

Os tokens não dizem quantos testes alcançam um método. Em cinco áreas, `Core.Ingestion`,
`Core.Persistence.Content`, `Core.Persistence.Content.Exporting`, `Core.Persistence.Ingestion` e
`Core.Persistence.People`, os membros
pesam pelo **tempo medido** dos seus mutantes: segundos por trecho da declaração, num arquivo
`seconds_<área>.py` por área em `tools/ci/mutation/`, divididos pelo que um token pesa (0,6 s).
Estão neles os que levaram 10 s ou mais. O outro membro da área, medido abaixo disso ou novo,
também o de arquivo sem entrada, pesa pelos tokens, até 10 s (`UNLISTED`), salvo o que roda a suíte
inteira, que não tem esse limite. A tabela só muda o corte, nunca o que conta.

## Quando e como refazer a tabela

O tempo envelhece com o código. A parte aprovada que leva mais de 17 minutos sai no resumo da
rodada com a área, a parte, o tempo e o apontamento para cá. É aviso: não reprova nem muda o teto.
Quando a declaração de um membro medido muda, o teste da tabela reprova até a entrada ser acertada
ou retirada.

Para refazer, some por membro os tempos do log do Stryker de uma rodada da área. Cada parte tem a
sua máquina: divida os tempos dela pela duração da medição de cobertura no mesmo log, e multiplique
pela mediana das partes. Dois mutantes do mesmo tipo no mesmo trecho são dois tempos, e se somam; só
o mesmo mutante em duas rodadas vira média. Todo mutante com cobertura tem de aparecer, então a
rodada de medição usa um teto maior, só nela.

## Quando uma parte passa do teto

As máquinas da CI variam, e uma parte dentro do previsto pode passar dos 20 minutos numa noite.
Reexecute só ela, pelo botão do job ou com `gh run rerun --job <id>`: as outras guardam o resultado,
e o agregado se refaz com a nova. Se ela passar do teto de novo, a causa é o peso: refaça a tabela.
A parte que reprova pelos sobreviventes não se reexecuta, porque o resultado é o mesmo: falta teste.

## O corte dentro da lista

Uma lista estática de 26 elementos concentrava 21 desses mutantes.
Por isso uma lista de colchetes que inicializa um membro estático (`= [ a, b, c ]`) também se
corta, depois de cada vírgula entre os elementos. Não se corta a lista que tem `<` ou `>`, onde
uma vírgula pode ser de argumento genérico ou de lambda, nem depois da última vírgula. Cada
elemento fica inteiro numa faixa. O Stryker 5.0.0 não gera mutante da lista em si, só de cada
elemento, e por isso a soma continua sendo a da área; se isso mudar na versão fixada em
`core/dotnet-tools.json`, o corte tem de ser revisto antes de subir a versão.

## O corte dentro do membro longo

O membro que leva mais de 300 s não deixa folga na parte e se corta por dentro; em
`Core.Persistence.Content`, o que leva mais de 200 s
([0111](../decisoes/0111-partes-da-mutacao-de-content.md)). Quem corta é
`tools/ci/mutation/mutation_inside.py`. Na tabela, a entrada do membro traz os segundos do resto e
os de cada pedaço, e o corte dá tantos pedaços quantos a entrada tem, de tamanho parecido em tokens.
O número de pedaços é o menor que deixa cada um com 200 s ou menos ou, se nenhum até 12 deixa, o que
torna o mais pesado mais leve. O teste da tabela reprova o membro acima do limite da sua área sem
pedaços e o cortado abaixo dele. Só se corta o membro que está na tabela.

O corte pode cair em qualquer ponto entre dois tokens, porque o nó que o atravessa não se perde. A
parte do membro recebe a faixa dele inteira e, como excluídos, os pedaços que estão em outras
partes: `arquivo.cs{a..b}` e `!arquivo.cs{x..y}`. Cada pedaço vai como `arquivo.cs{x..y}`. O nó que
cabe num pedaço só roda na parte do pedaço, e o que não cabe em nenhum só roda na do membro.

**O bloco se julga pelo membro inteiro.** O Stryker ignora a remoção do bloco que tem outro mutante
ativo dentro. Na parte do membro, os mutantes de um pedaço não estão ativos, e o bloco que só tinha
esses passaria a contar. O leitor do relatório o deixa fora da conta, como faz com o argumento de
`ConfigureAwait` da [017](017-teste-de-mutacao.md): vale o mutante que outra parte roda, e o
relatório o mostra com `Removed by mutate filter`.

## Como conferir

Cada parte escreve no relatório todos os mutantes do arquivo, os de fora da faixa como ignorados. A
união dos não ignorados nas N partes tem de ser a do arquivo inteiro, sem repetir nenhum. No corte
dentro do membro, `tools/ci/tests/test_mutation_inside.py` prova o mesmo para as faixas de cada
membro das áreas da tabela: qualquer nó dele está em exatamente uma parte.
