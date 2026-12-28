# 0106 — O número de itens esvaziados sai do parecer e do andamento

> Decisão vigente. 2026-12-27. Substitui a 0098 só na frequência e no que ainda sobra com o item
> esvaziado, e a 0092 só no número de esvaziados do parecer.

## Contexto

O parecer dizia, entre os excluídos por motivo, quantos itens foram esvaziados. A regra das telas
([0098](0098-item-esvaziado-e-proporcao-no-andamento.md)) não pesava esse número, e as medidas dela
também não o somavam. Somado às outras telas, ele devolvia poucos itens, com limite 5:

- a concordância diz 98 medidos, o andamento, 96 itens, e o parecer, 5 esvaziados: 96 + 5 - 98 = 3
  itens ficaram fora da medição;
- o andamento diz 99 itens e depois 94, e o parecer, 7 esvaziados: 94 + 7 - 99 = 2 já estavam
  esvaziados antes do primeiro andamento.

A tabela "Itens por condição" do andamento, por domínio e por lote, devolvia o mesmo, já sem esse
número no parecer. Numa campanha que cobre um lote inteiro, o andamento dizia 68 itens com texto no
lote e, depois, 65 itens na campanha; 3 foram esvaziados nesse meio-tempo.

## Decisão

**Não diga no parecer quantos itens foram esvaziados, a nenhuma das duas funções, nem os conte na
soma dos excluídos por motivo.** A página da campanha, que é só da Curadoria, segue dizendo.

**Tire do andamento a tabela "Itens por condição", do domínio e de cada lote.** O que cada lote já
tinha publicado fica guardado no banco, e nenhuma tela o lê. A Curadoria segue vendo a condição de
cada item no acervo.

## O que foi medido

Campanhas sorteadas de 40 a 400 itens, todas com item esvaziado e parecer. **Não é dado real.** Cada
caso é uma campanha num dos limites 2, 3, 5 e 10, e quem ataca soma também os esvaziados. As tabelas
contam só o que passa dos casos raros que a 0098 já aceita; a frequência refeita deles vem depois.

| Parecer | Casos | Devolvem um grupo pequeno | Por limite: 2, 3, 5 e 10 |
|---|---|---|---|
| Com o número de esvaziados | 9.600 | 58 (0,6%) | 21, 22, 13 e 2 |
| Sem ele, os mesmos casos | 9.600 | 0 | 0, 0, 0 e 0 |

Dos 9.600, o parecer dizia um número acima de zero em 1.498, e os 58 são 3,9% deles. Em 34 o grupo
surgia no próprio parecer, e em 24, só numa concordância aberta depois. Tinha de 1 a 4 itens, e em
14 dos 58 havia item vivo nele. Em 800 casos sem nenhum esvaziado, com ou sem o número, foram 0.

**A frequência da 0098, refeita com esse ataque:** o item lido e esvaziado antes do primeiro total
que as telas mostram devolve 1 item em 3 de 15.000 casos, de 2 campanhas, com os limites 2 e 3. É
esta que vale agora. Outro caso dos 15.000 é o das divergências abertas, que a 0098 também aceita.

**A tabela do andamento**, com o parecer já sem o número, em 1.200 campanhas nos quatro limites:

| O que o andamento diz dos itens | Cobre um lote inteiro | Cobre o domínio inteiro, 3 lotes |
|---|---|---|
| A tabela toda | 179 de 4.800 (3,7%) | 48 de 4.800 (1,0%) |
| Sem a linha "Esvaziado" | 112 | 32 |
| Só "Com texto" | 49 | 7 |
| Só "Esvaziado" | 40 | 5 |
| Nada da tabela | 0 | 0 |

Por limite 2, 3, 5 e 10, a tabela toda devolve em 46, 43, 49 e 41 com o lote, e em 17, 15, 15 e 1
com o domínio. O grupo tem de 1 a 9 itens, e em 39 dos 227 casos há item vivo nele. "Com texto"
devolve sozinho porque cada lote publica por si, em outro momento que o total da campanha. **Não foi
medido:** lotes publicados em momentos diferentes, pedido de reversão e campanha que cobre um lote e
mais itens de fora. Os lotes por estado, que o andamento segue dizendo, também não entraram:
contam lotes, e só diriam quantos itens há se cada lote tivesse um item.

**O que estes números não contam:** o grupo que o total da campanha e a concordância já devolvem
entre si, com ou sem a tabela. Com 60 itens no andamento e 58 medidos, nenhum de uma leitura só, são
os 2 que ninguém leu. Isso já existia e fica para a #1636.

**Por que um número volta a aparecer quando a regra passa a esconder mais.** A regra tenta as
combinações de números numa ordem fixa e mostra a primeira que não devolve grupo pequeno. Pesar o
item esvaziado recusa combinações que antes passavam. Em 11.250 casos com esvaziados, limites 3, 5 e
10, somem 1.103 números e voltam 92, por dois caminhos:

- **na mesma tela, 15:** a combinação seguinte esconde uns números e mostra outros. Somem "Com mais
  de uma leitura" e o resto, e volta "Decididos por todos". Na primeira tela que muda, nenhum número
  volta sem que outro suma;
- **numa tela seguinte, 77:** a anterior disse menos, há menos com que somar, e a seguinte pode
  dizer o que antes escondia.

## Alternativas recusadas

- **Dizer o número só quando a conta com as outras telas não devolver poucos itens.** Nos 24 casos
  que surgem depois do parecer, seria a concordância que teria de esconder um número dela, e a regra
  das três telas mudaria por um número que nenhuma decisão usa.
- **Tirar do andamento só a linha "Esvaziado", ou ela e o total.** Ainda devolve, como diz a tabela.
- **Aceitar e registrar a frequência, no parecer ou no andamento.** O grupo podia ser
  de itens vivos, e o que alguém já viu não volta atrás.

## Consequências

**Piora:** quem lê o parecer não sabe quantos itens saíram por esvaziamento; a Curadoria ainda vê na
página da campanha, e a Avaliação não. O parecer guardado mantém a contagem, e só a tela deixa de
dizê-la. Os outros motivos seguem como estavam, e o que some com eles não depende mais dos
esvaziados. A Avaliação deixa de ver também os itens com texto e os com pedido de reversão.

## O que reabre esta decisão

Uma tela da Avaliação voltar a dizer quantos itens há em cada condição, ou um caso em que as
telas somadas devolvam um grupo pequeno fora dos que a 0098 e esta aceitam.
