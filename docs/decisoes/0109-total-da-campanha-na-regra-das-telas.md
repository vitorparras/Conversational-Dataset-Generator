# 0109 — A regra das telas pesa o total da campanha contra a concordância

> Decisão vigente. 2026-12-28. Completa a 0098 e a 0106 quanto ao que as telas somadas devolvem.

## Contexto

O andamento diz quantos itens a campanha tem, e a concordância, quantos foram medidos e quantos têm
uma leitura só. Os três números devolvem quantos itens ficaram fora da medição. Com limite 5, 100
itens, 60 medidos e 37 de uma leitura só: 100 - 60 - 37 = 3.

A regra das telas tratava o total e a concordância como já somados entre si, e deixava passar o
grupo. A [0093](0093-medicoes-seguidas-podem-devolver-contagem.md) só aceita medições seguidas, e
nenhuma decisão aceitava este caso.

**O que os números da [0106](0106-esvaziados-fora-do-parecer-e-do-andamento.md) não contam.** Quem
atacava as telas nas medidas dela seguia a mesma regra, então os zeros e as frequências de lá deixam
de fora o que o total e a concordância devolvem sozinhos. O exemplo de 60 itens com texto no lote e
58 medidos também não vinha só da tabela: quando o lote é a campanha inteira, o total do andamento
já era 60 e devolvia os mesmos 2. A tabela acrescentava o caso em que o total mostrado é de outro
momento. A decisão de tirá-la não muda.

## Decisão

**Pese o total da campanha contra a concordância como qualquer outro número das telas, e esconda só
ele antes de esconder o andamento inteiro.**

O andamento tenta primeiro as combinações com o total. Se todas devolvem um grupo pequeno, tenta as
mesmas sem ele. O parecer também pode esconder as divergências resolvidas e os itens do conjunto,
quando eles devolveriam esse grupo. As respostas dele seguem aparecendo.

**Quem publica por último é quem se esconde, e isso vale para a concordância.** Se o andamento já
disse o total, a medição feita depois some inteira quando deixaria poucos itens de fora.
Com limite 2, 4 itens no andamento e 3 medidos deixam 1 de fora, e a medição não aparece. Com 5
itens, ficam 2 de fora, e ela aparece.

## O que foi medido

Campanhas sorteadas de 40 a 400 itens. **Não é dado real.** Antes desta decisão, em 2.400 campanhas
por limite, metade com item esvaziado:

| Limite | 2 | 3 | 5 | 10 |
|---|---|---|---|---|
| Devolvem um grupo pequeno | 130 (5,4%) | 229 (9,5%) | 378 (15,8%) | 530 (22,1%) |
| Com item vivo no grupo | 88 | 180 | 330 | 494 |
| Só com itens esvaziados | 42 | 49 | 48 | 36 |
| Com item que ninguém leu | 8 | 15 | 28 | 67 |
| Com item não decidido ou repetido | 80 | 163 | 294 | 440 |

Quem avalia ficava sabendo quantos itens estavam fora da medição, sem saber quais nem por quê.

**Depois, nas mesmas campanhas, nenhuma devolve.** O que deixa de aparecer, por limite:

| O que some | 2 | 3 | 5 | 10 |
|---|---|---|---|---|
| Números do andamento e da concordância | 0,63% | 1,30% | 2,51% | 4,52% |
| A medição inteira, com os índices | 1,0% | 2,0% | 3,3% | 5,4% |
| "De uma leitura só" | 3,9% | 7,8% | 15,1% | 26,5% |
| Total da campanha no andamento | 0,2% | 0,4% | 0,6% | 0,8% |
| Andamento inteiro | 0 | 0 | 0 | 0 |

Toda medição que sumiu foi feita depois de outra tela publicar. Campanha com menos de 40 itens não
entrou na medida.

**O ataque com todas as telas** correu sete tipos de campanha, com e sem esvaziados. Foram 10.500
campanhas em cada uma de duas sementes, cada campanha nos quatro limites: 42.000 ataques por
semente. Somou até cinco números nas campanhas sem parecer nem esvaziado e até quatro nas outras, e
refez com cinco tudo o que quatro acharam.

| O que o ataque achou | Semente 16361637 | Semente 20281228 |
|---|---|---|
| Grupo pequeno que nenhuma decisão aceita | 0 | 0 |
| Item lido e esvaziado antes do primeiro total | 8 (5 no limite 2, 3 no 3) | 2 (1 no 2, 1 no 3) |
| Os mesmos poucos que uma tela já dizia | 1 (no limite 2) | 0 |

Nos limites 5 e 10, nada foi achado. Com a regra anterior, 703 de 5.600 ataques iguais a
estes devolvem um grupo que nenhuma decisão aceita. As duas últimas linhas são resíduos que a 0098
aceita.

O item lido e esvaziado antes do primeiro total que as telas mostram é o que a
[0098](0098-item-esvaziado-e-proporcao-no-andamento.md) já aceita. **O corte é no primeiro total, e
não na primeira tela:** o parecer não diz o total. Um item esvaziado entre dois pareceres ainda está
na concordância e já não está no primeiro total mostrado, então as contas não fecham para a regra,
como no caso que a 0098 descreve.

**No parecer**, nenhum número some em 12.800 pareceres sorteados, 3.200 por limite. O sorteio quase
não produz o caso. Em 8 campanhas escritas à mão para ele, com limite 5, 5 passam a esconder as
divergências resolvidas e os itens do conjunto: nelas, a regra anterior devolvia os poucos itens.
Nas outras 3, o parecer mostra o mesmo que antes, e uma delas já escondia os dois.

## Alternativas recusadas

- **Aceitar e registrar a frequência.** Com limite 5, uma em cada seis campanhas devolvia um grupo
  pequeno, quase sempre com item vivo.
- **Pesar o total e esconder o andamento inteiro quando ele não couber.** Some mais: 0,66%, 1,35%,
  2,59% e 4,60% dos números, e o andamento inteiro em 9 a 19 das vezes em que ele é mostrado, por
  limite.
- **Manter o parecer como estava.** Nas 5 campanhas escritas à mão, ele devolveria os poucos itens.

## Consequências

**Piora:** a concordância some mais vezes, e com ela os coeficientes; "De uma leitura só" some em
uma de cada quatro vezes com limite 10. Quando o total some, o andamento não diz a porcentagem de
itens com mais de uma leitura. O parecer pode não dizer quantos itens o conjunto tem.

## O que reabre esta decisão

Uma soma das três telas devolver um grupo pequeno fora dos que a 0093, a 0094, a 0096 e a 0098
aceitam, ou a concordância sumir em campanha real mais vezes do que a tabela diz.
