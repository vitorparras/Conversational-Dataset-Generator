# 0108 — A mutação da exportação se reparte pelo tempo medido, em 16 partes

> Decisão vigente. 2026-12-27. Exceção à régua congelada da
> [0065](0065-portao-rapido-e-regua-noturna.md). Substitui a
> [0095](0095-argumento-fora-da-regua-e-partes-pelo-tempo.md) só quanto às partes e ao corte de
> `Core.Persistence.Content.Exporting`, que não está entre as áreas que ela reparte pelo tempo.

## Contexto

A área saiu de `Core.Persistence.Content` com projeto de teste próprio e 3 partes, repartidas pelo
número de tokens (#1619). Na execução 52200262878, a primeira com ela, as partes 1 e 3 passaram dos
20 minutos da [017](../operacao/017-teste-de-mutacao.md). As três tinham o mesmo peso, e o peso não
dizia o tempo: 9 mutantes de um só membro levaram 316 s.

## Decisão

**Repartir `Core.Persistence.Content.Exporting` em 16 partes, pelo tempo medido dos seus membros**,
com a mesma tabela, o mesmo corte por dentro e o mesmo aviso que a 0095 deu a Content, Ingestion e
People.

Não mudam os 20 minutos por parte, os 20 % de sobreviventes, os mutantes nem o que conta.

## Medição

Medido na execução 52200262878:

| Parte | Preparo | Mutantes iniciados | Tempo dos mutantes | Desfecho |
|---|---|---|---|---|
| 1 | 6,2 min | 51 de 53 | 823 s | Passou dos 20 min |
| 2 | Sem registro | 69 de 69 | Sem registro | 14,0 min no total |
| 3 | 6,4 min | 43 de 53 | 798 s | Passou dos 20 min |

Dos 163 mutantes iniciados, 161 tiveram resultado e 2, o último da parte 1 e o da parte 3, foram
cortados pelo teto. Dos 161, 8 sobreviveram: 1 na parte 1, 5 na parte 2 e 2 na parte 3. Um deles, o
da recusa da coleta sem quem escolhe o que sai, morre com o teste que acompanha esta decisão; os
outros 7 seguem na conta.

Previsto, com o tempo dos mutantes que faltaram e dos da parte 2 estimado pelos testes que os
alcançam, e o de `ExportRuns`, que entrou depois da execução, pelos tokens. A conta supõe 7,4
minutos de preparo na máquina mediana, 8,8 com a área 50 % maior, e soma 12 % ao tempo de cada
mutante, medido ou estimado pelos testes, para a troca entre um e outro; os de `ExportRuns` não
levam esse acréscimo. A máquina mais lenta leva 1,34 vez o tempo da mediana, como na
[0107](0107-partes-da-mutacao-de-core-ingestion.md). A pior parte, em minutos:

| Partes | Mediana | Mais lenta | Mediana, com a área 50 % maior | Mais lenta, com a área 50 % maior |
|---|---|---|---|---|
| 8 | 14,4 | 19,3 | 19,2 | 25,7 |
| 12 | 12,1 | 16,3 | 15,8 | 21,2 |
| **16** | 11,1 | 14,9 | 14,2 | 19,0 |
| 18 | 11,0 | 14,7 | 13,9 | 18,6 |

Os 50 % são o crescimento que a área ainda espera com as etapas da produção que faltam. Com 16
partes, a de maior proporção de sobreviventes fica perto de 17 %, já sem o que o teste mata.

## Alternativas recusadas

| Opção | Por quê |
|---|---|
| 3 partes com a tabela | A pior prevista leva 26,0 minutos: o tempo não cabe, por melhor que se divida |
| 8 ou 12 partes | Cabem hoje, e passam do teto na máquina mais lenta quando a área crescer |
| 18 partes ou mais | Repete o preparo em mais jobs para ganhar 0,3 minuto |

## Consequências

A área passa a ter uma tabela que envelhece, e parte dela é estimativa até a próxima medição: quem
muda a declaração de um membro medido acerta a entrada dele, e o membro novo pesa no máximo 10
segundos. A noturna ganha 13 jobs, e a matriz vai a 218 dos 256 que o GitHub aceita. Cada parte tem
poucos mutantes, e dois sobreviventes numa só pesam mais na proporção dela.

## O que reabre esta decisão

- Parte da área que passe dos 20 minutos também quando reexecutada.
- O que reabre a 0095, no que vale para a tabela e o corte.
