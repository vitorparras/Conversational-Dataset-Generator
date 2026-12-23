# 018 — Telas de anotação e arbitragem

> Descrição. 2026-11-04.
> Estado no código: a N1 lista o que cada pessoa tem a anotar (#619); a N2 lê o item (#126) e grava
> a anotação pelo formulário (#127, #1388), com o rascunho do que ainda não foi gravado (#128), para
> o item ou o material inteiro, com o escopo da leitura (#129) e os trechos de apoio (#130),
> relata dado pessoal (#131) e consulta o glossário (#132) e os critérios (#133); a B1 lista as
> divergências que esperam (#620) e a B2 decide uma, às cegas (#150). As rotas estão em
> `core/src/Core.Host/Endpoints/`.

Anotação e arbitragem, onde uma pessoa passa horas. A tecnologia e o atalho de teclado são da
[0010](../decisoes/0010-tecnologia-da-interface.md); os padrões comuns, da
[0051](../decisoes/0051-navegacao-gestao-e-relatorio.md).

| ID | Tela | Função | Mostra | Faz | Fase | Issue |
|---|---|---|---|---|---|---|
| N1 | Lista de trabalho | Anotação | Itens atribuídos a quem entrou, na ordem sorteada, com forma e situação; rascunhos marcados | Filtra; abre o item | 7 | #619 (dado em #135) |
| N2 | Anotar | Anotação | Texto pseudonimizado, categorias, principal, dimensões, apoio, rascunho, glossário, critérios | Grava a anotação; relata dado pessoal | 7 | #126–#133 |
| B1 | Fila de arbitragem | Arbitragem | Divergências abertas do domínio, em que diferem e há quanto tempo; as não decidíveis, por motivo | Abre | 8 | #620 (regra #149) |
| B2 | Arbitrar | Arbitragem | O texto e as duas leituras lado a lado, com o apoio de cada uma, sem saber de quem | Escolhe uma, inteira, ou diz que não é decidível, com o motivo; as duas ficam | 8 | #150 |

## A tela de anotação, por issue

- #126 ler o item, com busca e ordenação; #127 várias categorias e a principal pelo teclado.
- #128 rascunho preservado; #129 material inteiro e escopo da leitura.
- #130 marcação de apoio; #131 relato de dado pessoal; #132 glossário; #133 decisões de critério.

## A lista de trabalho, N1 (#619)

- `/lista`, só da Anotação do domínio de trabalho; outra função recebe o endereço que não existe.
  Sem domínio concedido, a lista vem vazia e diz por quê.
- Só os itens atribuídos a quem entrou e ainda não gravados por essa pessoa, na ordem sorteada para
  ela, sem data, 50 por página, cortados no servidor. O filtro (todos, a fazer, rascunho) e a página
  ficam no endereço.
- O item gravado sai da lista na hora. O que foi sorteado para voltar reaparece depois do intervalo
  da campanha, igual a um item novo, e sai de vez com a segunda gravação.
- O item com rascunho dentro do prazo diz "Rascunho" e continua contado entre os itens a fazer. No
  acervo, ele segue sem anotação.
- O rascunho do material inteiro marca só o item em que foi guardado, porque abri-lo retoma esse
  rascunho. A anotação do material inteiro não tira nenhum item da lista, nem conta no acervo. O
  item já gravado continua na lista enquanto esse rascunho estiver no prazo.
- Nada na página fala de outra pessoa: nem nome, nem quantas decisões o item tem, nem se ele foi
  reapresentado. O item que outra pessoa já decidiu dá a mesma página, byte a byte
  (`ItemDecidedByTheOtherLooksTheSameAsAnItemOnlyMine`), e o que voltou dá as de um item nunca visto
  (`ItemThatCameBackLooksLikeANewOne`).
- O início diz à Anotação quantos itens ela tem a fazer e leva à lista.

## A leitura do item na N2 (#126)

- `/anotar/itens/{id}`, só da Anotação do domínio de trabalho; outra função, item não atribuído a
  quem abre e item fora do acervo aceito do domínio recebem o endereço que não existe. A conversa
  abre inteira a quem tem ao menos um item dela; os itens de outra pessoa são só leitura, e cada um
  traz essa marca, sem dizer de quem é. A exceção é o relato de dado pessoal, que alcança também
  esses itens.
- O item que a pessoa já gravou também recebe o endereço que não existe, na tela, nos critérios, no
  glossário, no rascunho e na rota JSON, que responde 404 também à correção dele. Assim, a decisão
  anterior não volta a ela por nenhum caminho, volte o item ou não. Só o envio de uma aba que ainda
  estava aberta leva à lista, que diz que o item já estava gravado e não diz qual foi a decisão.
- A exceção é o item com rascunho vivo do material inteiro. Ele reabre só para gravar o material
  inteiro: o "Alvo" não oferece a mensagem ou a seção, e a tela não diz o que foi gravado. Sem esse
  rascunho, o material inteiro se marca por outro item aberto da conversa ou do documento; depois do
  último, não se marca mais pela tela.
- A tela tem três peças: a página, a região do texto (`texto`) e o formulário ao lado, fora da
  região. O endereço mostra o contorno do bloco e não abre texto. Bloco, busca, ordem e autoria vão
  por POST, como no acervo, e a região é trocada. O POST reenviado responde 409 e não lê nada.
- O título é "Anotar" para todo item; o número dele vem na linha de situação. No texto, o item a
  anotar tem fundo próprio, além da marca "Alvo". No celular, os botões ficam em duas linhas ao pé
  da janela.
- O botão "Critérios", tecla "C", troca a região pelas decisões de critério em vigor agora
  (`/anotar/itens/{id}/criterios`), sem abrir texto nem recriar o formulário. "Mostrar substituídas"
  traz as demais, e "Voltar ao texto" devolve o contorno do bloco.
- O botão "Glossário", tecla "G", faz o mesmo com os verbetes (`/anotar/itens/{id}/glossario`). A
  busca no glossário vai por POST, e o termo não entra no endereço.
- Na mesma região, "Escolher a palavra" abre as palavras dos itens da pessoa no bloco, agrupadas
  por item, e só a leitura desses itens é registrada; consultar os verbetes segue sem abrir
  texto. A escolha envia o número do item e o da palavra, nunca o texto: o servidor recorta de novo
  e guarda a dúvida para a Curadoria. Se o texto mudou, nada é registrado e a lista volta
  atualizada; quem deixou de ser da Anotação do domínio até o envio recebe a recusa, e nada é
  registrado. Quem perde o item enquanto a lista abre recebe o endereço que não existe.
- O material vem em blocos de 4 itens, com "Bloco 2 de 5" no título da região. A estrutura sai da
  ingestão: posição, resposta, momento e o marcador do autor da mensagem ou do comentário, nunca o
  nome ([dado pessoal](../privacidade/001-dado-pessoal.md)). Item ingerido antes diz que a estrutura
  não foi declarada e segue a ordem de entrada.
- O texto é cifrado ([0030](../decisoes/0030-qual-texto-fica-em-claro.md)). Cada item aberto, pelo
  bloco ou pela busca, é uma leitura registrada, e o bloco abre tudo ou nada. Só o botão da busca
  abre mais que um bloco; o bloco postado com o termo abre só o bloco e marca os achados dele.
- Cada busca abre até 200 textos. O material que cabe nisso é aberto inteiro. Acima disso, a busca
  abre os blocos que couberem a partir do bloco aberto, e a tela diz em quais procurou e oferece
  seguir dali ou, no fim do material, voltar ao começo. Trocada a ordem ou a autoria junto com a
  busca, ela parte do primeiro bloco que tem um item do bloco que estava aberto; se o autor
  escolhido não tem item nele, do bloco do item anotado. Com filtro de autoria, valem só os itens do
  autor, e item esvaziado não conta.

## O formulário da N2 (#127)

- Cada categoria da taxonomia é uma caixa, com a definição e a tecla dela à vista. A tecla marca na
  hora e não dispara em campo de texto
  ([0010](../decisoes/0010-tecnologia-da-interface.md)).
- A principal é um grupo de botões de rádio, com "Empate entre as marcadas" por último. A tecla do
  empate é "E", que nenhuma categoria da taxonomia pode usar.
- As dimensões ficam numa área separada, com um grupo por eixo declarado. Domínio sem eixo não
  mostra a área. Eixo, valor e motivo aparecem pelo rótulo do arquivo da taxonomia, e a gravação usa
  o identificador.
- "Não foi possível decidir" é uma caixa no alto do formulário (#1388). Marcada, ela mostra a lista
  de motivos da taxonomia no lugar de categorias, principal e dimensões, e só o motivo é gravado. O
  que já estava marcado reaparece se a caixa for desmarcada. A tecla de um controle escondido não
  faz nada.
- A sugestão é uma marca ao lado da categoria e nunca vem marcada.
- Envio incompleto devolve o mesmo formulário com o que foi marcado, o erro no grupo a que ele se
  refere e o foco nesse grupo. Quem decide o que falta é o núcleo, o mesmo da rota JSON.
- A página que volta de uma recusa traz o contorno do bloco, sem texto aberto, e o que foi marcado.
  Ela responde 400 quando falta ou não cabe algo, 503 quando o banco não gravou e 409 quando outra
  aba já gravou. "Abrir o bloco" mostra o texto de novo, e essa leitura é registrada.
- A página leva só um número de abertura. A ficha do formulário fica no servidor, e a abertura vale
  por oito horas, só para a pessoa e o item que a abriram. Vencida, o envio não grava nada, e a tela
  diz isso e abre um formulário novo. Reenviar a mesma página não grava a segunda anotação. Duas
  aberturas do mesmo material inteiro, enviadas ao mesmo tempo, gravam duas, e o banco marca a
  segunda como não independente.
- Gravada a anotação, a pessoa vai para a lista, que diz "Anotação gravada". O reenvio da mesma
  página leva à lista com o aviso de que ela já estava gravada. Nenhum dos dois diz qual item foi.
  O endereço leva o número da abertura, e o aviso só sai se dela a pessoa gravou mesmo: endereço
  digitado, vencido ou de outra pessoa não diz nada.
- Com a mesma página em duas abas e marcas diferentes, grava a que chega primeiro. Gravada a
  mensagem ou a seção, a outra aba só fica sabendo que já estava gravada. Gravado o material
  inteiro, ela recebe um aviso, a lista do que foi gravado e as próprias marcas, e só grava se a
  pessoa enviar de novo. Dos trechos de apoio voltam os do bloco que ela mostra; os outros saem com
  o rascunho da gravação.
- Aberto o item em duas abas, cada uma com a sua abertura, grava a que chega primeiro, e a outra
  leva à lista com o mesmo aviso, enquanto valer a abertura que gravou. O item que a pessoa não
  gravou segue como endereço que não existe.
- A N2 lê e grava na mesma tela, exceção declarada à regra de um propósito por tela
  ([0058](../decisoes/0058-padrao-de-usabilidade-e-visual.md)): quem anota precisa do texto
  à vista enquanto marca.

## O rascunho da N2 (#128)

- A cada mudança, a página envia o formulário em segundo plano para `/anotar/itens/{id}/rascunho`,
  por PUT, sem esperar resposta ([0086](../decisoes/0086-cookie-do-ultimo-envio-do-rascunho.md)). O
  servidor guarda um rascunho por pessoa, item e nível, a mensagem ou o material inteiro
  ([0087](../decisoes/0087-rascunho-por-nivel.md)): só identificadores da taxonomia, a opção de não
  decidir e a posição dos trechos de apoio, nunca texto do material. O formulário recusado também
  fica como rascunho.
- Aberto o item de novo, o marcado volta, com "Rascunho, não gravado" junto ao título e o aviso com
  o momento da última mudança. Volta só o que a taxonomia em vigor ainda tem.
- Só quem marcou alcança o rascunho. Ele não entra em progresso, estado do item, cópia nem
  exportação, e some quando a anotação é gravada.
- O prazo é `Annotation:DraftLifetime` ([060](../operacao/060-configuracao-do-nucleo.md)). Vencido, o
  rascunho não volta mais e é apagado. O de item que saiu da fila da pessoa também não volta, nem se
  o item for atribuído a ela de novo.
- Quando o servidor não guarda um envio, a próxima página do mesmo formulário avisa: a troca de
  bloco ou a gravação recusada. As marcas continuam, e a mudança seguinte manda tudo de novo.
- O rascunho de um item esvaziado é apagado na transação que o esvazia. O envio que cruza com
  uma gravação do mesmo alvo não deixa rascunho; o que chega depois dela é trabalho novo.
- Os envios do mesmo item são guardados um de cada vez, na ordem em que chegam, também o do
  formulário recusado, que guarda também o apoio que outra aba marcou enquanto ele esperava a vez. O
  envio cujo corpo para de chegar é interrompido pelo servidor antes de tomar a vez.
- Cada carregamento da página tem um nome próprio e conta os seus envios do rascunho. O que chega
  depois de um mais novo do mesmo carregamento não muda o marcado: só acrescenta o apoio dos itens
  que esse carregamento não mostrou depois dele.
- O envio de uma página se junta ao que outra página do mesmo item marcou: muda só o que ela mudou
  desde o que mostrou. Com a abertura já esquecida pelo servidor, ele só acrescenta, sem desmarcar.
  Depois de uma gravação, a página que ficou aberta leva ao rascunho novo tudo o que ela marca.
- A gravação encerra só o rascunho do nível gravado, e o envio atrasado de antes dela não o traz de
  volta. O rascunho do outro nível fica como está, e o atrasado dele se soma a ele. Gravada a
  mensagem ou a seção, só o do material inteiro ainda recebe envios, e só se já existia.
- O formulário abre com o rascunho salvo por último. Se o do outro nível também tem marcas, um aviso
  diz isso e um link abre o item nele ([0091](../decisoes/0091-aviso-das-marcas-no-outro-nivel.md)),
  também no formulário que volta de uma recusa.
  No item já gravado, que só recebe o material inteiro, as marcas da mensagem não são avisadas.
- O rascunho do material inteiro começado antes de vencer o intervalo segura a volta do item até ser
  gravado ou vencer, mesmo se for mudado: ao reabrir com ele, a pessoa saberia que já passou ali.
- Trocar de nível na página deixa guardado o rascunho do nível anterior e segue com o que está
  marcado nela, também o apoio dos blocos que ela não mostra.
- Se chegaram marcas que a página não mostrou, a gravação não grava na primeira vez: o formulário
  volta com as marcas das duas páginas e o aviso, e o segundo envio grava. Só contam as marcas do
  nível gravado.
- A página recarregada logo depois de uma marca espera por até 2 segundos o último envio da
  anterior, que um cookie da pessoa e do item nomeia sem levar marca. O nome do cookie é um resumo
  sob um segredo que o servidor sorteia ao iniciar, que não mostra a pessoa nem o item a quem usa o
  mesmo navegador. Se o envio não chega, ela abre com o aviso "As últimas marcas ainda não
  chegaram; recarregue."
- A gravação não espera os envios do rascunho que estão à frente dela.

## O material inteiro e o escopo na N2 (#129)

- Na conversa, e no documento com mais de uma parte, o formulário começa por "Alvo": a mensagem ou a
  seção aberta, que vem marcada, ou o material inteiro. A escolha não pede bloco. Comentário e
  sequência rotulada não têm essa escolha, e a gravação deles no nível do material é recusada.
- O escopo é um texto logo acima da região, nunca um campo: o bloco do item, se o contexto vizinho
  foi consultado e quantos itens foram lidos. Ele acompanha cada bloco ou busca que a pessoa abre.
- Os itens lidos são os que o servidor abriu nesta abertura do formulário. Trocar de bloco ou buscar
  conserva a conta, também depois do Voltar e do Avançar do navegador; abrir o endereço de novo
  começa outra, do zero.
- Cada nível tem o seu rascunho.

## A marcação de apoio na N2 (#130)

- Com o bloco aberto, cada item mostra uma caixa para o item inteiro e uma por frase; o de uma frase
  só tem uma caixa. Comentário e documento de uma parte só oferecem o item a anotar; sequência
  rotulada não oferece nenhuma.
- O trecho marcado aparece pela caixa, por um sublinhado e, na lista, por escrito: nunca só pela
  cor.
- A lista "Apoio", no formulário, mostra o que o servidor guardou no rascunho, de todos os blocos.
  Ela não muda sozinha: "Atualizar a lista" busca o que foi guardado, sem recarregar a página.
- A ordem é a da gravação: trocar de bloco, abrir os critérios e atualizar a lista só acontecem
  depois que o envio do rascunho termina; de dois pedidos seguidos, vale o último. Se o envio
  falha, a região fica como está, com as marcas e o aviso "Sem conexão", e a pessoa tenta de novo.
  Envio sem resposta em 10 segundos é interrompido: a região troca, e ele vai na próxima mudança.
- Uma anotação aceita até 200 trechos. Acima disso, a gravação é recusada por escrito.
- "Tirar" retira o trecho, conserva o resto do marcado e recarrega a página, com o foco na lista e o
  bloco fechado. A tecla Enter no formulário continua gravando.
- Trecho cujo texto mudou desde a marcação fica na lista como "Não resolve", e a gravação é recusada
  até ele sair dali ou ser marcado de novo. Também é recusado o apoio de outro item quando o alvo é
  só o item. Nos dois casos o que foi marcado volta na página.

## O relato de dado pessoal na N2 (#131)

- "Relatar dado pessoal" troca a região do texto pelas frases de todos os itens do bloco aberto, os
  da pessoa e os de outra, cada uma com uma caixa, e por um motivo da lista fechada, sem campo
  livre. O formulário da anotação fica como está.
- A tela e a resposta não dizem de quem é o item, nem se ele é dupla. O item de outra pessoa
  continua sem poder ser marcado, e a dúvida de termo continua só nos itens da pessoa.
- Cada frase marcada vira um relato aberto na fila da Curadoria, a U2
  ([017](017-telas-reversao-esvaziamento-e-relatos.md)); o item não muda. Reenviar o mesmo não cria
  outro.
- Montar as frases lê o bloco, e a leitura de cada item mostrado é registrada. Envio incompleto
  devolve as marcas e o erro no grupo que falta. Item de conversa em que a pessoa não tem nenhum
  item responde como endereço que não existe; quem deixou de ser da Anotação do domínio até o envio
  recebe a recusa, e nada é relatado.
- Com o item a anotar esvaziado, o relato continua para os outros itens do bloco.

## A fila e a decisão, B1 e B2 (#620, #150)

- `/arbitragem`, só da Arbitragem do domínio de trabalho, a mais antiga primeiro, com o total e a
  idade; com mais de uma campanha, também por campanha. O banco devolve uma página de 50 por vez, e
  o total é o de todas. O item que a própria pessoa anotou não aparece, e o endereço dele responde
  como o que não existe. Sem domínio concedido, a lista vem vazia e diz por quê. Encerrar a campanha
  não tira nada da fila.
- `/arbitragem/{id}` mostra "Leitura 1" e "Leitura 2" na ordem que a semente da campanha sorteia, a
  mesma a cada visita. Nem a tela nem o HTML dizem quem fez cada uma, quando, com que código ou em
  que ordem.
- O cego é do banco: quem arbitra não alcança anotação alheia, e uma função devolve as duas leituras
  sem autoria, hora nem número.
- O texto abre em blocos, por botão, e cada texto aberto é uma leitura registrada antes de aparecer.
  Com o bloco aberto, as palavras do apoio ficam destacadas no texto e escritas na leitura que
  sustentam. O apoio que é o item inteiro não destaca palavra. O trecho que não aponta mais para o
  texto diz que não aponta. O item em decisão tem fundo próprio, além da marca.
- A decisão é uma das leituras, inteira, ou "Não decidível", sempre com motivo de lista fechada; os
  de não decidir são os da versão da taxonomia da campanha, mais "Nenhuma das duas serve". O que
  falta volta escrito no campo, com o resto preenchido e o bloco fechado: abrir de novo é outra
  leitura registrada.
- O não decidível fica fora do dataset, contado com o motivo na própria fila; nada dele é apagado.
- Gravada a decisão, a fila diz "Decisão gravada" só a quem a gravou, por oito horas no máximo:
  endereço digitado ou de outra pessoa não diz nada.
- Vale a primeira decisão: a segunda recebe o aviso e nada muda. Quem só abre o endereço de uma já
  decidida lê que ela já foi decidida, sem as leituras. O item esvaziado sai da fila, e o
  banco recusa decidir sobre ele.
- Resolver não apaga as leituras originais (requisito 012,
  [0017](../decisoes/0017-dupla-anotacao-e-arbitragem.md)).

## Observações

- O atalho por categoria é a razão da camada de cliente, que não tem regra de decisão; a lista do
  que ela faz está na [0086](../decisoes/0086-cookie-do-ultimo-envio-do-rascunho.md). É o que o teste de
  navegador (#590) protege.
- A troca de região nunca recria o formulário em andamento, para consultar o manual sem perder o
  que não foi submetido (requisito 033).
- Na reanotação cega o item parece normal: nenhuma marca que o identifica chega à página.
- A acessibilidade da anotação segue o mesmo nível das outras telas (#591).
