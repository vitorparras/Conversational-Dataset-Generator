# 019 — Telas de campanha, avaliação e parecer

> Descrição. 2026-11-04.
> Estado no código: existem a campanha, em `/campanha`, a atribuição, em `/campanha/atribuicao`,
> o andamento, em `/andamento`, e a concordância, em `/concordancia`; as rotas estão em
> `core/src/Core.Host/Endpoints/`.

Campanha de anotação, andamento, concordância e parecer do recorte. Nenhuma tela mostra texto:
a métrica é sem texto (requisito 029) e consultá-la fica registrado como acesso.

| ID | Tela | Função | Mostra | Faz | Fase | Issue |
|---|---|---|---|---|---|---|
| P1 | Campanha | Curadoria | Regra de dupla anotação, arbitragem, sugestão automática, critério de parada; congelada enquanto roda | Declara e congela | 8 | #621 (regra #136) |
| P2 | Atribuição | Curadoria | Por código: itens, decididos, dupla e o que deixou quem saiu; a semente de cada sorteio | Reparte o que falta e consulta de quem é um código | 8 | #622 (regra #137, #138) |
| M1 | Andamento | Avaliação | Contagens e estado da campanha, sem texto | Consulta | 6 | #623 (regra #118) |
| M1 | Concordância | Avaliação | Total, parcial, alfa, principal, dimensões; onde a divergência se concentra; "Pequeno demais para mostrar" no lugar do número | Consulta e mede | 8 | #624 (regra #145) |
| M2 | Parecer do recorte | Avaliação | Sim ou não, com a lista do que impediu; o coeficiente só como informação | Consulta | 8 | #625 (regra #152) |

## Observações

- A M1 tem duas telas: o andamento nasce na fase 6 e a concordância, na 8 (requisitos 013 e 016).
- O andamento mostra itens por condição, do domínio ou de um lote (`?lote=N`), e lotes por estado,
  só do domínio. O estado da campanha ainda não aparece nele.
- A concordância são quatro visões da última medição de uma campanha (`/concordancia` abre a mais
  recente, `/concordancia/{id}` a pedida): o resumo, onde diverge (`?ver=onde`), por pessoa
  (`?ver=pessoas`) e as medições anteriores (`?ver=anteriores`). Só o botão "Medir agora" mede. As
  pessoas aparecem pelo código da campanha, e nenhuma visão diz que o número aprova ou reprova.
- Todo resultado da concordância traz a sua base. Abaixo de 30 itens, ou do número que o domínio
  declara ([060](../operacao/060-configuracao-do-nucleo.md)), sai com a marca "Base pequena". O que a
  tela esconde está no [009](009-modulo-validacao.md). A fronteira não aparece, porque a medição
  guardada não a tem.
- Entre o andamento e a concordância, a tela que publica por último esconde o seu número. Se o
  andamento já mostrava "Com mais de uma leitura" quando a medição foi feita, e entre essa contagem e
  os itens medidos a diferença vai de um até o limite do recorte pequeno menos um, a concordância
  esconde os itens medidos, mesmo acima do limite; com diferença zero, nada se esconde. A medição
  guarda a contagem que o andamento mostrava, porque ele a troca depois.
- Os itens medidos são a base de todo valor, e várias taxas juntas os devolvem: escondidos eles,
  nenhum número da medição aparece, só o aviso que diz por quê. O custo é perder a medição inteira na
  tela quando poucos itens ficaram fora da conta e o andamento já tinha sido aberto.
- A campanha são quatro telas: a situação (`/campanha`), a declaração (`/campanha/nova`), a
  conferência do que congela (`/campanha/conferir`) e o encerramento (`/campanha/encerrar`), que diz
  quantos itens faltam e quantas divergências estão abertas, que ainda se arbitram depois dele.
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
- O parecer é a condição de entrada da exportação: a X1, em
  [020](020-telas-exportacao-e-comparacao.md), mostra o parecer vigente.
- O sorteio guarda a semente para que a atribuição seja recalculável (requisito 016).
- Acessibilidade de tabelas e medidas: #591.
