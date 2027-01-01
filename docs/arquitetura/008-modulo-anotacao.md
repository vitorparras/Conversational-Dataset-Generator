# 008 — Módulo de anotação

> Descrição. 2026-10-04.
> Estado no código: `core/src/Core.Annotation` carrega a taxonomia de cada domínio na partida,
> compara a versão nova com a última gravada e julga a anotação de um item, de um trecho ou de uma
> conversa antes de gravá-la, com a procedência derivada do que o formulário serviu; a tabela
> `content.annotation` guarda a anotação com o evento na cadeia, a `content.annotation_support`, os
> trechos que a apoiam, a `content.span_reading`, a leitura concluída de um item anotado por trecho,
> a `content.annotation_stale`, a de trecho cujo texto mudou, a `content.assignment`, quem anota
> cada item, a `content.campaign`, a campanha declarada, com as pessoas e os itens dela, a
> `content.annotation_draft`, o marcado e ainda não gravado, a `content.criterion_decision`, as
> decisões de critério, a `content.glossary_doubt`, as dúvidas de termo de quem anota, e a
> `content.glossary_entry`, os verbetes do glossário, as decisões e os verbetes com data, autor e o
> que cada registro substitui. A `content.personal_data_report` guarda os relatos de dado pessoal e
> a decisão de cada um; a `content.divergence`, as leituras que diferem, e a `content.resolution`, o
> que se decidiu delas.
> Da sugestão só existe o mecanismo de exercício, e a seleção de um trecho a anotar, na tela, ainda
> não existe. Ver a [anotação](../roadmap/007-anotacao.md).

A anotação é onde o trabalho humano acontece. O que o software faz aqui é tirar do caminho tudo o
que não é decidir, e registrar com exatidão o que foi decidido — inclusive como foi decidido.

Garante que toda anotação tem autoria, momento, a versão da taxonomia sob a qual foi feita e a
origem do rótulo, e que nenhum rótulo fora da taxonomia carregada é aceito
([0004](../decisoes/0004-taxonomia-configuravel.md)). A validação na escrita existe porque erro de
digitação que vira categoria nova em silêncio faz a medida de concordância mentir.

Consome o material pseudonimizado e a taxonomia do domínio. Produz anotações: pessoa, alvo,
categoria, versão da taxonomia, origem, momento. O texto só muda nesta etapa quando a Curadoria
confirma um relato ([017](017-telas-reversao-esvaziamento-e-relatos.md)), e anotação gravada não é
reescrita ([0016](../decisoes/0016-mudanca-de-taxonomia-com-anotacao-existente.md)).

O núcleo grava as categorias na ordem da versão. No empate, a principal é a primeira nessa ordem
([0031](../decisoes/0031-desempate-da-principal.md)), gravada como valor e marcada como derivada,
de modo que reordenar a taxonomia depois não a muda
([0083](../decisoes/0083-principal-derivada-gravada-como-valor.md)). Quem não consegue decidir
grava só o motivo, da lista fechada da versão. Corrigir é gravar outra anotação que aponta a
anterior, e a nova não conta como leitura independente. O banco recusa, por gatilho, o rótulo fora
da versão, a alteração e a remoção, e a gravação sem o seu evento na cadeia.

Fala com a validação, que mede o que foi produzido aqui, com o controle de acesso, que decide quem
alcança qual domínio, e com a custódia.

## A campanha que cobre a anotação

Só se grava anotação com uma campanha aberta no domínio, por pessoa e em item dela, e a anotação
aponta a campanha. Sem campanha aberta, a tela e a rota JSON recusam, e a lista de trabalho diz por
quê. O que foi anotado antes de existir campanha fica como ensaio, sem campanha.

A Curadoria declara tudo antes e confere numa tela o que congela: a forma do material, quem anota, o
que se lê em dupla, a reapresentação, o que conta como divergência, a sugestão, o critério de parada
e o piso, que só informa. Entram os itens aceitos, com texto e da forma escolhida no momento da
abertura, e vale a versão da taxonomia em vigor. Ponto que falta é recusado pelo nome. Se entre a
conferência e a abertura muda a versão da taxonomia, algum dos itens ou quem anota, nada abre: a
tela diz o que mudou e devolve o declarado. O envio sem o que a conferência mostrou também não abre:
volta à conferência. Declarar quem anota é afirmar que a pessoa foi treinada e qualificada.

