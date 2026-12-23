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
- O andamento mostra itens por condição, do domínio ou de um lote (`?lote=N`), e lotes por estado,
  só do domínio. No domínio, mostra também a campanha aberta, ou a última encerrada: os itens
  decididos por todos, os que esperam outra leitura e os que têm mais de uma, com o total e a
  porcentagem declarada. Sem campanha, diz que não há.
- Os números do andamento são os últimos publicados, com a data, pela
  [0088](../decisoes/0088-contagem-escondida-entre-leituras.md). As partes de cada lote são
  os itens com texto, os esvaziados e os com pedido de reversão; o domínio soma o que os lotes
  publicaram. As partes da campanha são os decididos, os que esperam outra leitura, o resto do
  total, os que têm mais de uma leitura, o resto do total e o próprio total, que perde o item
  esvaziado. Os lotes por estado não apontam item e não entram na regra.
- Como o total de um lote e o da campanha aparecem em outras telas, a parte escondida leva junto a
  menor seguinte, até as escondidas somarem o limite. O aviso no lugar das duas é o
  mesmo, "Escondido para não revelar poucos itens": dois avisos diriam qual delas é a pequena, e a
  soma a devolveria.
- Os itens com mais de uma leitura ficam ao lado de N, os itens medidos que a concordância mostra.
  Pela [0088](../decisoes/0088-contagem-escondida-entre-leituras.md), a subtração entre as duas
  telas não pode devolver um número pequeno. Por isso a contagem só aparece quando a diferença
  para N é zero ou chega ao limite; entre 1 e o limite menos 1, ela se esconde, com a
  porcentagem, e ficam o total e o declarado. Zero aparece porque não é número pequeno
  ([0080](../decisoes/0080-supressao-complementar-do-recorte-pequeno.md)). A regra não vale quando não há medição
  guardada nem quando N está entre 1 e o limite menos 1, porque aí a concordância já esconde N.
  Cada medição guarda N contado uma vez e contado sempre, e a concordância pode mostrar qualquer
  medição guardada. Por isso a regra vale contra todo N da campanha.
- A concordância são quatro visões da última medição de uma campanha (`/concordancia` abre a mais
  recente, `/concordancia/{id}` a pedida): o resumo, onde diverge (`?ver=onde`), por pessoa
  (`?ver=pessoas`) e as medições anteriores (`?ver=anteriores`). Só o botão "Medir agora" mede. As
  pessoas aparecem pelo código da campanha, e nenhuma visão diz que o número aprova ou reprova.
- Todo resultado da concordância traz a sua base. Abaixo de 30 itens, ou do número que o domínio
  declara ([060](../operacao/060-configuracao-do-nucleo.md)), sai com a marca "Base pequena". O que
  a tela esconde está no [009](009-modulo-validacao.md). A fronteira não aparece, porque a medição
  guardada não a tem.
- Entre o andamento e a concordância, a tela que publica por último esconde o seu número. Se o
  andamento já mostrava "Com mais de uma leitura" quando a medição foi feita, e entre essa
  contagem e N a diferença vai de um até o limite do recorte pequeno menos um, a concordância
  esconde N, mesmo acima do limite; com diferença zero, nada se esconde. A medição guarda a
  contagem que o andamento mostrava, porque ele a troca depois, e nada guarda quando ele a escondia
  ou nunca tinha sido aberto.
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
  base atual. Vale para a campanha inteira, a última do domínio.
- A Avaliação chega ao parecer pelo menu, e a Curadoria, pela campanha; cada uma recebe o que a
  [0092](../decisoes/0092-parecer-para-duas-funcoes.md) diz. Mudou uma leitura, uma resolução, um
  esvaziamento ou a medição, ele aparece como desatualizado, sem número, até ser emitido outro.
- As contagens do parecer se comparam com as dos pareceres anteriores da campanha e com as do
  andamento. A de excluídos leva a de itens, porque as duas somam a campanha. A
  [0092](../decisoes/0092-parecer-para-duas-funcoes.md) diz que somas elas não podem devolver.
- O parecer é a condição de entrada da exportação: a X1, em
  [020](020-telas-exportacao-e-comparacao.md), mostra o parecer vigente.
- O sorteio guarda a semente para que a atribuição seja recalculável (requisito 016).
- Acessibilidade de tabelas e medidas: #591.
