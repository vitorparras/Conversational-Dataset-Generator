# 0107 — A mutação de `Core.Ingestion` se reparte pelo tempo medido, em 21 partes

> Decisão vigente. 2026-12-27. Exceção à régua congelada da
> [0065](0065-portao-rapido-e-regua-noturna.md). Substitui a
> [0095](0095-argumento-fora-da-regua-e-partes-pelo-tempo.md) só quanto às partes e ao corte de
> `Core.Ingestion`, que ela mantinha como estavam.

## Contexto

Em 18 partes, repartidas pelo número de tokens, a parte 8 passou dos 20 minutos da
[017](../operacao/017-teste-de-mutacao.md) nas execuções 52151642296 e 52180410855, e a parte 7, na
primeira delas. Na segunda, as outras 17 levaram de 10,0 a 19,5 minutos. Os testes já tinham sido
aliviados (#1615, #1616): o que sobra é a divisão, porque os tokens não dizem quantos testes
alcançam um membro.

## Decisão

**Repartir `Core.Ingestion` em 21 partes, pelo tempo medido dos seus membros**, com a mesma tabela,
o mesmo corte por dentro e o mesmo aviso que a 0095 deu a Content, Ingestion e People.

Não mudam os 20 minutos por parte, os 20 % de sobreviventes, os mutantes nem o que conta.

## Medição

Os tempos são os da execução 52180410855. Da parte 8, que não terminou, quatro mutantes têm o tempo
da 52151642296, e os que nenhuma das duas rodou, um tempo estimado pelos testes que os alcançam. Na
máquina mediana, os mutantes somam 10.994 s e o preparo de cada parte, 259 s. A máquina mais lenta
da execução levou 1,34 vez o tempo da mediana. A pior parte prevista, em minutos:

| Partes | Máquina mediana | Máquina mais lenta | Mais lenta, com mutantes 10 % mais lentos |
|---|---|---|---|
| 18 | 14,8 | 19,7 | 21,1 |
| 20 | 13,9 | 18,5 | 19,8 |
| **21** | 13,6 | 18,1 | 19,3 |
| 22 | 13,1 | 17,5 | 18,6 |

Os 10 % são a maior diferença entre as duas execuções nos 86 mutantes da parte 8 que ambas rodaram.
Eles somaram 856,7 s na primeira e 875,1 s na segunda, e o preparo antes da cobertura, que mede a
velocidade da máquina, 93,5 s e 105,4 s. Pela fase de cobertura a diferença é de 7 %; pelo tempo dos
testes, quase nenhuma.

## Alternativas recusadas

| Opção | Por quê |
|---|---|
| 18 partes com a tabela | Passa do teto se a máquina mais lenta coincidir com mutantes mais lentos |
| 20 partes | Chega a 19,8 minutos na pior previsão, sem folga para a tabela envelhecer |
| 22 partes ou mais | Repete o preparo em mais um job para ganhar 0,6 minuto onde 21 já cabem |
| Mais partes, ainda por tokens | O desequilíbrio continua, e a parte que concentra os caros volta a crescer |

## Consequências

A área passa a ter uma tabela que envelhece: quem muda a declaração de um membro medido acerta a
entrada dele, e o membro novo pesa no máximo 10 segundos até a próxima medição. A noturna ganha três
jobs. Numa máquina lenta, uma parte ainda pode passar dos 17 minutos do aviso.

## O que reabre esta decisão

- Parte de `Core.Ingestion` que passe dos 20 minutos também quando reexecutada.
- O que reabre a 0095, no que vale para a tabela e o corte.