Cada domínio tem uma campanha aberta por vez. Aberta, ela não muda: o banco recusa por gatilho a
alteração, a remoção e a entrada de pessoa ou item, e a única mudança é encerrar, uma vez. Abrir e
encerrar gravam o seu evento na cadeia. Enquanto ela está aberta, o núcleo não parte com outra
versão da taxonomia do domínio ([0016](../decisoes/0016-mudanca-de-taxonomia-com-anotacao-existente.md)).
A gravação que cruza o encerramento espera por ele e é recusada.

A correção fica na campanha do que ela corrige: o que foi anotado no ensaio, ou numa campanha
encerrada, não se corrige dentro da aberta, e a pessoa marca o item de novo. O item gravado sai do
alcance de quem o gravou, que não o corrige. O formulário guarda a campanha em que foi aberto: se
ela já não é a aberta, nada é gravado e a tela devolve o marcado. Se a nova campanha não deu o item
à pessoa, ela recebe só o que marcou, sem o texto e sem saber de quem o item é. Isso vale enquanto o
servidor guarda a abertura do formulário; depois, o endereço não existe.

O critério de parada avisa, e quem encerra é a Curadoria, que vê antes quantos itens faltam.

## Quem anota cada item

Abrir a campanha atribui os itens dela, na mesma transação, por sorteio: quais itens são dupla e de
quem, quem recebe cada um dos outros e a ordem de cada pessoa. Todo item sai para alguém. Sem item
já lido, a carga difere em no máximo um item. Com itens já lidos, a diferença pode passar disso, e
às vezes passa do mínimo possível: o sorteio não procura a divisão mais igual. Cada pessoa ganha um
código sorteado, que vale só naquela campanha e não deriva dela. A conta é do `Core.Agreement`
(`CampaignDraw`): só usa a semente, os códigos das pessoas e dos itens e quem já leu cada um, e a
semente fica gravada em cada atribuição, para que qualquer pessoa a refaça por fora. Aceitar lote e
conceder função não atribuem nada.

A conta se refaz assim, e as contagens começam do zero a cada conta. O resumo de um item é o
SHA-256, em hexadecimal minúsculo, do texto UTF-8 `<semente>/<uso>/<código do item>`, e toda ordem
de itens é a crescente desses resumos. Na campanha aberta antes de os itens terem código, o número
do item fica no lugar do código, também ao repartir de novo; a tela da atribuição diz qual dos dois
vale ([0100](../decisoes/0100-codigo-sorteado-por-item.md)). No uso `pair`, a dupla são os primeiros
itens que ao menos duas pessoas não leram, até a porcentagem de todos os itens, arredondada para
cima. Cada um, nessa ordem, vai às duas pessoas que não o leram e que somam menos itens recebidos
até ali; no empate, às duas que menos receberam dupla juntas; persistindo, às duas que vêm antes
pela ordem alfabética dos códigos, comparado primeiro o menor código de cada dupla e depois o outro.
Depois saem os outros itens, dos lidos por mais pessoas aos lidos por menos e, entre iguais, na
mesma ordem do uso `pair`: cada um vai a quem não o leu, ou a qualquer pessoa se todas leram, com
menos itens recebidos até ali, contados os de dupla, e no empate à primeira pela ordem dos códigos.
A lista de cada pessoa segue o uso `order/<código>`.

Já leu o item quem tem anotação dele, ou de trecho dele, em qualquer campanha ou no ensaio. A dupla
sai só dos itens que ao menos duas pessoas da campanha não leram, e vai a duas que não leram; os
outros vão uma vez, a quem não leu, se houver. A porcentagem continua sobre todos os itens. Quando
faltam itens para ela, a campanha não abre, e a recusa diz a maior porcentagem possível e as saídas:
baixá-la, incluir pessoa ou acrescentar material. A campanha guarda de quantos itens a dupla pôde
sair.

