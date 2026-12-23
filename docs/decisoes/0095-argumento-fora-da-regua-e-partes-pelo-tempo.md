# 0095 — A régua não roda o argumento de `ConfigureAwait` e reparte pelo tempo medido

> Decisão vigente. 2026-12-23. Exceção à régua congelada da [0065](0065-portao-rapido-e-regua-noturna.md).

## Contexto

Na execução manual 51320623106, 18 das 48 partes de `Core.Persistence.Content`, a de
`Core.Agreement` e uma das 4 de `Core.Persistence.Migrations` passaram dos 20 minutos da
[017](../operacao/017-teste-de-mutacao.md). Nos logs das partes reprovadas de Content:

- 84 dos 348 mutantes testados eram o `false`→`true` do argumento de `ConfigureAwait`, que a 017 já
  tira da conta depois de rodar. Gastaram 54 dos 219 minutos de teste, um quarto do tempo.
- O número de tokens não diz o custo: um mutante com até 50 testes leva 6 s, e um com mais de 400,
  116 s.

A 0065 congela a régua, salvo simplificar ou remover.

## Decisão

**O mutante do argumento de `ConfigureAwait` deixa de rodar.** O passo entrega ao Stryker a faixa
de cada `false` como excluída; os outros mutantes da linha rodam e contam.

**A remoção de bloco que só tinha esse mutante continua fora da conta.** O Stryker 5.0.0 ignora a
remoção de um bloco com outro mutante ativo dentro. Sem o do argumento, o bloco que só tinha ele
passaria a contar, e a nota mudaria. O leitor do relatório tira da conta a remoção de bloco que
contém ao menos um desses argumentos e nenhum outro mutante que o Stryker tenha rodado. Esses
blocos já ficam fora da conta hoje: a regra só mantém isso.

**Três áreas se repartem pelo tempo medido** dos seus membros: Content, com 48 partes, e Ingestion e
People, com as mesmas 14 e 3. **Agreement passa de 1 para 4 partes.** Migrations fica em 4. As
outras áreas mantêm as partes e o corte que têm.

**O membro de mais de 300 segundos se corta por dentro**, em pedaços que rodam em partes
diferentes. Cada mutante dele continua em exatamente uma parte: o que atravessa o corte fica com o
membro. A remoção do bloco cujos mutantes ficaram em outra parte continua fora da conta, como hoje.
A [039](../operacao/039-repartir-a-mutacao.md) diz a regra e o teste que a prova.

**A parte aprovada que passa de 17 minutos sai como aviso** no resumo da rodada, para a tabela de
tempo ser refeita antes de o teto reprovar. O aviso não reprova.

Não mudam os 20 minutos por parte, os 20 % de sobreviventes, os jobs obrigatórios nem a versão do
Stryker.

## Alternativas recusadas

| Opção | Por quê |
|---|---|
| Só aumentar as partes de Content | Com 126, mais do que cabe na matriz, a pior ainda daria uns 24 minutos |
| Contar os blocos que sobram | Muda a nota de cada área sem que o código ou o teste mude |
| Menos de 48 partes | Com os membros inteiros, a pior parte simulada já fica entre 19 e 21 minutos com 44 ou 46 |
| Só repartir pelo tempo, com os membros inteiros | O maior membro de Content leva 18 minutos de teste, mais os 9 do preparo |
| Subir o teto de 20 minutos | Muda a régua, e a causa é o que ela roda à toa |

## Medição

As execuções manuais 51406399438 (Content) e 51413486279 (Ingestion e People) rodaram com teto de
45 minutos, só para medir todos os mutantes. Tempos na máquina mediana:

| Área | Mutantes | Preparo de cada parte |
|---|---|---|
| Content | 22.938 s | 567 s |
| Ingestion | 3.819 s | 250 s |
| People | 1.522 s | 224 s |

O preparo se repete em cada parte: compilar, rodar os testes e medir a cobertura. Mais partes
dividem só o tempo dos mutantes.

## Consequências

O tempo por membro envelhece com o código. Membro novo pesa no máximo 10 segundos até ser medido, e
a parte que o recebe pode levar mais que o previsto; o aviso de 17 minutos é o sinal. Quem muda a
declaração de um membro medido acerta a entrada dele na tabela, e o teste acusa a que sobrou. A
parte que passar do teto pede medição nova.

As máquinas da CI variam. O preparo de uma parte de Content levou de 6,6 a 11,4 minutos na mesma
execução, e uma parte com os mesmos mutantes foi de 15,8 a mais de 20 minutos. A folga da pior
parte tem de cobrir essa diferença.

## O que reabre

Versão nova do Stryker, que pode mudar como ele exclui a faixa ou ignora o bloco, ou parte que
volte a passar dos 20 minutos.
