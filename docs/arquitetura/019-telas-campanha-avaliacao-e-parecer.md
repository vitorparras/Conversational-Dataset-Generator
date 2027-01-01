# 019 — Telas de campanha, avaliação e parecer

> Descrição. 2026-11-04.
> Estado no código: existem a campanha, em `/campanha`, a atribuição, em `/campanha/atribuicao`,
> o andamento, em `/andamento`, a concordância, em `/concordancia`, e o parecer, em `/parecer`; as
> rotas estão em `core/src/Core.Host/Endpoints/`.

Campanha de anotação, andamento, concordância e parecer do recorte. Nenhuma tela mostra texto:
a métrica é sem texto (requisito 029) e consultá-la fica registrado como acesso.

| ID | Tela | Função | Mostra | Faz | Fase | Issue |
|---|---|---|---|---|---|---|
| P1 | Campanha | Curadoria | Regra de dupla anotação, arbitragem, sugestão automática, critério de parada; congelada enquanto roda | Declara e congela | 8 | #621 (regra #136) |
| P2 | Atribuição | Curadoria | Por código: itens, decididos, dupla e o que deixou quem saiu; a semente de cada sorteio | Reparte o que falta e consulta de quem é um código | 8 | #622 (regra #137, #138) |
| M1 | Andamento | Avaliação | Contagens e estado da campanha, sem texto | Consulta | 6 | #623 (regra #118) |
| M1 | Concordância | Avaliação | Total, parcial, alfa, principal, dimensões; onde a divergência se concentra; "Pequeno demais para mostrar" no lugar do número | Consulta e mede | 8 | #624 (regra #145) |
| M2 | Parecer do recorte | Avaliação e Curadoria | Pronto ou não, com o que impediu, em números; à Curadoria, também quais itens; o coeficiente só como informação, à Avaliação | A Avaliação emite; as duas consultam | 8 | #625 (regra #152) |

## Observações

- A M1 tem duas telas: o andamento nasce na fase 6 e a concordância, na 8 (requisitos 013 e 016).
- O andamento mostra, do domínio, os lotes por estado e a campanha aberta, ou a última encerrada: os
  itens decididos por todos, os que esperam outra leitura e os que têm mais de uma, com o total e a
  porcentagem dele. A proporção declarada na abertura não aparece: com ela, a conta diria quantos
  itens da dupla ninguém leu
  ([0098](../decisoes/0098-item-esvaziado-e-proporcao-no-andamento.md)). Sem campanha, diz que não
  há. Os decididos por todos incluem os não decidíveis, e a tela diz isso sem dizer quantos são: um
  número só deles daria o dos outros por subtração
  ([0123](../decisoes/0123-leitura-sem-decisao-escolhida-conta-igual-no-parecer.md)).
- O andamento não mostra itens por condição, do domínio nem de um lote, porque somados às outras
  telas devolviam poucos itens
  ([0106](../decisoes/0106-esvaziados-fora-do-parecer-e-do-andamento.md)). Exemplo, numa campanha
  que cobre um lote inteiro: 68 itens com texto no lote e, depois, 65 itens na campanha dizem que 3
  foram esvaziados. O que cada lote já tinha publicado fica guardado no banco, e nenhuma tela o lê.
  A condição de cada item fica no acervo, que é da Curadoria
  ([016](016-telas-ingestao-e-acervo.md)).
- Os números da campanha no andamento são os últimos publicados, com a data na linha de status, pela
  [0088](../decisoes/0088-contagem-escondida-entre-leituras.md). As partes dela são os decididos, os
  que esperam outra leitura, o resto do total, os que têm mais de uma leitura, o resto do total e o
  próprio total, que perde o item esvaziado. Os lotes por estado não apontam item e não entram na
  regra. Também ficaram fora do sorteio da 0106: contam lotes, e só diriam quantos itens há se cada
  lote tivesse um item.
- Quando o total à vista é menor que um que o andamento já disse, a tela avisa logo abaixo dos
  números da campanha: "O total desta campanha já foi maior: itens foram esvaziados." O aviso não
  diz quantos nem quando, continua nas leituras seguintes, e a regra abaixo conta com ele
  ([0118](../decisoes/0118-aviso-de-que-o-total-ja-foi-maior.md)). Exemplo: de 40 itens para 30, a
  tela mostra 30 e o aviso. Com o total escondido, ele não nasce.
- Com o total da campanha à vista, a parte escondida leva junto a menor seguinte,
  com todas as iguais a ela, até a soma das escondidas não dizer nenhuma. O aviso no lugar delas é o
  mesmo, "Escondido para não revelar poucos itens": outro aviso diria qual delas é a pequena, e a
  soma a devolveria.
