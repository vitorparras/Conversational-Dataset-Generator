# 010 — Módulo de exportação

> Descrição. 2026-12-30.
> Estado no código: `core/src/Core.Export` diz o que sairia de uma campanha e tudo o que impede a
> saída, sobre o que `core/src/Core.Persistence/Content/Exporting/` lê, escreve os arquivos do
> conjunto a partir de registros e tem a regra da auditoria de resíduo. A mesma pasta lê o conteúdo
> do conjunto numa fotografia do banco, e a leitura de cada texto e de cada mapa entra na cadeia de
> custódia antes de ele sair. `core/src/Core.Host/Releasing` confere a seleção pedida com a do
> momento, para se algo mudou, e entrega o conteúdo na forma que os arquivos pedem, com o
> deslocamento das datas do domínio. O pedido é feito na tela da Curadoria (`/exportacoes/nova`) e
> guardado em `content.export_request`, à espera de outra pessoa, e o serviço
> `core/src/Core.Host/ReleaseCheckService.cs` o confere em segundo plano. A decisão da outra pessoa
> fica em `content.export_decision`: o banco recusa a de quem pediu, a de quem não é da Curadoria, a
> segunda e a aprovação do pedido que ainda não foi conferido, que mudou ou que não pôde ser lido. O
> pedido em que a conferência achou resíduo pode ser aprovado, e quem para é a produção. A cadeia de
> custódia leva as duas pessoas; abrir quem recebe e o contrato também entra na cadeia, sem o valor.
> A decisão é tomada em `/exportacoes/{id}/aprovacao`, que refaz a seleção e só deixa aprovar o
> conjunto que foi pedido.
> Pedido recusado, vencido, já retirado, que mudou depois de aprovado, cujo conjunto não pode mais
> ser selecionado como foi pedido ou cujo impedimento não se resolve nele leva a `/exportacoes/nova`
> já preenchida: a condição vem para qualquer pessoa da Curadoria; quem recebe e o contrato, só para
> quem fez o pedido, e abri-los ali também entra na cadeia. Se o conjunto não pode ser pedido, nada
> é aberto. A produção fica em `content.export_run`, com o fim dela na cadeia, na mesma transação.
> As três primeiras conferências estão em `ExportRuns`: a cadeia fecha, há um selo aceito, e o
> pedido segue aprovado e com o mesmo conjunto. O selo aceito conta eventos até o da aprovação ou
> depois, pela sequência e nunca pelo instante, e saiu do alcance do banco: o sistema o enviou, ou
> uma pessoa confirmou que o guardou. O mesmo serviço de segundo plano faz a produção, em
> `core/src/Core.Host/Releasing/ReleaseProduction.cs`. Quem pediu manda produzir em
> `/exportacoes/{id}`, onde a Curadoria do domínio acompanha. Adulteração registrada na cadeia faz a
> produção esperar até a decisão do domínio
> ([0114](../decisoes/0114-adulteracao-bloqueia-ate-a-curadoria-decidir.md)); domínio criado depois
> do registro também espera a decisão da Curadoria dele. O registro da entrega fica em
> `content.export_delivery`, um por pedido, com o evento dele
> ([0115](../decisoes/0115-a-cadeia-guarda-o-numero-da-entrega.md)). Quem pediu retira o arquivo uma
> vez, em `/exportacoes/{id}/entrega`, que mostra quem recebe. `ReleaseHandover`, na mesma pasta do
> `core/src/Core.Host/Releasing`, gera os arquivos outra vez, confere o resumo com o da produção,
> põe a marca e o topo da cadeia no manifesto, audita tudo e grava a entrega; só então o arquivo
> sai, e não fica guardado. Se o conjunto mudou, a saída é outro pedido; se foi o sistema, é
> produzir de novo. Uma marca repetida, ou que a auditoria toma por dado pessoal, é sorteada outra
> vez. Ver a [exportação](../roadmap/009-exportacao.md).