O mesmo ato sorteia os itens que voltam a cada pessoa para medir se ela concorda consigo: a
porcentagem declarada, sobre tudo o que saiu para ela, tirada só do que ela nunca leu e do que não é
replicado. Voltam os primeiros desses na ordem do uso `return/<código da pessoa>`, com a porcentagem
arredondada para cima. Faltando desses, voltam menos. O item sorteado volta à lista quando passa o
intervalo da campanha, de 1 a 365 dias, desde a primeira gravação dela; não há tarefa agendada, a
lista compara as datas. Com 0% de itens que voltam, os dias podem ficar em branco e são guardados
como 0; escritos, são guardados como foram escritos. A segunda gravação é uma anotação nova, marcada
como não independente: não corrige a primeira nem abre divergência. O item repartido por alguém ter
saído não volta.

A revogação, ou a concessão de outra função, remove as atribuições da pessoa. No vencimento o
domínio se fecha à pessoa na hora, e a rodada diária das concessões remove as atribuições dela,
mesmo quando o aviso de vencimento falha. A renovação as mantém. Remover atribuição nunca remove
anotação. Ninguém atribui nem tira um item avulso, o que desfaria o sorteio, e o banco recusa
atribuir a quem não anota no domínio. Cada ato grava um evento por pessoa, apontando a campanha ou a
concessão, e o banco recusa a linha sem ele; só as que as migrações criaram e encerraram, da regra
antiga de atribuir todo item a todos, não têm. Só valem as atribuições da última campanha do
domínio.

O que a pessoa que saiu não anotou é repartido por outro sorteio, que a Curadoria confirma na
Atribuição, entre quem ainda anota: vai a quem não tem o item nem o leu, para o fim da lista de cada
um. O que ela anotou fica. A semente é o SHA-256 de `<semente da campanha>/redistribution/<n>`, com
`n` igual ao número de sorteios já feitos: sai da campanha, e ninguém escolhe um sorteio pedindo
outro. O item que falta a duas pessoas passa duas vezes pela mesma conta. Sem quem possa receber, a
tela diz quantos ficam sem par, e nada é gravado por eles. Repartir remove também, na mesma
transação e sem esperar a rodada diária, as atribuições de quem não anota mais: quem volta a ter
concessão não encontra o que já saiu para outra pessoa. De duas confirmações ao mesmo tempo, só uma
reparte, e a outra é avisada de que a divisão já foi feita.

A Atribuição mostra as pessoas pelo código. O nome sai um código por vez, a pedido da Curadoria, na
transação que registra a consulta: sem o registro não há nome. Recarregar a página do nome não
consulta de novo. A tela de eventos diz qual código foi consultado, e não de quem ele é.

A lista de cada pessoa traz, na ordem sorteada para ela, o que é dela e ela ainda não anotou; "não
foi possível decidir" também é decisão e tira o item da lista. Item não atribuído responde como
endereço que não existe, na tela e na gravação. A gravação confere a atribuição na mesma transação
em que escreve: se ela for removida enquanto a pessoa envia, nada é gravado. A conversa abre
inteira, para leitura, a quem tem ao menos um item dela, e só o item da pessoa aceita marca; para as
demais pessoas, ela também não existe.

O estado do item sai da contagem e nunca é gravado: não iniciado, sem nenhuma anotação; parcial, com
alguma e com pessoa atribuída que ainda não anotou, e diz quantas faltam; fechado, sem ninguém
faltando. É para a Curadoria e para a medida; quem anota só vê a própria parte, e o banco não lhe
mostra a atribuição de outra pessoa.

O material tem o próprio estado, também contado: as decisões dos itens e as do conjunto saem em
contagens separadas. Com todos os itens fechados e o conjunto sem decisão, o material fica no estado
"conjunto em aberto", que não é concluído e também não é pendência de ninguém, porque decidir o
conjunto não é obrigatório ([requisito 026](../requisitos/026-material-inteiro-anotavel.md)). Esse
estado existe no serviço, ainda sem tela.

## Assistida, e quem determina a origem do rótulo

A anotação é assistida, e assistência acelera e enviesa pelo mesmo mecanismo: diante de uma sugestão
plausível, concordar custa menos que examinar. Por isso o rótulo distingue sugestão aceita sem
alteração, sugestão corrigida e rótulo criado pela pessoa
([requisito 010](../requisitos/010-sugestao-nao-e-anotacao.md)). Sugestão ignorada não grava nada.

