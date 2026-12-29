# 0098 — As telas pesam o item esvaziado, e o andamento não diz a proporção declarada

> Decisão substituída por [0106](0106-esvaziados-fora-do-parecer-e-do-andamento.md) quanto à
> frequência e ao que ainda sobra com o item esvaziado. 2026-12-24. Substitui a 0096 só quanto à
> seção "O que as telas somadas ainda devolvem": a quem valem as medidas dela e o que mais ainda
> sobra. Completada pela [0117](0117-residuo-do-item-esvaziado.md) em limites, tamanho do grupo e
> primeiro total.

## Contexto

A [0088](0088-contagem-escondida-entre-leituras.md) esconde a contagem pequena que as telas somadas
devolvem, e a [0096](0096-medicao-final-da-campanha-encerrada.md) aceita o que sobra. Quatro
caminhos ficaram fora dessa conta:

- **O item esvaziado.** Ele sai do total, e a regra não o pesava. Com limite 10, de 281 itens 20 são
  esvaziados, e o andamento mostra 261 itens e 260 decididos: falta 1.
- **As poucas divergências que a concordância mostra.** Com limite 5, 60 itens lidos por dois, 4
  divergentes e 56 decididos por todos: 60 - 56 = 4, então nenhuma das 4 foi resolvida.
- **A proporção declarada para mais de uma leitura.** Com limite 3 e 40 itens, o andamento mostrava
  26 decididos por todos, nenhum esperando outra leitura, 6 com mais de uma e "declarado: 20%".
  Vinte por cento de 40 são 8, e 8 - 6 = 2 são da dupla e ninguém leu.
- **A ordem das telas de mesmas contagens.** A medição guarda o que as outras diziam, e não qual
  saiu antes; a regra pesava uma ordem só. Com limite 3, o parecer dizia 4 resolvidas e a
  concordância 3 divergentes: 4 - 3 = 1, uma mensagem repetida que divergiu e já fora resolvida.

## Decisão

**Pese a saída do item esvaziado, esconda a conta que diz que as poucas divergências conhecidas
seguem todas abertas, e não mostre no andamento a proporção declarada.** O total de cada momento é
um número próprio, e a ordem em que a regra percorre os casos não muda a resposta. Quem cura segue
vendo a proporção na tela da campanha.

**Pese as telas de mesmas contagens em toda ordem em que podem ter saído.**

## O que foi medido

Campanhas sorteadas de 40 a 400 itens, com limites 2, 3, 5 e 10. **Não é dado real.** Todas estas
medidas, e as da 0096, valem para quem **não sabe a proporção**.

| Mudança | Campanhas | Devolviam | Ainda devolvem | Escondem algum número a mais |
|---|---|---|---|---|
| Item esvaziado, com esvaziados | 9.524 | 708 (7,4%) | 2 | 789 (8,3%) |
| Item esvaziado, sem nenhum | 4.738 | 0 | 0 | 0 |
| Divergências abertas, com esvaziados | 9.187 | 100 (1,1%) | 6 | 106 (1,2%) |
| Divergências abertas, sem esvaziados | 9.614 | 120 (1,2%) | 8 | 122 (1,3%) |
| Todas as ordens, sem esvaziados | 32.477 | 2 | 0 | 80 (0,2%) |

**Com a regra inteira, 9,2% (±0,3) das campanhas sorteadas com item esvaziado perdem algum número**,
na mesma mistura em que só a parte do esvaziado dava 8,3%. A medição inteira some em 0,4%, e outras
9,2% só passam a mostrar mais.

"Decididos por todos" some em 0,2% das campanhas com esvaziados e em 0,4% das sem, por causa das
divergências abertas; a medição inteira, em 0,3% e 0,2%.

**O caso mais raro achado** foi um em 21.907 campanhas abertas, sem parecer e sem esvaziados. Com
limite 3, o andamento dizia 9 decididos por todos, e a concordância, logo depois, 11 itens medidos:
11 - 9 = 2 são as divergências, ainda abertas. A conta das divergências abertas o esconde.

**Com todas as ordens** somem quase sempre "Esperando outra leitura" e "Resto" do andamento. A
campanha das 4 resolvidas veio do teste, e não deste sorteio; nela somem as resolvidas e o total do
parecer. Abrir a concordância com 50 medições guardadas passa de 45 para 97 milésimos de
segundo no pior caso sorteado.