A exportação é a única porta de saída, e o que ela produz não volta: ninguém corrige um dataset que
já está em outra máquina. É o que torna este o módulo mais conservador do pipeline.

Garante que o artefato declara o próprio recorte: quais domínios, sob quais taxonomias, com quais
contagens e com qual referência de integridade
([0006](../decisoes/0006-dominios-coexistem.md)). Sem essa declaração, um dataset de conjunto misto
é indistinguível de um de origem única, e quem o recebe não tem como saber o que tem na mão.

Garante também que nada sai sem passar por três recusas: rótulo fora da taxonomia carregada
([0004](../decisoes/0004-taxonomia-configuravel.md)), recorte sem parecer de validação
([validação](009-modulo-validacao.md)) e auditoria de resíduo que encontre o que a sanitização
deveria ter removido — ver [privacidade](../privacidade/). As três são recusas, não avisos. A
auditoria está aqui porque o reconhecimento de nome é imperfeito por natureza, e esta é a última
barreira.

Consome material pseudonimizado, anotações e medições. Produz o artefato de dataset e o registro de
que ele existiu. Fala com a validação, com o controle de acesso — exportar é a operação de maior
alcance do sistema — e com a custódia.

## O recorte é declarado, não inferido

Quem exporta diz qual recorte quer, e o módulo confere que o que saiu é o que foi pedido. A
diferença aparece no caso ruim: um filtro que silenciosamente deixou de fora metade de um domínio
produz dataset válido e errado, indistinguível de um correto pela aparência do arquivo.

O recorte é sempre uma campanha inteira, a última encerrada do domínio, e tudo o que o impede vem de
uma vez: etapa da sanitização sem caso no conjunto sintético
([065](../operacao/065-formato-cdg-dataset-1.md)); parecer ausente, de outro conjunto ou que não diz
pronto; relato aberto ou texto retido; rótulo fora da versão ou leituras de versões diferentes, com
o nome de cada um; versão da campanha guardada sem o texto dela
([064](../operacao/064-arquivo-da-taxonomia.md)); limite de suficiência que o domínio não declarou
([060](../operacao/060-configuracao-do-nucleo.md)). A condição de uso e os limites declarados são
conferidos quando nenhum item está pendente, cada recusa com o valor medido; antes disso não há
conta a fazer, e a tela diz que eles ainda não foram conferidos. Categoria vazia não tem razão, e
sem razão o limite dela não é atendido. A tela diz só o limite e se ele é atendido, nunca o valor
medido, a categoria, o rótulo nem o motivo: comparados antes e depois de esvaziar um item, eles
devolveriam o que uma pessoa respondeu. Resta um limite conhecido: "Atende" que vira "Não atende"
depois de esvaziar um item, ou de deixar de fora o material mais restrito, diz que o item era de uma
categoria no limite, sem dizer qual. Na razão entre categorias o contrário também acontece: "Não
atende" que vira "Atende" diz que o item era da maior. A recusa por rótulo fora da versão que some
diz que o item tinha um. A condição do conjunto é a mais restrita entre as do que sai, e material
mais restrito do que o contrato cobre recusa o todo ou, a pedido, fica fora e é contado. O
deslocamento das datas do domínio impede por três razões diferentes: ainda não sorteado, perdido (o
guardado não abre, ou falta depois de uma produção) e não lido por falta da chave mestra. A
exportação nunca sorteia. Item esvaziado ou não decidível fica fora com o motivo contado, e item com
duas categorias conta nas duas. As leituras do não decidível saem à parte, sem o texto, então a
condição dele também conta; do esvaziado nada sai. O resumo do recorte muda com qualquer texto,
leitura, condição, versão ou limite do que sairia, e com o motivo e as leituras de cada item
esvaziado ou não decidível.

