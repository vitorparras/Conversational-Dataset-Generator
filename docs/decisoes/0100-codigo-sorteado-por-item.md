# 0100 — Cada item tem um código sorteado, e o sorteio da campanha o usa

> Decisão vigente. 2026-12-26.

## Contexto

O sorteio de uma campanha se refaz por fora ([módulo de
anotação](../arquitetura/008-modulo-anotacao.md)), e o requisito
[016](../requisitos/016-metricas-recalculaveis.md) pede que quem recebe o dataset refaça as contas
dele. Até aqui, o que nomeava o item na conta era o número dele no banco. Esse número é
sequencial: diz em que ordem o item entrou e quais vieram juntos no mesmo lote. Quem recebe o
arquivo exportado ([014](../requisitos/014-exportacao-declara-o-recorte.md)) precisa do nome que a
conta usa para conferir o sorteio, e não deve receber com ele a ordem nem o lote.

## Decisão

**Dê a cada item um código sorteado na gravação, que nunca muda, e sorteie a campanha por ele.**

- São dezesseis letras e algarismos, sem os que se confundem à leitura (0, 1, I e O), do gerador
  aleatório do banco, únicos no domínio. O item gravado antes recebe o dele na migração.
- O banco recusa mudar o código no item, a qualquer usuário. A lista dos itens, de onde o sorteio o
  lê, guarda uma cópia que a aplicação só pode ler. A cópia de segurança leva o código, e a
  restauração devolve o mesmo.
- A campanha guarda por qual dos dois foi sorteada. A que já existia fica pelo número, inclusive
  quando o que alguém deixou é repartido de novo; toda campanha aberta daqui em diante é pelo
  código.

## Alternativas recusadas

- **Publicar o número do item.** Entrega a ordem de entrada e o lote de cada um.
- **Criar o código só no arquivo exportado e deixar o sorteio no número.** O número não sairia, e
  quem recebe o arquivo não teria como refazer o sorteio.
- **Derivar o código do número por um resumo.** Os números são poucos e seguidos: quem testa todos
  desfaz o resumo.
- **Refazer pelo código o sorteio das campanhas já abertas.** O resultado seria outro, e a divisão
  que as pessoas receberam deixaria de se conferir.

## Consequências

- Quem tem a semente, os códigos das pessoas e dos itens e quem já leu cada um refaz o sorteio sem
  saber a ordem nem o lote.
- **Piora:** há duas formas de nomear o item no sorteio, e a do número fica enquanto existir
  campanha sorteada por ela. O sorteio dessas não se confere só com os códigos.
- **Piora:** desfazer custa caro. A campanha sorteada pelo código só se confere com ele, então o
  código não pode ser trocado nem apagado.
- **Piora:** o código é estável. Quem recebe dois arquivos do mesmo domínio liga por ele o mesmo
  item nos dois.
- O código não troca o número nas telas de quem já alcança o material.

## O que reabre esta decisão

- Um código repetido no mesmo domínio, que o banco recusaria na gravação.
- A exigência de que dois arquivos exportados do mesmo domínio não se liguem item a item.
