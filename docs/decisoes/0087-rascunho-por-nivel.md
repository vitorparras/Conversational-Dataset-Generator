# 0087 — O rascunho da anotação é um por pessoa, item e nível

> Decisão substituída por [0091](0091-aviso-das-marcas-no-outro-nivel.md) quanto ao que a tela diz do
> rascunho do outro nível. 2026-12-17. Substitui a 0086 quanto ao rascunho único da pessoa no item.

## Contexto

Na conversa e no documento de mais de uma parte, a pessoa anota a mensagem ou o material inteiro, e
são duas anotações distintas. O rascunho, porém, era um só por pessoa e item: marcar o material numa
aba convertia o que outra aba marcava na mensagem, e gravar o material o apagava, contra o
[requisito 033](../requisitos/033-rascunho-de-anotacao-sobrevive.md).

## Decisão

**O rascunho é um por pessoa, item e nível, a mensagem ou o material inteiro, e cada um é guardado,
juntado e encerrado sem tocar no outro.**

- A gravação encerra só o rascunho do nível gravado. O envio atrasado do outro nível se soma ao
  rascunho desse nível.
- O formulário abre com o rascunho salvo por último. O outro continua guardado e volta quando a
  pessoa abre o item depois de gravar esse.
- Trocar de nível na página deixa guardado o rascunho do nível anterior. O formulário segue com
  o que está marcado nele, também o apoio dos blocos que não mostra.
- A gravação só é devolvida por marcas que a página não mostrou quando elas são do nível gravado.

O rascunho que já existe continua no nível em que estava. O resto da
[0086](0086-cookie-do-ultimo-envio-do-rascunho.md) continua valendo.

## Alternativas recusadas

| Opção | Por quê |
|---|---|
| Um rascunho só, convertido ao nível da última página | Gravar o material apaga o que outra aba marcou na mensagem |
| Juntar ao rascunho de um nível o que chega do outro | A marca feita para a mensagem entraria na anotação do material sem a pessoa pedir |
| Abrir o formulário com os dois | Ele grava um alvo por vez, e as marcas de um passariam por marcas do outro |

## Consequências

O banco guarda até dois rascunhos da pessoa por item, com o mesmo prazo e o mesmo descarte. O que
piora: a tela não diz que há um segundo rascunho enquanto o outro não é gravado, e ele vence no
prazo, contado da última mudança nele. Quem troca de nível e grava encontra depois o rascunho do
nível que deixou, mesmo que não o queira mais. O envio que o servidor não guardou num nível só é
recuperado pelo próximo do mesmo nível.

## O que reabre esta decisão

Um terceiro nível de anotação no mesmo formulário, ou a tela passar a mostrar os dois rascunhos.
