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

**Content continua em 48 partes, cortadas pelo tempo medido** nos 58 membros mais caros, e
**Agreement passa de 1 para 5**, com folga para o que a fase ainda acrescenta: 4 dariam uns 16
minutos. Migrations fica em 4. As outras áreas mantêm o corte que têm.

Não mudam os 20 minutos por parte, os 20 % de sobreviventes, os jobs obrigatórios nem a versão do
Stryker.

## Alternativas recusadas

| Opção | Por quê |
|---|---|
| Só aumentar as partes de Content | Com 126, mais do que cabe na matriz, a pior ainda daria uns 24 minutos |
| Contar os blocos que sobram | Muda a nota de cada área sem que o código ou o teste mude |
| Menos de 48 partes | Pela simulação, a pior parte fica entre 19 e 21 minutos com 44 ou 46, e entre 18,5 e 20,3 com 48 |
| Subir o teto de 20 minutos | Muda a régua, e a causa é o que ela roda à toa |

## Consequências

O tempo por membro envelhece com o código. Membro novo pesa pelos tokens. Quem muda a declaração de
um membro medido acerta a entrada dele na tabela, e o teste acusa a que sobrou. A parte que passar
do teto pede medição nova.

O maior membro de Content, sozinho, leva uns 18,5 minutos com o preparo: a folga é pequena, e só
dividir o método a aumenta.

## O que reabre

Versão nova do Stryker, que pode mudar como ele exclui a faixa ou ignora o bloco, ou parte que
volte a passar dos 20 minutos.