- Entre o andamento, a concordância e o parecer vale uma regra só: nenhuma soma ou diferença dos
  números das telas, no mesmo momento ou entre duas publicações, devolve quantos itens tem um grupo
  de um até o limite do recorte pequeno menos um. O total da campanha entra nela como os outros
  ([0109](../decisoes/0109-total-da-campanha-na-regra-das-telas.md)). Exemplo, com limite 5: 62
  itens com mais de uma leitura e 40 de uma leitura só, menos 60 decididos por todos e 38 esperando
  outra leitura, são as 4 divergências abertas. A diferença zero não esconde nada, nem a que não
  conta item: 60 decididos e 62 itens medidos ficam a 2, mas os decididos incluem itens de uma
  pessoa só. Entre duas medições da mesma campanha valem a
  [0093](../decisoes/0093-medicoes-seguidas-podem-devolver-contagem.md) e, na final, a
  [0096](../decisoes/0096-medicao-final-da-campanha-encerrada.md). O item esvaziado entra na conta:
  sai do total, que é um número de cada momento, e a medição que já o contava segue contando. De 281
  itens para 261, com 260 decididos, os decididos se escondem com limite 10. Telas de mesmas
  contagens são pesadas em toda ordem em que podem ter saído, porque a medição não guarda qual saiu
  antes. O que ainda sobra está na
  [0098](../decisoes/0098-item-esvaziado-e-proporcao-no-andamento.md), na
  [0106](../decisoes/0106-esvaziados-fora-do-parecer-e-do-andamento.md) e na
  [0117](../decisoes/0117-residuo-do-item-esvaziado.md), e a
  [0118](../decisoes/0118-aviso-de-que-o-total-ja-foi-maior.md) o aceita.
- A tela que publica por último esconde o seu número. O andamento escolhe o que mostra quando
  publica, contra a sua publicação anterior, as duas últimas medições que a concordância mostra e os
  dois últimos pareceres, e guarda a escolha com as contagens até publicar de novo. Procura manter
  os decididos e os que têm mais de uma leitura; esconde antes os que esperam outra. Se nenhuma
  escolha com o total serve, tenta as mesmas sem ele. Exemplo, com limite 5: de 100 itens, 60
  medidos e 37 de uma leitura só deixam 3 sem leitura. O andamento esconde o total e esses 3, e
  mostra os 97 decididos e os 60 com mais de uma leitura.
- A tabela diz quais contagens do andamento se comparam com N, os itens medidos que a concordância
  mostra. "Sozinha" é a diferença direta entre as duas; "na soma", só com outras contagens.

| Contagem do andamento | Contra N | O que a conta devolveria |
|---|---|---|
| Decididos por todos | Sozinha, com todos os itens lidos por duas pessoas; senão, na soma | As divergências abertas, e também que as poucas que a concordância mostra seguem todas abertas |
| Esperando outra leitura | Na soma, com "De uma leitura só" | As divergências abertas |
| Com mais de uma leitura | Sozinha | Os itens que alguém não decidiu e os repetidos |
| Total da campanha | Sozinha, sem nenhum de uma leitura só; senão, na soma | Os itens fora da medição: sem leitura, não decididos, repetidos ou esvaziados |

- A concordância são quatro visões da última medição de uma campanha (`/concordancia` abre a mais
  recente, `/concordancia/{id}` a pedida): o resumo, onde diverge (`?ver=onde`), por pessoa
  (`?ver=pessoas`) e as medições anteriores (`?ver=anteriores`). Só o botão "Medir agora" mede. As
  pessoas aparecem pelo código da campanha, e nenhuma visão diz que o número aprova ou reprova.
  O aviso do que houve com a medição pedida, mesmo recusada, vem acima do resumo, na mesma página.
  Por poucos itens novos, só a campanha aberta recusa; a que já é das leituras atuais não se repete.
  O aviso é um só, "nenhum ou poucos itens novos desde" o dia da anterior, e não diz qual dos dois.
  Na final com poucos itens novos, o alfa sai escondido no resumo, em "Medições anteriores" e no
  parecer, e a parcial fica. Se, com o que o andamento e o parecer já mostraram, ela
  devolveria poucos itens, nenhum número dela aparece, e a tela diz por quê.
- Todo resultado da concordância traz a sua base. Abaixo de 30 itens, ou do número que o domínio
  declara ([060](../operacao/060-configuracao-do-nucleo.md)), sai com a marca "Base pequena". O que
  a tela esconde está no [009](009-modulo-validacao.md), e o número escondido leva a mesma marca do
  andamento, também em "O que ficou fora da conta". A fronteira não aparece, porque a medição
  guardada não a tem.
- Quando a concordância publica por último, esconde primeiro "De uma leitura só", ou "Alguém não
  decidiu" com "Repetidas", e só esconde N, mesmo acima do limite, se a conta ainda devolver poucos
  itens. A medição guarda quantos itens divergiram, onde a campanha estava e o que mostravam as duas
  últimas publicações do andamento e os dois últimos pareceres, porque isso muda depois. A
  medição de antes dessa guarda se esconde só pela contagem "Com mais de uma leitura", a poucos
  itens de N.
- Os itens medidos são a base de todo valor, e várias taxas juntas os devolvem: escondidos eles,
  nenhum número da medição aparece, só o aviso que diz por quê. O custo é perder a medição inteira
  na tela quando poucos itens ficaram fora da conta e o andamento já tinha sido aberto.