**Em outras 884 das 9.524, a tela só passa a mostrar mais.** A regra anterior escondia sem precisar:
tomava a queda do total por números que não fecham. A nova foi atacada também nessas, com as mesmas
somas, e nenhuma devolveu um grupo pequeno.

**A proporção** acrescentava algo em 191 de 2.554 campanhas (7,5%), e em 152 de 1.707 visitas (8,9%)
com mais de dois terços lidos e ainda não tudo. Tirá-la não esconde contagem nenhuma.

## O que ainda sobra

- **Quem sabe a proporção por outra pessoa, ou adivinha uma redonda, como 20% ou 30%, ainda faz a
  conta.** Nenhuma tela impede isso.
- **O item lido e esvaziado antes do primeiro total que as telas mostram.** A medição o conta e
  o total não, os números não fecham, e a regra não esconde o que eles devolvem. Com limite 3: 61
  itens, menos 53 decididos e 7 do resto, dá 1 esperando outra leitura. **O que se descobre pode ser
  de itens vivos, e não do esvaziado:** nas medidas foram de 1 a 4, sempre menos que o limite. Sem o
  item esvaziado, as mesmas telas não devolvem nada.
  - **Frequência:** 2 de 15.000 campanhas sorteadas com esvaziados, uma delas com 3 itens vivos. Com
    a regra ainda incompleta foram 1 de 9.524 e 3 de 8.272, três delas com itens vivos. A outra das
    2 da tabela é de causa não determinada, e com a regra inteira não devolve mais nada. A regra
    anterior mostrava o mesmo nos cinco dessas duas rodadas.
  - **Quanto custaria fechar:** a saída medida esconde números em mais 4,3% das campanhas com
    esvaziados e em 3,5% das sem, e ainda deixa 1 das 3. Está nas alternativas recusadas.
- **O zero de um motivo no parecer.** Nas 14 campanhas que sobram com as divergências, a soma usa
  esse zero: diz que nenhuma delas saiu por aquele motivo, e não que todas seguem abertas.
- **A medição repetida logo depois do "sim".** Com limite 3 ou 5: 43 itens, menos 16 de uma leitura,
  14 do resto e 11 medidos, dão 2, mensagens repetidas. O "sim, nenhuma divergência aberta" do
  parecer já dava os mesmos 2 com a medição anterior, como a
  [0094](0094-resposta-do-parecer-pode-devolver-contagem.md) aceita; a nova só repete as contagens.
  O caso geral deu 0 de 19.000 abertas com parecer. A forma que o provoca, até 80 itens, muitas
  repetidas e um parecer entre duas medições quase seguidas, deu 20 de 5.500. **São até 3 itens**; a
  0096 só tinha visto 1 ou 2. Em todos os casos o "sim" já dava os mesmos.

## Alternativas recusadas

- **Supor sempre um item esvaziado antes da primeira tela.** Devolve um grupo pequeno em 610 de
  3.126 campanhas sem nenhum esvaziado (19,5%).
- **Pesar com e sem essa suposição.** Baixa de 3 para 1 em 8.272 e esconde números em mais 4,3%
  delas, e em 3,5% das sem esvaziados.
- **Esconder tudo o que se descobre de um grupo já conhecido.** Esconde números em 27,2%
  de 4.738.
- **Manter a proporção e pesar o tamanho da dupla.** Esconde números em 14,6%, some com a última
  medição em 16,1% das que a mostravam, e ainda deixa 2.
- **Pesar só a ordem em que as telas saíram.** Esconderia números em 5 das 32.477 em vez de 80, mas
  exige guardar a hora de cada tela junto da medição.

## Consequências

Quem avalia vê no andamento quantos itens têm mais de uma leitura, o total e a porcentagem dos dois,
e não com que proporção a campanha abriu. **Piora:** números que apareciam passam a se esconder, nas
partes da tabela, e quem avalia não compara mais o feito com o declarado sem perguntar a quem cura.

## O que reabre esta decisão

A proporção aparecer noutra tela de quem avalia, uma medida em dado real passar das destas tabelas,
ou um caso em que as telas somadas devolvam um grupo pequeno fora dos quatro que sobram e dos da
0096.