Essa origem é derivada no núcleo, confrontando o que foi submetido com a sugestão que o núcleo
serviu — "aceita sem alteração" e "corrigida" não se distinguem olhando o rótulo final. Quem anota
não a declara, e nem poderia: seria a superfície cujo viés a classificação existe para medir
classificando a si mesma.

Ao abrir o formulário de um item ou de uma conversa, o núcleo guarda em memória, sob uma ficha
aleatória que vale oito horas, o que serviu à pessoa naquele alvo: a sugestão do mecanismo em vigor
ou nada, e nada vem marcado. O mecanismo é escolhido por `Suggestion:Kind`
([060](../operacao/060-configuracao-do-nucleo.md)). A gravação traz a ficha. Igual ao sugerido, o
rótulo é aceito; com parte em comum, corrigido; sem nada em comum ou sem sugestão, criado. A versão
do mecanismo fica só no aceito e no corrigido, então trocar o mecanismo não reescreve nada e o que o
anterior sugeriu continua identificável. Ficha desconhecida, vencida, de outra pessoa ou de outro
alvo recusa a gravação: depois de um reinício a ficha some, e gravar o rótulo como criado mentiria.
Cada pessoa tem até 100 fichas e 100 aberturas do formulário: a seguinte faz a mais antiga valer
como vencida.

A mesma ficha com o mesmo conteúdo grava uma anotação só, inclusive em envios ao mesmo tempo, e
todos recebem a resposta do primeiro. Ficha nova ou conteúdo diferente é outra anotação. O campo
`provenance` no envio é aceito em qualquer tipo e nunca lido. Nenhum mecanismo lê anotação
([requisito 011](../requisitos/011-anotacoes-independentes.md)), e o teste de arquitetura
`SuggestionMechanismDoesNotReadAnnotations` confere.

## Independentes até fecharem

Uma fração declarada do material de cada domínio é anotada por duas pessoas; o resto, uma vez
([0017](../decisoes/0017-dupla-anotacao-e-arbitragem.md)). Enquanto as duas anotam, nenhuma alcança
a anotação da outra, por tela ou por qualquer outra via
([requisito 011](../requisitos/011-anotacoes-independentes.md)) — e nenhuma sabe que aquele item
está na fração, porque saber muda o cuidado, e o que se mediria então seria o cuidado.

Não é regra de conduta: se o sistema permite a consulta, ela acontece e não deixa rastro. O item
servido é indistinguível esteja na fração ou fora dela. O limite: numa campanha de duas pessoas,
quem souber que um item é dupla sabe com quem, e o código protege o relatório, não esconde uma
pessoa de quem trabalha com ela. Fechadas as anotações, as duas passam a ser mutuamente visíveis a
quem arbitra.

Ao gravar a segunda, o sistema compara as duas no que a campanha declarou: o conjunto de categorias,
a principal e cada dimensão. Se diferem, a divergência nasce na mesma transação, e o item só fecha
com a resolução. Uma que decide e outra que não decide diferem; duas que não decidem, não, e o item
fica não decidível. A correção de uma anotação não abre nem desfaz divergência.

## O alvo depende da forma

Numa conversa, num comentário ou num documento, o alvo é o item inteiro ou uma de suas partes. Numa
sequência rotulada o alvo é o trecho, e os limites precisam resolver depois para o mesmo texto que
foi anotado, ou falhar de forma visível — nunca para o trecho vizinho
([requisito 009](../requisitos/009-anotacao-de-trecho-estavel.md)). Deslocamento é pior que perda:
os rótulos continuam todos lá, bem formados, apontando para outra coisa.

O material inteiro é um alvo próprio, na conversa e no documento com mais de uma parte, e nunca se
confunde com a mensagem de mesmo número. O material tem a sua rota de ficha; na tela, a ficha aberta
para o item grava também o material dele, e nenhum outro. Só a sequência rotulada aceita trecho, e
só trecho: sem ele a gravação é recusada com o motivo, na tela, na rota JSON e no banco. Nas outras
formas, o trecho é recusado antes de abrir o texto.

