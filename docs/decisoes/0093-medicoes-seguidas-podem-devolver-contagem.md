# 0093 — Uma medição pode devolver, em poucos casos, o que a anterior escondeu

> Decisão substituída por [0096](0096-medicao-final-da-campanha-encerrada.md) quanto à medição
> final da campanha encerrada. 2026-12-22. Substitui a 0088 só quanto a medições seguidas da mesma
> campanha.

## Contexto

A [0088](0088-contagem-escondida-entre-leituras.md) pede que a contagem escondida siga escondida
entre leituras em momentos diferentes. Na concordância, a contagem pequena de uma medição pode
crescer além do limite até a seguinte e aparecer. Com limite 5:

| Medição | Itens | `a` | `b` | P2 usou `a` em |
|---|---|---|---|---|
| Primeira | 42 | 22 | 40 | 2, escondido |
| Segunda | 62 | 42 | 40 | 22 |

Quem sabe que a campanha só acrescentou itens vê que os 20 novos são todos de `a` com `a`, e
22 - 20 = 2 devolve o que a primeira escondeu.

Em 1.268 pares de medições sorteados, só com as contagens que a tela mostra, voltaram na segunda
medição 7 de 757 usos por pessoa e 3 de 136 categorias que a primeira escondeu. Com a terceira,
são 8 e 4.

## Decisão

**Aceite que, entre medições seguidas da mesma campanha, uma contagem que cresceu além do limite
apareça, mesmo quando ela permite recalcular a que a medição anterior escondeu.**

A exceção é só essa. Continua valendo:

- a contagem pequena, ou que mudou menos que o limite desde qualquer medição anterior, some, com o
  que a devolva dentro da mesma medição ([0080](0080-supressao-complementar-do-recorte-pequeno.md));
- entre o andamento e a concordância, a tela que publica por último esconde o seu número;
- a medição pedida cedo demais é recusada, e o andamento segue a 0088 inteira.

## Alternativas recusadas

**Esconder em todas as medições seguintes o que uma escondeu.** Fecha o caso acima, mas a contagem
some para sempre, por maior que fique, e leva junto as que a devolveriam. Nos mesmos sorteios,
sumiria do que a tela mostra hoje:

| Contagem | Na segunda medição | Na terceira |
|---|---|---|
| Uso por pessoa | 51% | 67% |
| Troca entre categorias | 24% | 34% |
| Categoria | 14% | 18% |
| Par de pessoas | 13% | 17% |

## Consequências

A tela continua mostrando a contagem que cresceu, que é o que a Avaliação acompanha de uma medição
para a outra. **Piora:** quem guarda as medições de uma campanha pode, em poucos casos, recalcular
uma contagem pequena de antes. O sorteio não cobre toda campanha: a frequência pode ser outra.

## O que reabre esta decisão

A concordância passar a ser lida por quem não avalia o domínio, ou uma medida em campanha real que
devolva mais do que os sorteios devolveram.
