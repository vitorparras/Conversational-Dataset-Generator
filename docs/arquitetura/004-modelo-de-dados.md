# 004 — O modelo de dados

> Descrição. 2026-12-30.
> Estado no código: o esquema em `core/src/Core.Persistence/Migrations/Sql` guarda o domínio, a
> pessoa e a concessão por domínio, o evento de custódia, o lote, o item com o texto e o mapa de
> reversão, a anotação de um item, de um trecho ou de uma conversa, a divergência e a resolução e a
> medição de uma campanha, e o pedido de exportação, a decisão, a produção e a entrega. Ver o
> [roadmap](../roadmap/README.md).

As entidades do sistema e o que as liga, em nível conceitual — sem tabela nem coluna.

O **domínio** é o eixo de tudo. Material, anotação e métrica pertencem a um domínio, e é por ele que
o banco decide o que uma consulta pode ver ([0006](../decisoes/0006-dominios-coexistem.md)). Não é
atributo descritivo; é a dimensão que sustenta o isolamento.

O **lote de ingestão** é a origem. Registra de onde o material veio, com que resumo criptográfico do
conteúdo original, como foi lido, em que estado está e, se houve acomodação de forma, qual perda foi
aceita. Esse resumo é o que reconhece material submetido duas vezes como repetição em vez de item
novo, e o que sustenta a afirmação de que o item não mudou desde que entrou. Quando a origem
informa o resumo que ela mesma calculou (MD5 ou SHA-1), o lote guarda esse resumo com o algoritmo,
tal como veio: ele não é conferido com o arquivo nem entra na cadeia de custódia, onde o único
resumo é o SHA-256 calculado na entrada. Todo item vem de um lote, e é pelo lote que se chega ao
arquivo original.

O **item** é a unidade de análise: uma conversa, um comentário, um documento ou uma sequência
rotulada ([0005](../decisoes/0005-unidades-de-analise.md)). Numa conversa, o código guarda cada
mensagem como um item e a conversa inteira como o lote que os reúne; anotar a conversa é anotar o
lote. Cada item tem um **código**: dezesseis letras e algarismos sorteados na gravação, únicos no
domínio, que não mudam e não dizem a ordem nem o lote
([0100](../decisoes/0100-codigo-sorteado-por-item.md)).

A **parte** é onde a forma se expressa, e é ela que evita quatro modelos paralelos. Numa conversa,
cada mensagem tem autoria e posição na ordem. Num documento não há autoria por parte, e
a divisão é só de leitura. Numa sequência rotulada é o trecho que a anotação recebe, e seus limites
resolvem sempre para o mesmo texto ou falham à vista — ver [anotação](008-modulo-anotacao.md). O
trecho é o que a pessoa marca sobre o texto que lê: os que o material já traz são conferidos na
entrada e não são guardados, porque contam posições de um texto que a limpeza muda.

O **participante** é quem fala, já pseudonimizado: um marcador estável dentro da conversa, que não a
atravessa ([0057](../decisoes/0057-escopo-do-marcador-e-a-conversa.md)). A ligação com a pessoa real
não está aqui; está no **mapa de reversão**, cifrado e separado, a única entidade do modelo cujo
acesso revela identidade ([0003](../decisoes/0003-cifra-em-repouso.md)).

A **anotação** liga uma pessoa, um item ou uma parte, um conjunto de categorias com uma marcada como
principal, os valores das dimensões e um momento ([0022](../decisoes/0022-forma-do-rotulo.md)).
Guarda também a versão da taxonomia sob a qual foi feita — anotações de taxonomias diferentes não se
somam ([0004](../decisoes/0004-taxonomia-configuravel.md)) — e a origem do rótulo: sugestão aceita,
corrigida, ou criada pela pessoa. A versão da taxonomia guarda o arquivo inteiro de onde veio
([0099](../decisoes/0099-o-banco-guarda-o-arquivo-da-taxonomia.md)).

A **leitura por trecho** diz que uma pessoa concluiu um item de sequência rotulada, e junta os
trechos que ela marcou nele, que podem ser nenhum, ou o motivo de não decidir
([0125](../decisoes/0125-leitura-por-trecho-gravada-inteira.md)).

A **divergência** liga as duas leituras independentes de um item numa campanha que diferem no que
ela declarou que conta, e diz em quê. Nasce na transação em que a segunda é gravada, uma por item e
campanha, e não muda. Fica aberta até ter uma **resolução**: quem arbitrou, quando, a leitura
escolhida e a recusada, ou que o item não é decidível, e o motivo, de lista fechada. É registro
próprio, não outra anotação nem um apagamento: escreve-se uma vez, por quem não fez nenhuma das
duas, e as duas ficam como estavam.

A **campanha** é de um domínio: o que se declarou antes de anotar — a forma do material, as pessoas,
a dupla, a reapresentação, o que conta como divergência e como ela se arbitra, a sugestão, a parada
e o piso —, a versão da taxonomia e os itens que entraram. Depois de aberta só muda para encerrada,
com quantos itens faltavam. Guarda o código sorteado de cada pessoa, de quantos itens a dupla pôde
sair e se o sorteio usou o código ou o número dos itens. A anotação aponta a campanha sob a qual foi
feita; a que é anterior a qualquer campanha não aponta nenhuma.

A **medição** é de uma campanha: os números da concordância, as convenções com que foram calculados,
quantas anotações ficaram fora, o resumo criptográfico das leituras, quem mediu e quando. Não muda
nem se apaga; medir de novo grava outra — ver [validação](009-modulo-validacao.md).

