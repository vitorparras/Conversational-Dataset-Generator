# 0088 — A contagem escondida segue escondida entre leituras em momentos diferentes

> Decisão substituída por [0093](0093-medicoes-seguidas-podem-devolver-contagem.md) quanto a medições
> seguidas da mesma campanha, por [0094](0094-resposta-do-parecer-pode-devolver-contagem.md) quanto
> às respostas do parecer, por [0096](0096-medicao-final-da-campanha-encerrada.md) quanto à medição
> final da campanha encerrada e a casos raros das telas somadas, e por
> [0106](0106-esvaziados-fora-do-parecer-e-do-andamento.md) quanto aos itens por condição no
> andamento, do domínio e de cada lote. 2026-12-21. Completa a decisão 0080 e o requisito 029.

## Contexto

A [decisão 0080](0080-supressao-complementar-do-recorte-pequeno.md) impede que uma contagem pequena
seja recalculada dentro de uma mesma leitura. Entre duas leituras ela ainda aparece: quem anota o
número de ontem e subtrai do de hoje descobre que só um item mudou, e em quê.

## Decisão

**O que já foi publicado só dá lugar a um número novo quando nenhuma parte mudou por menos que o
limite.** Cada parte ficou igual ou mudou pelo menos o limite do recorte pequeno do domínio
([0037](0037-limite-do-recorte-pequeno.md)), e ao menos uma mudou. A mudança conta nos dois
sentidos. Enquanto isso não acontece, fica o publicado, com a data.

O total do domínio soma os números publicados, e não os de agora.

A regra vale para a tela de andamento e para a medição de concordância guardada. Cada uma declara,
na sua documentação, quais são as suas partes: a parte esquecida devolve o que as outras escondem.

## Recusados

**Publicar em dias marcados.** A diferença entre duas datas ainda revela a mudança pequena.

**Pesar só o total.** Uma parte sobe e outra desce, o total mal se mexe, e a mudança pequena aparece
em cada uma.

**Arredondar a contagem.** Quando o arredondado troca de valor, conta onde o número estava.

## Consequências

O número na tela fica para trás do banco, e a data ao lado dele diz de quando é. Num lote parado
perto do limite, a última mudança pode nunca aparecer: é o preço de não apontar o item.

Uma medição pedida cedo demais é recusada, com o motivo, em vez de guardada.

## O que reabre

Um limite por domínio que deixe de servir às duas leituras, ou uma tela nova que mostre contagens
sem uma última leitura publicada com que comparar.