Também é não decidível no conjunto o item em que a arbitragem escolheu a leitura que não decidiu,
com o motivo dela ([0121](../decisoes/0121-leitura-sem-decisao-escolhida-pela-arbitragem.md)): ele
não entra em categoria nem nos limites. O parecer conta esse item do mesmo jeito
([0123](../decisoes/0123-leitura-sem-decisao-escolhida-conta-igual-no-parecer.md)). O parecer emitido
antes dessa regra, em campanha com item desses, ficou desatualizado. Na última campanha, emite-se
outro; numa anterior, a exportação dela fica travada sem conserto, porque só a última recebe
parecer.

## A produção para na primeira conferência que reprova

O servidor faz uma produção por vez em cada domínio, a mais antiga primeiro, nesta ordem: cadeia de
custódia, selo, pedido aprovado e com o mesmo conjunto, parecer, relatos e textos retidos, rótulos,
condição de uso, limites, deslocamento das datas, auditoria de resíduo em todos os arquivos,
inclusive o manifesto, e etapas sem caso no conjunto sintético. Ela para na primeira que reprova, e
a linha e o evento da cadeia dizem qual foi. A etapa sem caso já é conhecida antes de os arquivos
serem montados: se ela falta, a produção para ali, sem passar pela auditoria. Produção repetida
confere tudo de novo.

O selo é enviado na hora, antes das conferências. Se o envio falha, nada é produzido, mesmo que
exista um selo anterior aceito. Na situação `Manual` nada é enviado: vale o selo que uma pessoa
confirmou depois da aprovação, e sem ele a produção para no selo.

Depois da auditoria a seleção é refeita, e mais uma vez na mesma transação que fecha a produção:
item esvaziado enquanto os arquivos eram montados, ou no instante do fechamento, muda o conjunto, e
a produção para no pedido. Fica guardado só o resumo do conteúdo, nunca o arquivo.

Falha do sistema não é reprovação. Cadeia que não confere, chave mestra não lida, rótulo da chave de
um texto não carregado e falha passageira do banco, também ao fazer ou registrar o selo e ao gravar
o evento, podem passar: a produção segue aberta e é refeita do começo, com espera que dobra a cada
tentativa, até uma hora. No selo, ela para quando o destino não o recebe, quando falta um selo
aceito depois da aprovação ou quando um defeito que não passa impede de fazê-lo ou registrá-lo. O
rótulo não carregado da chave do deslocamento das datas ou do mapa de reversão ainda para a
produção, nas conferências 9 e 10: o programa não o distingue de um valor que não abre. Servidor que
reinicia também refaz do começo. Onde estão os achados que barram fica em `content.export_finding`,
até 200 por produção, e a tela os lista por item e tipo, também depois de o servidor reiniciar. O
que só avisa aparece por tipo, sem número, e se algum registro ficou sem conferir, sem dizer
quantos; os dois ficam só na memória do processo, até ele reiniciar. Produzir de novo só é indicado
enquanto a aprovação vale; sem ela, qualquer que seja a parada, a tela manda fazer outro pedido ou
ver no pedido o que fazer. O serviço que reconhece nomes não é consultado na produção: conta-se em
quantos textos os nomes não foram procurados, e isso não vale como conferido.

## Nenhum texto bruto sai

O artefato contém texto que já passou por sanitização e por pseudonimização. Texto bruto não sai,
nem cifrado, e o mapa de reversão não sai de jeito nenhum: se saísse, a pseudonimização teria sido
teatro ([0003](../decisoes/0003-cifra-em-repouso.md)).

O que sai é dado pseudonimizado, não anônimo
([0012](../decisoes/0012-pseudonimizacao-reversivel.md)). Marca estável carrega informação: a
frequência com que aparece, e ao lado de quais outras, diz coisas sobre a pessoa mesmo sem o nome.

## A auditoria lê o que sairia

A auditoria recebe os bytes de cada arquivo, todos, e não o que o banco diz que está neles. Num
arquivo de registros ela lê cada texto, cada nome de campo e cada inteiro já decodificados; num de
texto, o arquivo inteiro. O que não consegue ler, ela recusa. O nome do arquivo não é auditado: é
fixo no programa, e nenhum vem do material.