O **parecer** é de uma campanha: a resposta de cada conferência, as contagens, o resumo
criptográfico do conjunto sobre o qual foi dado, quem pediu e quando. Não muda nem se apaga; se o
conjunto muda, ele fica desatualizado, e emitir de novo grava outro.

O **pedido de exportação** é de uma campanha encerrada: a condição que o contrato cobre, se o mais
restrito que ela fica fora, o resumo criptográfico e as contagens do que sairia, quem pediu e
quando. Quem recebe e a referência do contrato ficam cifrados e não vão à cadeia de custódia. O que
foi pedido não muda nem se apaga. Guarda também o resultado da conferência do que sairia, vazio até
ela acabar: só o sistema o grava, uma vez, e ele não é refeito se o conjunto muda depois — ver
[exportação](010-modulo-exportacao.md).

A **decisão de exportação** é de um pedido, uma só, de outra pessoa da Curadoria: aprovado ou
recusado, com o motivo da recusa, quem decidiu e quando. Só se aprova pedido já conferido, e não o
que mudou ou não pôde ser conferido; recusar cabe sempre. A aprovação vale 7 dias pelo relógio do
banco e só para o conjunto do pedido. Não muda nem se apaga; recusado ou vencido, faz-se outro
pedido.

A **produção** é de um pedido, mandada por quem o fez enquanto a aprovação vale. Só há uma aberta
por pedido, e o mesmo pedido pode ter várias, uma depois da outra. O sistema a conduz e a fecha uma
vez: pronta, com o resumo do conteúdo e o selo aceito, ou bloqueada, com a conferência que a parou.
As versões do núcleo e da sanitização ficam nas duas. Fechada, não muda nem se apaga.

A **entrega** é de um pedido, uma só, a quem o fez, enquanto a aprovação vale. É da última produção
pronta, e guarda a marca posta no manifesto, a condição de uso, o resumo do conteúdo e o do arquivo.
Não muda nem se apaga.

A **atribuição** liga uma pessoa a um item que ela anota numa campanha: se é a primeira leitura ou a
segunda, de quando o item volta a ela, a posição na ordem dela, a semente do sorteio, o da abertura
ou o que repartiu o que alguém deixou, quem atribuiu, quando, e quando foi removida. O estado do
item não é entidade nem campo; sai da contagem de atribuições e anotações — ver
[anotação](008-modulo-anotacao.md).

A **decisão de critério** é de um domínio: a pergunta que surgiu ao anotar, o que se decidiu, a
razão, quem decidiu e o instante em que o banco a gravou, que é quando passa a valer. Não muda nem
se apaga; para trocá-la, grava-se outra que aponta a anterior.

O **verbete** do glossário é de um domínio: o termo, o sentido que ele tem ali, o contexto em que
aparece e um exemplo sintético; quando o uso comum dá outro sentido ao termo, esse sentido e a
distinção entre os dois. Guarda quem escreveu e o instante em que o banco o gravou, e cresce e se
substitui como a decisão de critério. Guarda também o estado da conferência do exemplo, que é em
conferência, valendo ou recusado, e até que item ela foi: é a única parte que muda, e só o sistema
a muda. O recusado não ocupa o lugar do que ele substituiria.

A **dúvida** de glossário é a palavra que quem anota não entendeu em um item: a palavra cifrada, o
item, quem registrou e o instante em que o banco a gravou. O verbete escrito a partir dela a
encerra. Quando o texto do item muda ou é esvaziado, a palavra e a chave dela saem na mesma
transação, porque a palavra pode ser o dado que se tirou.

O **relato** de dado pessoal aponta o trecho de um item e a versão do texto em que foi visto, com um
motivo de lista fechada, quem relatou e quando. Nasce aberto e recebe uma decisão só, com quem
decidiu, que nunca é quem relatou; o trecho nunca é copiado para ele. A confirmação troca o trecho
por um marcador no texto pseudonimizado do item, sem entrada no mapa de reversão: o original fica só
no bruto e no sanitizado, cifrados.

A **medição** é um número com contexto: qual métrica, sobre qual recorte, em que momento, com quais
anotações dentro. Guardá-la, em vez de recalcular quando perguntarem, é o que permite dizer que a
qualidade mudou, e o contexto é o que leva quem recebe ao mesmo número.

A **exportação** é o recorte que saiu: quais domínios, sob quais taxonomias, com quais contagens, os
limites de suficiência que valiam ([0023](../decisoes/0023-suficiencia-do-recorte.md)) e a
referência de integridade. Aponta para os itens e para as medições que a autorizaram.

A **pessoa que opera** e sua função vivem fora do conteúdo, e a concessão é por domínio — ver
[controle de acesso](011-modulo-controle-de-acesso.md).

O **evento de custódia** não se liga a uma entidade só: aponta para o que foi tocado e encadeia com
o anterior. Nunca é alterado nem removido — como o texto bruto, que também só é lido. A diferença é
que o [requisito 002](../requisitos/002-origem-preservada-e-rastreavel.md) admite o bruto deixar de
ser recuperável, e nada diz em que condição; o evento não tem essa saída.

## O que o modelo não guarda junto

Texto bruto e mapa de reversão existem no mesmo banco, cifrados, e cada um carrega em claro o rótulo
de derivação com que foi cifrado — finalidade e domínio
([0013](../decisoes/0013-chave-de-cifra-por-dominio.md)). Para o modelo são conteúdo opaco: nada se
filtra nem se ordena por eles, e ler exige decifrar na aplicação, o que é
[evento registrado](012-modulo-custodia.md).
