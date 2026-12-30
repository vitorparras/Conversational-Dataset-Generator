# 0117 — O que o item esvaziado antes do primeiro total ainda devolve, medido de novo

> Decisão substituída por [0118](0118-aviso-de-que-o-total-ja-foi-maior.md) quanto a de qual total a
> sobra é contada, a quantos casos o teste aceita e ao grupo de 9 itens. 2026-12-28. Completa a 0098
> e a 0106 quanto ao que ainda sobra com o item esvaziado: em que limites, de que tamanho e contado
> de qual total.

## Contexto

A [0098](0098-item-esvaziado-e-proporcao-no-andamento.md) aceita um resíduo das telas somadas: o que
volta por causa do item lido e esvaziado antes do primeiro total. A
[0106](0106-esvaziados-fora-do-parecer-e-do-andamento.md) refez a frequência dele. Duas quedas do
teste sorteado no mesmo dia, uma no limite 10 e outra no 3, mostraram que o texto das duas diz menos
do que acontece:

- **Os limites.** A 0106 só achou casos nos limites 2 e 3.
- **O tamanho do grupo.** A 0106 diz 1 item, e a 0098, de 1 a 4.
- **O total.** A 0098 diz "o primeiro total que as telas mostram". O teste conta a partir do
  primeiro que elas **ainda** mostram: um andamento novo troca o total que o anterior dizia.

## Decisão

**Leia o resíduo como o do item lido e esvaziado antes do primeiro total que as telas ainda
mostram.** Ele aparece nos limites 3, 5 e 10, além do 2 que a 0106 já dizia, e pode devolver mais de
um item, com item vivo entre eles.

A regra das telas e o teste não mudam. O teste segue reprovando no segundo caso do mesmo
limite numa execução.

## O que foi medido

Campanhas sorteadas de 40 a 400 itens, com esvaziados, somando até quatro números. **Não é dado
real.** A semente é 16501650, e o sorteio, o do próprio teste.

| Limite | Campanhas | Casos | Em 10 mil (95%) | Tamanho do grupo |
|---|---|---|---|---|
| 3 | 24.000 | 5 | 0,7 a 4,9 | 1, 1, 1, 2 e 2 |
| 5 | 18.000 | 6 | 1,2 a 7,3 | 1, 2, 3, 3, 4 e 4 |
| 10 | 18.000 | 0 | até 2,1 | nenhum caso |

São 11 em 60.000, ou 2,8 em 15.000 (95%: 1,4 a 4,9). Não passa dos 3 em 15.000 da 0106. O limite 2
não foi medido de novo.

**As quatro campanhas das duas quedas** devolvem 1 e 2 itens no limite 3. No 10, uma devolve 1, e a
outra, um grupo de 2 e um de 9 itens, todos vivos. O de 9 é o maior visto. **Ele passa do "de 1 a 4"
da 0098, e a aceitação desse tamanho está pendente:** esta decisão só o registra.

Nos 15 casos, contados os 11 e os 4:

- em 12 há item vivo no grupo;
- sem os itens lidos e esvaziados antes do primeiro total ainda mostrado, nenhum devolve nada;
- em 5, um total mais antigo já tinha sido dito e saiu da tela antes desse.

**A [0109](0109-total-da-campanha-na-regra-das-telas.md) não abriu nem fechou o resíduo.** Os 15
casos mostram as mesmas telas e devolvem os mesmos grupos com a regra anterior a ela. Nas mesmas
campanhas, a regra anterior dá 7 casos dele no limite 3, entre eles os 5 da tabela, e 0 no 10.

**Ressalva sobre as duas quedas.** Dois casos em 200 campanhas, como na queda do limite 10, é raro
para a taxa medida: no alto do intervalo, ocorre em 0,08% das execuções. Não se achou causa além do
acaso, e ela não está descartada. Nos três limites juntos, a chance de duas quedas ou mais desde
2026-12-25, quando o teste passou a aceitar um caso só, é de até 25%.

## Alternativas recusadas

- **Aceitar dois casos por execução no teste.** Ele reprovaria menos por acaso, e também demoraria
  mais a mostrar que o resíduo ficou mais comum.
- **Editar a 0098 e a 0106.** Decisão não se reescreve; as duas passam a apontar para esta.

## Consequências

**Piora:** o que a 0106 dizia ser de 1 item, nos limites 2 e 3, também ocorre no 5 e no 10, e com
mais itens. O teste ainda pode reprovar por acaso, em cerca de 0,3% das execuções, somados os três
limites (95%: 0,04% a 1,5%).

## O que reabre esta decisão

A resposta sobre o grupo de 9 itens, um caso que não dependa de item lido e esvaziado antes do
primeiro total ainda mostrado, ou uma frequência acima do intervalo da tabela.
