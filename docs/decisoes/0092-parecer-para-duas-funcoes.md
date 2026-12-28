# 0092 — A Avaliação recebe o parecer em números, e a Curadoria, também os itens

> Decisão substituída por [0106](0106-esvaziados-fora-do-parecer-e-do-andamento.md) quanto ao número
> de esvaziados do parecer. 2026-12-22. O que a resposta do parecer ainda pode devolver está na
> [0094](0094-resposta-do-parecer-pode-devolver-contagem.md).

## Contexto

O parecer diz se o conjunto de uma campanha está pronto e, quando não está, o que falta. Para quem
vai corrigir, o útil é a lista dos itens. Mas quem pede o parecer é a Avaliação, e o
[requisito 029](../requisitos/029-metrica-sem-texto.md) não deixa essa função receber o que aponta
um item. A Curadoria já lê o acervo e já alcança cada item por outra tela.

## Decisão

**A Avaliação pede o parecer e recebe só quantos itens impedem e por quê. A Curadoria lê o mesmo
parecer e recebe também quais são**, com o caminho para cada um. Nenhuma outra função o alcança.

A lista só aparece enquanto o parecer é do conjunto como ele está. Depois de uma mudança, a tela diz
que ele está desatualizado e não mostra número nenhum.

As contagens seguem a regra do recorte pequeno para as duas funções
([0080](0080-supressao-complementar-do-recorte-pequeno.md) e
[0088](0088-contagem-escondida-entre-leituras.md)). O parecer é comparado com todos os anteriores da
campanha e com o andamento: por ser publicado por último, é ele que esconde o seu número. A resposta
de cada conferência, "sim" ou "não", nunca se esconde.

Os resultados da medição aparecem só para a Avaliação, ao lado da resposta, e nunca a mudam.

## Recusados

**Só contagem, para todos.** A Curadoria saberia que faltam oito leituras e teria de procurar em
quais itens, no acervo que ela já lê.

**Os itens também para a Avaliação.** O número de um item aponta uma conversa, e a função foi feita
para não precisar disso.

**Esconder também a resposta.** Um "não" diz que ao menos um item impede. Sem ele não há parecer.

## Consequências

A tela é a mesma, em `/parecer`. A Avaliação a encontra no menu, e a Curadoria, pela campanha.

O parecer pode esconder mais que o mínimo: uma contagem escondida leva outras, até que nenhuma soma
conhecida a devolva. As somas conhecidas são a dos excluídos, a dos decididos, a de todos os itens
com texto e a dos que divergiram, que a proporção de acertos da concordância permite calcular.
Quando o andamento não acompanhou a mudança, somem também as de itens pendentes e as de esvaziados.

Contagem que já foi pequena num parecer da campanha segue escondida nos seguintes, mesmo depois de
crescer: mostrada depois, ela devolveria a antiga. A
[0093](0093-medicoes-seguidas-podem-devolver-contagem.md) aceita essa volta só entre medições
seguidas da concordância, e não vale para o parecer.

"Em dupla" menos "Divergências resolvidas" diz quantas duplas concordaram, mesmo que sejam poucas. O
parecer não acrescenta nada com isso: a concordância já mostra essa proporção, que não se esconde.

**Limite conhecido, que a #1512 fecha.** O andamento entrega o que o parecer esconde, e é nele que
isso se corrige:

- os itens com texto menos os "Decididos por todos" são os pendentes. O "sim" do parecer fica à
  vista, porque zero pode aparecer: se não falta leitura, os pendentes são as divergências abertas;
  se nenhuma está aberta, são os itens a que falta leitura;
- quando faltam as duas coisas, "De uma leitura só", na concordância, separa os pendentes;
- com as divergências abertas e a proporção de acertos da concordância, podem voltar também as
  resolvidas, um motivo ou o total de itens.

O parecer só se compara com o andamento do momento em que foi emitido. Um andamento mais antigo, que
alguém anotou, ainda permite a conta com ele.

A contagem de itens que alguém não decidiu, na tela da concordância, é de outro conjunto: conta a
leitura de cada pessoa, e o parecer conta o item como ficou. Uma não se subtrai da outra com
exatidão.

## O que reabre

Uma função nova que precise do parecer, ou a Avaliação passar a alcançar o acervo.
