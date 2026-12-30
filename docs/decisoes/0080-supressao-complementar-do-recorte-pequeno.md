# 0080 — O recorte pequeno esconde também o que permite recalculá-lo

> Decisão substituída por [0106](0106-esvaziados-fora-do-parecer-e-do-andamento.md) só quanto aos
> itens por condição no andamento, do domínio e de cada lote. 2026-12-13. Completa a decisão 0037 e
> o requisito 029.

## Contexto

O [requisito 029](../requisitos/029-metrica-sem-texto.md) recusa a contagem pequena o bastante
para apontar um item, e a [decisão 0037](0037-limite-do-recorte-pequeno.md) põe o limite na
configuração do domínio. Nenhum dos dois diz o que acontece com as contagens vizinhas. Uma tela que
esconde a parte e mostra o total, ou que mostra o domínio e cada lote, devolve a parte pela conta.

## Decisão

**A regra vale para contagens de itens; contagens de lotes não são recortadas.** Uma contagem de
itens de 1 até o limite menos 1 some, e o zero aparece.

**Quando uma contagem some, somem também o total e todo recorte que permita recalculá-la por soma
ou subtração.** Uma condição pequena em algum lote some também do domínio inteiro, e com ela o
total do domínio.

No núcleo, o limite de cada domínio vive na chave `Metrics:SmallSliceLimits`, descrita na
[060](../operacao/060-configuracao-do-nucleo.md).

## Recusados

**Esconder só a contagem pequena.** O total e as demais partes a devolvem por subtração.

**Recortar também as contagens de lotes.** Um lote por estado não aponta item nem texto, e
escondê-lo só tiraria de quem avalia a visão do andamento.

## Consequências

A visão do domínio esconde mais do que a soma dos lotes pediria sozinha: basta um lote pequeno
numa condição para ela sumir do domínio inteiro.