O manifesto, o arquivo que descreve os outros, é auditado com eles na produção e na conferência do
pedido. Nessa hora ele ainda não tem a marca da entrega, o topo da cadeia nem as palavras do selo,
que são de cada entrega. O resumo do conjunto continua sem cobri-lo.

O nome e a versão do modelo de linguagem, como "pt_core_news_md@3.8.0", não têm a forma que a
auditoria acusa, e passam em qualquer campo ou arquivo. O campo **modelo** de **versoes**, no
manifesto, não tem exceção: um endereço ali, como "zqx@exemplo.invalid", barra.

Documento, contato e nome do mapa de reversão ainda em claro bloqueiam. O nome é procurado só no
material da própria conversa, por palavra inteira, sem acento nem caixa, também colado, soletrado,
partido por pontuação ou seguido de número. Nome de duas ou mais palavras, ligadas por espaço, hífen
ou outra pontuação, é achado também quando um espaço ou uma quebra de linha o parte em outro lugar;
o de uma palavra só, partido assim, apenas adverte, porque pode ser coincidência. A busca
atravessa o fim da frase: "v. R uxo" bloqueia quando o mapa tem "vr uxo", mesmo que seja
coincidência.

**Parte de um nome só bloqueia ao lado de "[contato]"**, porque a limpeza pode levar o resto com um
endereço colado a ele ([006](006-modulo-sanitizacao.md)). De um nome de duas ou mais palavras no
mapa, bloqueiam as palavras seguidas que não incluem a última, logo antes do marcador, como em
"Zqx [contato]", e as que não incluem a primeira, logo depois, como em "[contato]-Zqw", em qualquer
caixa, com espaço ou sinal entre os dois, também com as palavras do nome coladas uma na outra. O
achado cobre só as palavras do nome, oito no máximo, e se libera como os outros. A busca passa por
cima de outro marcador que esteja entre as palavras do nome, como a do nome inteiro.

Ficam fora, e passam sem aviso: o nome na ordem trocada ao lado do contato, porque a última palavra
não conta antes do marcador nem a primeira depois dele; a parte longe de "[contato]", com outra
palavra, algarismo ou marcador entre os dois, ou ao lado de outro marcador; a parte soletrada letra
a letra; a palavra do nome partida no meio, embora as palavras inteiras entre ela e o contato ainda
bloqueiem; a palavra do nome colada a uma palavra comum, que juntas são outra palavra; e a que é só
partícula ("de", "da", "do", "das", "dos", "e"), letra ou número.

Quem escreve só uma dessas partes ao lado de um contato, como em "Zqx 11 98765-4321", também é
bloqueado: depois da limpeza, os dois casos são iguais.

Registro sem código responde pelos nomes de todas as conversas. O que tem código, mas para o qual
não vieram os nomes da conversa, também responde por todas, é listado no relatório e bloqueia: a
conferência não aconteceu. Conversa que não tem nome algum chega com a lista vazia e não bloqueia.
Mensagem esvaziada perde o mapa dela: o nome que só ele guardava deixa de ser procurado no resto da
conversa.

Palavra que o serviço de linguagem toma por nome, data que escapou, feriado e ano solto só advertem:
aviso que bloqueia por dúvida ensina a ignorá-lo. Os detectores são os da sanitização, alcançados
por um contrato da ingestão, mais as formas de data que ela deixa passar por escolha e a regra que
acusa parte dos endereços eletrônicos que a limpeza deixa
([0119](../decisoes/0119-auditoria-acusa-pela-regra-estreita.md)); o que nenhum deles reconhece
passa pelas duas camadas, e a [006](006-modulo-sanitizacao.md) lista as formas conhecidas de
endereço que passam.

