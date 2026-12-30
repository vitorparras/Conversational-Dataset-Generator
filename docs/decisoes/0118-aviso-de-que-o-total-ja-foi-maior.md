# 0118 — O andamento avisa que o total já foi maior, e a sobra do item esvaziado fica aceita

> Decisão vigente. 2026-12-29. Substitui a 0117 só em três pontos: de qual total a sobra é contada,
> quantos casos dela o teste aceita e a resposta que faltava sobre o grupo de 9 itens. Completa a
> 0109 com a medida das campanhas com menos de 40 itens.

## Contexto

A [0117](0117-residuo-do-item-esvaziado.md) deixou uma pergunta aberta, se o grupo de até 9 itens no
limite 10 é aceitável, e um teste que ainda reprova por acaso. A
[0109](0109-total-da-campanha-na-regra-das-telas.md) mediu o custo da regra das telas em campanhas
de 40 a 400 itens, e disse que as menores ficaram fora.

Quando itens são esvaziados, o total da campanha cai. O andamento mostrava o total novo sem dizer
que ele já tinha sido maior, e quem não viu a tela antes não tinha como saber.

## Decisão

**Quando o total que o andamento mostra é menor que um que ele já disse, a tela avisa, e a regra das
telas conta com o aviso.** O texto fica logo abaixo dos números da campanha, sempre à vista:

> O total desta campanha já foi maior: itens foram esvaziados.

- O aviso não diz quantos itens nem quando, e continua nas leituras seguintes.
- Total escondido não gera aviso: ele só nasce de números que a tela mostrou.
- A tela e a regra leem o mesmo dado, e um não aparece sem o outro.
- A proteção supõe que quem lê leve o aviso em conta.
- O maior total já dito fica guardado com a leitura, no lugar que o andamento deixava em zero. O
  banco não muda.
- Leitura guardada antes desta decisão continua como está, sem aviso. A primeira publicada depois
  dela parte do maior total das duas últimas guardadas.

**Aceite a sobra da 0117, com grupo de até 9 itens no limite 10.** Ela passa a ser só a do item lido
e esvaziado antes do **primeiro total que o andamento já disse**, esteja ele na tela ou não.

**O teste sorteado aceita dois casos dessa sobra por limite numa execução, e só dela.** Qualquer
outro tipo que aceitava um segue reprovando no segundo, e um grupo que não é de tipo nenhum reprova
no primeiro.

**Aceite o que a regra esconde em campanha com menos de 40 itens.** A regra é a mesma para todo
tamanho.

## O que foi medido

Campanhas sorteadas, 2.400 por faixa e limite: 400 de cada um de seis tipos. **Não é dado real.** O
sorteio é o do próprio teste (`DrawnCampaign`), com menos itens, e a semente é 16361636. Em três dos
tipos, os de `DrawnCampaign.Emptied`, toda campanha tem item esvaziado. De 4 a 9 itens, só contam as
campanhas com pelo menos tantos itens quanto o limite: são 1.962 no limite 5 e nenhuma no 10.

O que deixa de aparecer com a regra da 0109, por limite:

| O que some | Itens | 2 | 3 | 5 | 10 |
|---|---|---|---|---|---|
| A medição inteira, com os índices | 4 a 9 | 3,7% | 10,2% | 15,6% | - |
| | 10 a 19 | 4,4% | 7,2% | 13,6% | 19,6% |
| | 20 a 39 | 3,5% | 5,5% | 7,4% | 17,1% |
| "De uma leitura só" | 4 a 9 | 10,0% | 18,7% | 26,9% | - |
| | 10 a 19 | 14,5% | 21,7% | 27,6% | 41,5% |
| | 20 a 39 | 11,7% | 21,1% | 30,1% | 46,5% |
| Números do andamento e da concordância | 4 a 9 | 2,6% | 5,8% | 7,7% | - |
| | 10 a 19 | 2,7% | 4,4% | 6,8% | 8,1% |
| | 20 a 39 | 2,1% | 3,6% | 5,2% | 8,5% |
| Total da campanha no andamento | 4 a 9 | 1,7% | 2,4% | 2,0% | - |
| | 10 a 19 | 0,5% | 0,9% | 1,4% | 0,7% |
| | 20 a 39 | 0,3% | 0,3% | 0,7% | 1,3% |
| Andamento inteiro | 4 a 9 | 0 | 0,1% | 0,4% | - |
| | 10 a 19 | 0 | 0 | menos de 0,1% | 0,1% |
| | 20 a 39 | 0 | 0 | 0 | 0,5% |

**A chance de o teste reprovar por acaso**, com os três limites juntos, cai de cerca de 0,3% das
execuções para cerca de 0,002% (95%: até 0,033%). A conta é a do máximo de dois já com o aviso, que
fecha parte da sobra.

## Alternativas recusadas

- **Guardar o total antigo e contar com ele sem avisar.** A tela esconderia números por um motivo
  que quem lê não vê.
- **Manter mais leituras antigas nas telas.** Muda o que a tela mostra e o banco, para dizer o mesmo
  que uma frase diz.
- **Manter um caso só da sobra por execução.** O teste reprovaria por um resíduo já aceito, e quem o
  visse reprovar aprenderia a rodá-lo de novo.
- **Afrouxar a regra em campanha pequena.** Nela, um grupo de poucos itens é uma parte maior da
  campanha.

## Consequências

**Melhora:** quem abre o andamento depois de itens serem esvaziados sabe por que o total diminuiu, e
a regra conta com isso ao escolher o que mostra.

**Muda:** alguns números que a regra escondia voltam a aparecer. Com o aviso, os itens esvaziados
podem estar entre os já medidos, e a conta que os escondia deixa de fechar.

**Piora:** em campanha com menos de 40 itens e limite 10, some mais de uma medição em cada
seis. Um segundo caso da sobra na mesma execução deixa de reprovar o teste, então ele demora mais a
mostrar que ela ficou mais comum.

## O que reabre esta decisão

Um grupo pequeno que volte sem depender de item lido e esvaziado antes do primeiro total já dito, a
sobra passando de dois casos por limite no teste sorteado, ou o uso real em campanhas com menos de
40 itens em que as medições façam falta.
