# 016 — Telas de ingestão e do acervo

> Descrição. 2026-11-04.
> Estado no código: I1 a I4 e K1 a K3 estão em `core/src/Core.Host/Screens/`. As rotas estão em
> `core/src/Core.Host/Endpoints/`.

Função de curadoria do acervo: entra material, acompanha o lote, revisa por amostra e lê o acervo
na versão que a função alcança ([006](../privacidade/006-acesso.md)).

| ID | Tela | Função | Mostra | Faz | Fase | Issue |
|---|---|---|---|---|---|---|
| I1 | Submeter material | Curadoria | Domínio, origem declarada e condição, limite de tamanho; porta bloqueada sem ensaio de recuperação | Envia o arquivo, validado antes de gravar | 3 | #607 (regra #75, #85, #584) |
| I2 | Lotes | Curadoria | Estado (em curso, gravando, envio interrompido, aceito, rejeitado), motivo, quem submeteu, tamanho; o rejeitado continua listado | Abre o lote | 3 | #608 (regra #74) |
| I3 | Lote | Curadoria | Itens, procedência, reenvio, perda declarada, conteúdo replicado, trechos por destino (contagem) | Acompanha | 3 | #609 (regra #76–#82, #84) |
| I4 | Revisão por amostra | Curadoria | A amostra sorteada, sem escolha de quem revisa, no texto pseudonimizado; o item sem ele ou retido aparece como tal | Registra achado; aprova ou reprova o lote; rejeita o de envio interrompido | 3 | #610 (regra #83) |
| K1 | Acervo do domínio | Curadoria | Itens com lote, condição, forma, entrada e estado da anotação, sem texto; total de itens e de lotes; filtro por condição, anotação, forma, lote, origem e quem enviou; vazio sem concessão | Filtra; abrir o item é a K2 | 6 | #611 (regra #111) |
| K2 | Item | Curadoria | Lote, condição, forma, entrada, estado da anotação e origem, sem texto; o texto pseudonimizado só a pedido; esvaziado com data e motivo | Lê e registra o acesso | 6 | #612 (regra #117) |
| K3 | Taxonomia, glossário, critérios | Anotação, arbitragem, curadoria, avaliação | Categorias, dimensões, glossário, decisões de critério com vigência | Só leitura | 7 | #613 |

## Observações

- A revisão por amostra é do lote inteiro: aprovar ou reprovar vale para o lote, não para o item
  (requisito 035). A tela é a #610.
- O envio termina quando a cadeia registra o fim dele. Antes disso o banco não deixa sortear a
  amostra nem aceitar o lote. A I2, a I3 e a I4 dizem "Gravando" se o envio está em curso no próprio
  serviço, e "Envio interrompido" se não está, como depois de uma queda. No interrompido, a I4 troca
  o sorteio por "Rejeitar o lote interrompido", no nome de quem rejeita, e o arquivo é enviado de
  novo. Vale também para o lote que já estava aberto, mesmo com a amostra sorteada. O lote sem envio
  registrado segue como antes.
- A K2 registra cada leitura do texto na cadeia com a referência da concessão vigente, que guarda a
  finalidade ([006](../privacidade/006-acesso.md)); o registro não leva conteúdo (requisito 021). A
  versão que ela mostra está na mesma 006. A leitura acontece no envio do botão "Abrir o texto";
  abrir o endereço da página não lê nem registra texto. Dois envios do botão ao mesmo tempo gravam
  uma leitura só: a contagem é refeita sob uma trava da pessoa e do item, que não faz outra pessoa
  esperar.
- A edição de taxonomia continua em arquivo versionado; a K3 só lê (decisão
  [0004](../decisoes/0004-taxonomia-configuravel.md)). A decisão de critério é registrada pela
  Curadoria em `/criterios`, e a K3 a mostra na seção Critérios. O verbete, em `/glossario`, e a K3
  o mostra na seção Glossário, com busca por qualquer texto dele; a busca vai por POST, porque o
  termo pode sair do material. `/glossario` não está no menu: a Curadoria chega por um link nessa
  seção, que as outras funções não veem.
- Sob o formulário, `/glossario` lista as dúvidas abertas do domínio, com termo, item e data. A
  mesma palavra aparece uma vez, sem diferenciar maiúsculas, com o número de registros. Cada dúvida
  abre o formulário já com o termo, e o endereço leva só o número dela. O verbete gravado assim
  encerra os registros daquela palavra, e os dois valem juntos ou nenhum vale; nada se encerra
  sozinho. Se a dúvida deixou de estar aberta até o envio, nada é gravado: a tela avisa e mantém o
  digitado, e enviar de novo grava o verbete sem ela. A lista não abre texto de item. Gravado o
  verbete, o aviso leva à K3, e o formulário volta vazio, com as dúvidas que restam abaixo.
- Antes de gravar o verbete ou a decisão de critério, o sistema procura dado pessoal no texto, com o
  reconhecimento do material que entra. Se acha, nada é gravado: cada campo diz o tipo, como "parece
  ter nome de pessoa", e o digitado volta. A Curadoria reescreve ou marca que conferiu e que não é
  dado pessoal; a confirmação vale só para o texto mostrado e vai para a cadeia sem ele. Com o
  serviço de reconhecimento parado, nada é gravado.