O achado guarda arquivo, registro, posição e tipo, nunca o texto achado nem o resumo dele, e o
resumo dos arquivos inteiros em que foi visto, com o manifesto. Quem aprovou o pedido libera um por
vez, com motivo de lista fechada, e a produção seguinte daqueles mesmos arquivos deixa de parar nele
([0113](../decisoes/0113-quem-aprovou-libera-o-trecho-acusado.md)). No texto de um item, a liberação
vale só naquele lugar; fora dos itens, para o mesmo texto onde ele se repete. O mesmo trecho acusado
como dois tipos são dois achados, cada um liberado por si. O achado liberado continua listado no
relatório.

A liberação deixa de valer quando qualquer desses arquivos muda, inclusive o manifesto, que traz a
versão do programa. A produção seguinte para nos mesmos achados, e a tela os lista de novo, à espera
de quem aprovou.

Na tela da produção, só quem aprovou, com a aprovação valendo, vê o caminho para liberar. A lista
diz se o achado está num item, no manifesto ou em outro arquivo, e não mostra o trecho: ele só
aparece na página que confirma a liberação, e a leitura do item entra na cadeia antes. O trecho fora
dos itens não tem item a registrar.

Se o trecho é dado pessoal e está no texto de um item, a mesma página o relata, só com a posição; o
motivo sai do tipo do achado. O relato aberto barra a produção, e quem o decide é outra pessoa da
Curadoria ([0116](../decisoes/0116-ninguem-decide-o-proprio-relato.md)). Confirmado, o texto muda, e
é preciso outro pedido. O que está fora do texto dos itens é corrigido na origem.

Os arquivos são refeitos para mostrar o trecho. Ao abrir e de novo ao liberar, a auditoria roda
sobre o arquivo refeito: se ela não acha o mesmo tipo no mesmo registro, parte e posição, a página
não mostra o que está ali e nada é liberado. Só para o tipo nome os mapas de reversão são abertos,
com o evento de leitura de cada um.

## O artefato é autossuficiente

Quem recebe o dataset não tem este sistema nem o repositório, e ainda assim entende cada rótulo e
refaz as métricas publicadas ([0015](../decisoes/0015-versionamento-e-compatibilidade.md),
[requisito 016](../requisitos/016-metricas-recalculaveis.md)). Então o artefato carrega a taxonomia
inteira, com a definição de cada categoria em vez de um ponteiro para ela, as anotações individuais
distinguíveis por anotador pseudonimizado com a arbitragem marcada como tal, e as versões sob as
quais foi produzido. As medidas são calculadas a partir desses arquivos já escritos, com as contas
do `Core.Agreement`, o único módulo que o `Core.Export` usa sem ser por contrato. A que eles não
sustentam é nomeada no manifesto ([0105](../decisoes/0105-medidas-do-conjunto-exportado.md)).

Os arquivos, os campos e a conferência estão na
[065](../operacao/065-formato-cdg-dataset-1.md). Do sistema não sai instante nenhum
([0102](../decisoes/0102-so-saem-instantes-das-mensagens.md)).

## O que permite reconstruir

Cada linha traz o código sorteado do item ([0100](../decisoes/0100-codigo-sorteado-por-item.md)), e
o arquivo não diz lote nem procedência ([0025](../decisoes/0025-origem-do-material.md)). Dentro do
sistema, o código leva ao item, e o registro de custódia, ao arquivo que entrou
([fluxo do material](003-fluxo-do-material.md)). Mas identificador diz a origem, não o conteúdo: o
texto sanitizado de um item pode mudar num reprocessamento posterior, que o
[requisito 009](../requisitos/009-anotacao-de-trecho-estavel.md) prevê. Por isso a exportação guarda
o resumo criptográfico do que incluiu, e não só os identificadores — e é com ele que a exportação
registrada passa a ser o retrato do que foi entregue. Exportar duas vezes o mesmo recorte produz
dois registros, não um atualizado, porque a pergunta que alguém vai fazer é "o que exatamente a
pessoa recebeu naquele dia".
