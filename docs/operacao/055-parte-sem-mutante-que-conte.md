# 055 — Parte da mutação noturna sem mutante que conte

> Operacional. 2026-12-03. Substitui a [054](054-mutacao-sem-cobertura.md) quanto às partes da
> mutação noturna.

A mutação noturna lista todas as partes de cada área. Uma parte pode não ter mutante que conte para
a régua da [017](017-teste-de-mutacao.md): morto ou sobrevivente. O resultado depende do motivo.

| A parte | Resultado |
|---|---|
| não tem código a mutar | passa com nota, sem rodar o Stryker |
| tem código, e o relatório do Stryker lista algum mutante, todos fora da conta | passa com nota |
| tem código, e o relatório não lista mutante algum | reprova |

Fora da conta fica o mutante que não compila ou que é ignorado. Sem código a mutar é a parte em que
todo trecho é inerte, como diz a 054, ou um `record` só com os parâmetros, sem valor padrão, chamada
à base nem corpo. A área que roda numa parte só reprova quando não tem mutante que conte.

## Limite

O relatório lista os mutantes do arquivo inteiro, também os de fora do trecho da parte. Por isso a
regra não acusa um trecho calculado errado, em que o filtro descarta todos os mutantes.