Os trechos de um item são gravados juntos, com a leitura concluída dele
([0125](../decisoes/0125-leitura-por-trecho-gravada-inteira.md)). A rota JSON os recebe na lista
`spans`, cada um com limites, categorias, principal e eixos; a lista vazia diz que não há o que
marcar, e `undecided` vale para o item inteiro. Um trecho recusado recusa todos. O item lido sai da
fila: a mesma leitura reenviada com a mesma ficha recebe a resposta da primeira, e qualquer outra é
respondida como item que não existe.

O navegador conta unidades de UTF-16, e o núcleo, pontos de código. A conversão acontece só na
gravação, sobre o texto do item, pela mesma convenção que serve ao reconhecimento
(`ITextBoundaries`), e o banco guarda os limites já em pontos de código, com a unidade declarada.
Limite fora do texto, invertido ou que parte um caractere ao meio é recusado, nunca ajustado.

O formulário do item é aberto antes de o texto ser lido, e a ficha guarda qual liberação do texto
valia ali. Se o texto mudou entre a ficha e a gravação, o trecho é recusado e o formulário precisa
ser aberto de novo. Depois de gravado, qualquer regravação do texto do item, por reexecução ou por
esvaziamento, marca por gatilho as anotações de trecho e a leitura do item como desatualizadas, e a
marca não sai. O item com a leitura desatualizada volta à fila de quem o leu, que decide se o refaz.
Ninguém as reaponta: quem pede o trecho recebe que está desatualizado, sem texto. A regravação do
mesmo texto também marca, porque o banco só vê a cifra; trocar apenas a chave do item não marca.

Conferir os trechos na gravação abre o item uma vez, e essa abertura é uma leitura registrada. A
leitura sem trecho não abre o texto.

## O escopo da leitura

Toda anotação grava em que escopo foi feita
([requisito 025](../requisitos/025-bloco-e-recorte-de-leitura.md)): o bloco do item ou o conjunto, se
algum item fora do bloco foi lido e quantos itens do material foram lidos. O núcleo deriva tudo dos
itens que abriu para a pessoa sob aquela ficha; o escopo enviado pelo cliente é ignorado. Quem grava
sem abrir bloco grava o bloco do item, sem contexto vizinho e com zero itens lidos; no trecho, a
conferência já lê o item. A mesma anotação reenviada com a mesma ficha fica com o escopo do primeiro
envio, ainda que a pessoa tenha lido mais itens depois.

O bloco é gravado pelo primeiro e pelo último item, e não pelo número, para que outro tamanho de
bloco não mude o que já foi gravado. As colunas são obrigatórias desde a migração que as criou, e as
anotações anteriores a ela ficam sem escopo, porque ninguém o registrou.

## O apoio da anotação

Apoio é a parte do texto que sustenta o rótulo ([requisito
024](../requisitos/024-marcacao-de-apoio-na-anotacao.md)): mensagens inteiras ou frases, marcadas
por quem anota. Nada marcado quer dizer que o conjunto sustenta, e isso fica gravado na anotação,
nunca deduzido da falta de trechos. A anotação de trecho, a de quem não decidiu e a da rota JSON
gravam sempre o conjunto; a rota recusa, pelo nome, o campo de apoio. As anotações anteriores à
migração ficam sem essa informação, porque ninguém a registrou.

Quem corta o texto em frases é o servidor (`SupportUnits`), em pontos de código. O navegador
devolve só o item e o número da frase, e o servidor usa os limites do corte que mostrou. A anotação
de um item só aceita trecho dele; a do material inteiro, de qualquer item do material. O banco
recusa, por gatilho, o trecho de fora do alvo, o gravado depois da anotação, a alteração e a
remoção.

Se o texto mudou entre a marcação e a gravação, nada é gravado. Se muda depois, o banco marca o
trecho como desatualizado, e a marca não sai. O trecho segue a visibilidade da anotação a que
pertence.

## O texto que se lê, e o que isso custa

O texto pseudonimizado desta tela é cifrado no banco
([0030](../decisoes/0030-qual-texto-fica-em-claro.md)): buscar, filtrar e ordenar abre os itens, e
cada item aberto é uma leitura registrada. Ter passado pela pseudonimização não garante que esteja
limpo: o que o reconhecimento não marcou segue no texto com aparência de conteúdo comum — ver
[privacidade](../privacidade/). É por isso que esta é a maior superfície de exposição do sistema em
operação normal, e que a leitura aqui é acesso registrado como qualquer outro.
