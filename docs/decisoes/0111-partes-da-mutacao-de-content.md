# 0111 — A mutação de `Core.Persistence.Content` passa a 96 partes, com corte acima de 200 s

> Decisão vigente. 2026-12-28. Exceção à régua congelada da
> [0065](0065-portao-rapido-e-regua-noturna.md). Substitui a
> [0095](0095-argumento-fora-da-regua-e-partes-pelo-tempo.md) só quanto às partes e ao corte de
> `Core.Persistence.Content`.

## Contexto

Com as 64 partes da 0095, a parte 49 passou dos 20 minutos da
[017](../operacao/017-teste-de-mutacao.md) nas execuções 52200262878 e 52300076422, e a 7 passou na
segunda. A 0095 manda reabrir a divisão quando uma parte passa do teto também ao ser reexecutada. A
49 coube na repetição da primeira execução, mas voltou a passar do teto na seguinte (#1619).

## Decisão

**Repartir `Core.Persistence.Content` em 96 partes e cortar por dentro todo membro da área que leve
mais de 200 s.** Nas outras áreas da tabela, o corte continua acima de 300 s.

A tabela da área recebe o tempo novo dos membros que os registros dessas execuções mediram por
inteiro. Não mudam os 20 minutos por parte, os 20 % de sobreviventes, os mutantes nem o que conta.

**Daqui em diante, repartir não é mais saída.** Outro módulo que não couber no teto pede solução que
não aumente a matriz.

## Medição

### Medido e piso

Com 64 partes, antes desta mudança: o job inteiro, em minutos. **Piso** é o job que o teto
interrompeu; o tempo que ele levaria até o fim não se conhece.

| Parte | 52200262878 | Repetição | 52300076422 |
|---|---|---|---|
| 49 | 21,3 | 14,8 | 21,0 (piso) |
| 7 | 18,8 | Não repetida | 20,6 (piso) |
| 36 | 20,5 (piso) | 17,9 | 15,6 |
| 57 | 20,7 (piso) | 14,9 | 19,2 |

O preparo foi medido em quatro partes da 52200262878 (34, 36, 49 e 57) e levou de 7,9 a 11,6
minutos. A tabela previa 5,8 minutos de mutantes para cada parte comum, a que não fica só com um
método da suíte. A 49 levou 8,3 minutos na primeira execução, 43 % a mais.

Os registros mediram 21 trechos por inteiro, e a tabela errou 39 s em cada um, na média. Os maiores
erros, em segundos:

| Membro | Na tabela | Medido |
|---|---|---|
| `IsInterval`, em `CampaignRule` | 259 | 477 |
| Segundo pedaço de `Values`, em `CampaignOpening` | 135 | 312 |
| Construtor de `WorkList` | 102 | 234 |
| `ItemsDigest`, em `CampaignGround` | Fora dela | 93 |

`Create`, em `OccurrenceJson`, estava fora da tabela e tem dois mutantes que rodam a suíte
inteira. O primeiro levou 147 s, **medidos**. O teto interrompeu o segundo, e os 147 s dele na
tabela são **estimados** pelo primeiro.

### Previsto

A pior parte comum, em minutos de job, com a tabela já corrigida, 12 minutos de preparo e 0,9 no
resto do job. O teto conta só o passo da mutação, cerca de meio minuto menor do que o job.

| Partes | Só pela tabela | Estimativa | Jobs na matriz |
|---|---|---|---|
| 64 | 19,0 | 20,7 a 21,6 | 218 |
| 80 | 17,7 | 19,6 a 20,6 | 234 |
| 88 | 17,3 | 19,1 a 20,1 | 242 |
| **96** | 17,2 | **18,1 a 18,7** | 250 |

**A pior parte é estimativa, não medida.** Ela soma à tabela uma fração, de 0,38 a 0,59, do que os
testes que cobrem cada mutante indicam a mais. A fração vem dos jobs das duas execuções com 64
partes. **A maior parte da variação entre os jobs não é explicada pela tabela**, nem por essa conta,
que responde por menos de um quinto dela. Só uma rodada completa com as 96 partes mostra o tempo
real.

O tempo de cada membro cortado se reparte entre os pedaços pelo que cada mutante levou ou, no que
não rodou, pelos testes que o cobrem ou pelo tempo que a tabela já dava ao pedaço dele. A remoção de
um bloco volta a rodar, sem contar, quando os mutantes de dentro dele vão para os pedaços, e isso
soma cerca de 2,6 minutos à área inteira.

A produção da exportação em segundo plano e a tela dela, ainda fora da `main`, somam 0,3 e 0,4
minuto à área inteira, pelos tokens.

## Alternativas recusadas

| Opção | Por quê |
|---|---|
| Continuar em 64 | A 49 passou do teto em duas execuções |
| 80 partes | A estimativa da pior parte passa do teto |
| 88 partes | Poupa 8 jobs, mas a estimativa da pior parte é de 1 a 1,4 minuto maior e encosta no teto |
| Refazer a tabela inteira pela cobertura | Ela explica pouco do tempo dos jobs |
| Corte acima de 200 s em todas as áreas | As outras não pediram, e cada corte repete blocos que não contam |

## Consequências

A noturna ganha 32 jobs, e a matriz vai a 250 dos 256 que o GitHub aceita: sobram 6 vagas. A
estimativa da pior parte fica mais de um minuto abaixo do teto, sem folga garantida.

Cada parte tem menos mutantes, e um sobrevivente pesa mais na proporção dela. Com os sobreviventes
das duas execuções, nenhuma das 96 passa dos 20 %: as piores são duas com 1 em 5, 20,0 %, no limite
e sem passar dele. Também é previsão. Em 23 partes, um sobrevivente novo já reprova.

## O que reabre esta decisão

- Parte da área que passe dos 20 minutos também quando reexecutada, ou em duas execuções.
- Módulo que não caiba no teto e para o qual não haja solução sem aumentar a matriz.
- O que reabre a 0095, no que vale para a tabela e o corte.
