# 0115 — A cadeia guarda o número da entrega, e não a quem ela foi

> Decisão vigente. 2026-12-29. Substitui a [0038](0038-marca-da-entrega-no-manifesto.md) quanto ao
> que a cadeia registra da entrega: era a quem e sob qual contrato. O resto dela segue valendo.

## Contexto

Quem recebe e a referência do contrato ficam cifrados no pedido de exportação, e abri-los deixa um
evento. A cadeia de custódia é em claro e nunca se apaga. Repetir nela quem recebe poria em claro,
para sempre, o que o pedido protege.

## Decisão

**O evento da entrega leva o número da entrega, o da produção, a marca, a condição de uso e dois
resumos. Nunca leva quem recebe nem o contrato.**

- **O caminho de volta é a marca.** A marca de uma cópia encontrada leva à entrega, a entrega leva
  ao pedido, e o pedido, aberto por quem é da Curadoria do domínio, diz quem recebeu e sob qual
  contrato.
- **Um resumo é o do conteúdo**, o mesmo da produção. **O outro é o do ZIP entregue, inteiro**, com
  o manifesto, que o primeiro não cobre.
- **A marca tem 12 consoantes maiúsculas, sorteadas a cada entrega.** Sem vogal nem algarismo, não
  parece nome nem documento.
- **Cada pedido se entrega uma vez, a quem pediu**, enquanto a aprovação vale, e só com o conteúdo
  da última produção. O banco recusa o resto.
- **A entrega é gravada antes de o arquivo sair**, na mesma transação do evento. Se a cadeia não
  grava, nada sai.
- **A condição gravada é a do conjunto**: a mais restrita entre as dos itens que saem.

## Alternativas recusadas

| Opção | Por quê |
|---|---|
| Quem recebe em claro na cadeia | O que está nela não se apaga nem se cifra depois |
| Quem recebe cifrado na cadeia | Perder a chave deixaria um evento que ninguém lê, e o pedido já o guarda |
| Resumo de quem recebe | Um nome curto se descobre por tentativa |
| Gravar depois de o arquivo sair | Uma falha no meio deixaria sair um arquivo sem registro |

## Consequências

- Saber a quem foi uma entrega exige a chave do domínio. Sem ela, a cadeia ainda diz qual entrega
  foi, quando, quem a retirou e sob qual condição.
- A tela que retira o arquivo ainda não existe. Ela nasce sob esta decisão: grava antes de enviar.
- Produzir outra vez depois da entrega não dá uma segunda: outra cópia é outro pedido.

## O que reabre esta decisão

Precisar provar a quem foi uma entrega sem a chave do domínio, ou o pedido deixar de guardar quem
recebe.