- O mesmo verbete novo, ou a mesma decisão nova, enviado mais de uma vez pela mesma pessoa grava uma
  linha só enquanto ela está em vigor, mesmo em envios simultâneos; a tela responde como gravado. No
  verbete que responde a uma dúvida, o segundo envio é recusado, porque o primeiro já a encerrou.
  Enquanto o verbete espera a conferência ou vale, o reenvio não abre outra.
- O verbete grava na hora e só vale depois de conferido. Em segundo plano, um por vez em cada
  domínio, o sistema procura o exemplo inteiro no texto original e no pseudonimizado dos itens do
  domínio, inclusive os de lote em revisão, sem diferenciar maiúsculas, espaços nem o acento escrito
  à parte da letra, e registra cada leitura como sua. Trecho alterado ou cortado não é encontrado.
- Na K3, a Curadoria vê "Em conferência", com quantos itens já foram, "Valendo" ou "Recusado". O
  exemplo encontrado recusa o verbete sem dizer em que item, e a cadeia guarda quem o escreveu, em
  que domínio e quando, sem o exemplo nem o item. Item que não abre também recusa, e a tela diz só
  quantos foram. "Trocar o exemplo" abre o formulário com os outros textos do verbete recusado.
- As outras funções só veem o verbete que vale. Na troca de um verbete, o anterior vale até o novo
  ser conferido, e continua valendo se o novo for recusado. A dúvida respondida por um verbete
  recusado volta a ficar aberta.
- O andamento fica no banco: se o sistema parar, a conferência segue de onde estava. O item que
  chega durante ela também é conferido. Verbete cujo exemplo não abre por defeito segura os
  seguintes do domínio, e o sistema tenta de novo a cada cinco segundos. O log diz o domínio e o
  tipo da falha, e a K3 diz à Curadoria que a conferência está parada. Com a perda da chave
  declarada, ele é recusado e a fila segue.
- O material que entra depois é comparado com os exemplos já escritos, do glossário e da taxonomia
  em vigor. O que aparece nele some da K3 e da N2, e só a Curadoria lê, no lugar, "Exemplo retirado:
  aparece no material." O material entra do mesmo jeito, salvo se um exemplo do glossário não
  abrir para a comparação: aí ele é recusado inteiro. O exemplo não volta, nem se o lote for
  rejeitado: a Curadoria grava o verbete de novo com outro, ou sobe versão nova da taxonomia. Se o
  sistema cair depois de gravar os itens e antes da comparação, o lote aparece com o envio
  interrompido e o exemplo continua à mostra.
- A versão da taxonomia que volta a valer depois de outra é conferida na partida, contra o material
  que entrou enquanto ela estava fora, como diz a [064](../operacao/064-arquivo-da-taxonomia.md).
  Essa partida leva cerca de 15 ms por item do domínio, e as seguintes não repetem a conferência. É
  medida mais antiga que a do verbete, abaixo; a 064 explica a diferença.
- O tempo aceitável para gravar um verbete, ou para enviar 500 conversas, é de 10 segundos. Os dois
  cabem nele, medidos em build de publicação. O envio, gravado em grupos de 25 itens, leva de 5,6 a
  6,9 s com o glossário vazio e de 6,3 a 7,3 s com 500 verbetes, com a comparação dos exemplos já
  incluída, que leva até 0,98 s com 500 verbetes. O verbete grava em até 0,04 s, com 1 mil ou com
  30 mil itens no domínio, e a conferência em segundo plano leva cerca de 6 segundos com 1 mil e de
  3 minutos com 30 mil.
- Cada verbete conferido deixa dois registros por item na cadeia: 60 mil com 30 mil itens.
- O envio foi medido em domínio com até 2 mil itens já guardados. A medida não cobre a rede, a tela,
  o serviço de linguagem nem várias pessoas ao mesmo tempo. O programa está em
  `core/tests/Core.Host.Tests/GlossaryAndSubmissionMeasurementTests.cs`, com o comando no alto, e
  roda à mão, fora da CI.
- Quem abre bloco, anota ou envia lote durante a busca espera o registro em curso terminar, e o
  sistema faz até dez tentativas, com uma espera curta e sorteada entre elas. Se ainda assim
  colidir, a tela pede para repetir, e nada se perde.
- A K1 filtra pelo que o acervo já guarda. A origem filtra pelo que o envio do lote disse, origem
  declarada ou desconhecida, e por quem enviou; o texto da origem é selado e o filtro não o abre.
- A coluna e o filtro de anotação da K1 (#1319) dizem até onde o item chegou: sem anotação, aguarda
  outra decisão, fechado, em divergência, resolvido ou não decidível. A regra é uma só para os dois
  e para a página do item (K2), e nenhuma delas diz quem anotou, quantas pessoas nem o quê.
- Em divergência, resolvido e não decidível valem pela última campanha em que o item entrou. Não
  decidível é o que a arbitragem declarou assim, o que ela resolveu por uma leitura que não decidiu
  ([0123](../decisoes/0123-leitura-sem-decisao-escolhida-conta-igual-no-parecer.md)), ou o que ninguém que
  leu conseguiu decidir.
- O item esvaziado não entra nos filtros em divergência, resolvido e não decidível: a linha dele
  segue sem anotação, aguarda outra decisão ou fechado, e a página dele não mostra a situação. É a
  mesma regra da fila da arbitragem e do andamento da campanha.
- Glossário e critérios já aparecem dentro da anotação (#132, #133); a K3 é a leitura avulsa.
- A I1 diz, antes de aceitar o arquivo, se a porta está bloqueada por falta de ensaio.
- Acessibilidade das listas e dos formulários: #591.