- Campanha nunca medida mostra na concordância a contagem "Com mais de uma leitura" que o andamento
  mostra, com o mesmo corte. A contagem do momento não aparece: a diferença entre as duas
  devolveria os poucos itens lidos depois. Se o andamento a esconde ou não foi aberto, nada se diz.
- A campanha são quatro telas: a situação (`/campanha`), a declaração (`/campanha/nova`), a
  conferência do que congela (`/campanha/conferir`) e o encerramento (`/campanha/encerrar`), que diz
  quantos itens faltam e quantas divergências estão abertas, que ainda se arbitram depois dele. O
  item com divergência que ainda espera a leitura de mais uma pessoa entra nas duas contagens.
  Quantos itens ainda voltariam à mesma pessoa, a tela não diz.
  Na conferência e na situação, a porcentagem dos que voltam é dos itens de cada pessoa, sem total,
  como o sorteio faz ([008](008-modulo-anotacao.md)); a dos em dupla é de todos os itens, com total.
  Declarar e abrir são um ato só, e cada domínio tem uma aberta por vez. O endereço da conferência,
  aberto direto, leva à declaração. O total de itens da situação é o da abertura; os esvaziados
  depois são ditos à parte.
- A atribuição são três telas, sem nome de ninguém nas duas primeiras: a situação
  (`/campanha/atribuicao`), a confirmação do novo sorteio (`/campanha/atribuicao/redistribuir`), que
  diz quanto cada código recebe e quantos itens ficam sem par, e a consulta de um código
  (`/campanha/pessoas/{codigo}`), que só abre o nome depois do botão e a registra. Ninguém atribui
  item a item.
- O que o andamento esconde segue a [0080](../decisoes/0080-supressao-complementar-do-recorte-pequeno.md).
- A campanha congelada não se edita: mudar a regra é declarar outra (decisão
  [0017](../decisoes/0017-dupla-anotacao-e-arbitragem.md)).
- Recorte pequeno não vira número: a tela diz que é pequeno demais, no limite da
  [0037](../decisoes/0037-limite-do-recorte-pequeno.md), e nenhum coeficiente o substitui.
- O item que volta a quem anota é igual a um item novo; a marca nunca chega à página.
- O parecer confere cinco coisas, e o que não pôde ser conferido é "não": campanha encerrada, as
  leituras que ela pediu, nenhuma divergência aberta, excluídos contados por motivo e medição da
  base atual. Vale para a campanha inteira, a última do domínio. O número escondido leva, em toda a
  tela, a mesma marca do andamento. Quantos itens foram esvaziados, ele não diz a nenhuma das duas
  funções, e a soma dos excluídos não os conta
  ([0106](../decisoes/0106-esvaziados-fora-do-parecer-e-do-andamento.md)).
- A Avaliação chega ao parecer pelo menu, e a Curadoria, pela campanha; cada uma recebe o que a
  [0092](../decisoes/0092-parecer-para-duas-funcoes.md) diz. Mudou uma leitura, uma resolução, um
  esvaziamento ou a medição, ele aparece como desatualizado, sem número, até ser emitido outro.
- O item em que a arbitragem escolheu a leitura que não decidiu conta entre os excluídos, com o
  motivo dela, e não entre as divergências resolvidas
  ([0123](../decisoes/0123-leitura-sem-decisao-escolhida-conta-igual-no-parecer.md)). O parecer emitido
  antes dessa regra, em campanha com item desses, também aparece como desatualizado. Só a última
  campanha do domínio recebe parecer: numa anterior, ele fica assim, e a exportação dela, travada
  sem conserto.
- Emitir o parecer publica antes o andamento, que já conta com as respostas que ele vai dar; o
  parecer sai por último e esconde o que ainda devolver poucos itens. Some primeiro o total do
  conjunto com as divergências resolvidas, também quando devolveriam poucos itens com o total da
  campanha e a concordância ([0109](../decisoes/0109-total-da-campanha-na-regra-das-telas.md));
  depois, os excluídos por motivo; e por fim o que falta ler e as divergências abertas. A resposta
  "sim" ou "não" nunca some, nem o zero que ela diz. Por isso resta um caso, aceito na
  [0094](../decisoes/0094-resposta-do-parecer-pode-devolver-contagem.md): o "sim" ainda pode
  devolver poucos itens a quem guarda o que as outras telas mostraram antes dele. A
  [0096](../decisoes/0096-medicao-final-da-campanha-encerrada.md) aceita outros, raros, das três
  telas somadas.
- As contagens do parecer se comparam com as dos pareceres anteriores da campanha e com as do
  andamento. A de excluídos leva a de itens, porque as duas somam a campanha. A
  [0092](../decisoes/0092-parecer-para-duas-funcoes.md) diz que somas elas não podem devolver. O
  parecer guarda por qual regra contou o item da
  [0123](../decisoes/0123-leitura-sem-decisao-escolhida-conta-igual-no-parecer.md), e a comparação
  leva isso em conta.
- O parecer é a condição de entrada da exportação: a X1, em
  [020](020-telas-exportacao-e-comparacao.md), mostra o parecer vigente.
- O sorteio guarda a semente para que a atribuição seja recalculável (requisito 016).
- Acessibilidade de tabelas e medidas: #591.
