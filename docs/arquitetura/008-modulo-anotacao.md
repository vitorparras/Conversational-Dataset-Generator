# 008 — Módulo de anotação

> Descrição. 2026-10-04.
> Estado no código: `core/src/Core.Annotation` carrega a taxonomia de cada domínio na partida e
> julga a anotação de um item, de um trecho ou de uma conversa antes de gravá-la, com a procedência
> derivada do que o formulário serviu; a tabela `content.annotation` guarda a anotação com o evento
> na cadeia, e `content.annotation_stale`, a de trecho cujo texto mudou. Da sugestão só existe o
> mecanismo de exercício; a seleção na tela e a independência ainda não existem. Ver a
> [anotação](../roadmap/007-anotacao.md).

A anotação é onde o trabalho humano acontece. O que o software faz aqui é tirar do caminho tudo o
que não é decidir, e registrar com exatidão o que foi decidido — inclusive como foi decidido.

Garante que toda anotação tem autoria, momento, a versão da taxonomia sob a qual foi feita e a
origem do rótulo, e que nenhum rótulo fora da taxonomia carregada é aceito
([0004](../decisoes/0004-taxonomia-configuravel.md)). A validação na escrita existe porque erro de
digitação que vira categoria nova em silêncio faz a medida de concordância mentir.

Consome o material pseudonimizado e a taxonomia do domínio. Produz anotações: pessoa, alvo,
categoria, versão da taxonomia, origem, momento. O texto não muda nesta etapa, e anotação gravada
não é reescrita ([0016](../decisoes/0016-mudanca-de-taxonomia-com-anotacao-existente.md)).

O núcleo grava as categorias na ordem da versão. No empate, a principal é a primeira nessa ordem
([0031](../decisoes/0031-desempate-da-principal.md)), gravada como valor e marcada como derivada,
de modo que reordenar a taxonomia depois não a muda
([0083](../decisoes/0083-principal-derivada-gravada-como-valor.md)). Quem não consegue decidir
grava só o motivo, da lista fechada da versão. Corrigir é gravar outra anotação que aponta a
anterior, e a nova não conta como leitura independente. O banco recusa, por gatilho, o rótulo fora
da versão, a alteração e a remoção, e a gravação sem o seu evento na cadeia.

Fala com a validação, que mede o que foi produzido aqui, com o controle de acesso, que decide quem
alcança qual domínio, e com a custódia.

## Assistida, e quem determina a origem do rótulo

A anotação é assistida, e assistência acelera e enviesa pelo mesmo mecanismo: diante de uma sugestão
plausível, concordar custa menos que examinar. Por isso o rótulo distingue sugestão aceita sem
alteração, sugestão corrigida e rótulo criado pela pessoa
([requisito 010](../requisitos/010-sugestao-nao-e-anotacao.md)). Sugestão ignorada não grava nada.

Essa origem é derivada no núcleo, confrontando o que foi submetido com a sugestão que o núcleo
serviu — "aceita sem alteração" e "corrigida" não se distinguem olhando o rótulo final. Quem anota
não a declara, e nem poderia: seria a superfície cujo viés a classificação existe para medir
classificando a si mesma.

Ao abrir o formulário de um item ou de uma conversa, o núcleo guarda em memória, sob uma ficha aleatória que vale oito
horas, o que serviu à pessoa naquele alvo: a sugestão do mecanismo em vigor ou nada, e nada vem
marcado. O mecanismo é escolhido por `Suggestion:Kind` ([060](../operacao/060-configuracao-do-nucleo.md)).
A gravação traz a ficha. Igual ao sugerido, o rótulo é aceito; com parte em comum, corrigido; sem
nada em comum ou sem sugestão, criado. A versão do mecanismo fica só no aceito e no corrigido, então
trocar o mecanismo não reescreve nada e o que o anterior sugeriu continua identificável. Ficha
desconhecida, vencida, de outra pessoa ou de outro alvo recusa a gravação: depois de um reinício a
ficha some, e gravar o rótulo como criado mentiria. Nenhum mecanismo lê anotação
([requisito 011](../requisitos/011-anotacoes-independentes.md)), e o teste de arquitetura
`SuggestionMechanismDoesNotReadAnnotations` confere.

## Independentes até fecharem

Uma fração declarada do material de cada domínio é anotada por duas pessoas; o resto, uma vez
([0017](../decisoes/0017-dupla-anotacao-e-arbitragem.md)). Enquanto as duas anotam, nenhuma alcança
a anotação da outra, por tela ou por qualquer outra via
([requisito 011](../requisitos/011-anotacoes-independentes.md)) — e nenhuma sabe que aquele item
está na fração, porque saber muda o cuidado, e o que se mediria então seria o cuidado.

Não é regra de conduta: se o sistema permite a consulta, ela acontece e não deixa rastro. O item
servido é indistinguível esteja na fração ou fora dela. Fechadas as anotações, as duas passam a ser
mutuamente visíveis a quem arbitra.

## O alvo depende da forma

Numa conversa, num comentário ou num documento, o alvo é o item inteiro ou uma de suas partes. Numa
sequência rotulada o alvo é o trecho, e os limites precisam resolver depois para o mesmo texto que
foi anotado, ou falhar de forma visível — nunca para o trecho vizinho
([requisito 009](../requisitos/009-anotacao-de-trecho-estavel.md)). Deslocamento é pior que perda:
os rótulos continuam todos lá, bem formados, apontando para outra coisa.

A conversa inteira é um alvo próprio, com rota e ficha próprias, e nunca se confunde com a mensagem
de mesmo número. Só a sequência rotulada aceita trecho; nas outras formas a gravação é recusada
antes de abrir o texto.

O navegador conta unidades de UTF-16, e o núcleo, pontos de código. A conversão acontece só na
gravação, sobre o texto do item, pela mesma convenção que serve ao reconhecimento
(`ITextBoundaries`), e o banco guarda os limites já em pontos de código, com a unidade declarada.
Limite fora do texto, invertido ou que parte um caractere ao meio é recusado, nunca ajustado.

O formulário do item é aberto antes de o texto ser lido, e a ficha guarda qual liberação do texto
valia ali. Se o texto mudou entre a ficha e a gravação, o trecho é recusado e o formulário precisa
ser aberto de novo. Depois de gravado, qualquer regravação do texto do item, por reexecução ou por
esvaziamento, marca por gatilho as anotações de trecho como desatualizadas, e a marca não sai.
Ninguém as reaponta: quem pede o trecho recebe que está desatualizado, sem texto. A regravação do
mesmo texto também marca, porque o banco só vê a cifra; trocar apenas a chave do item não marca.

Conferir o trecho na gravação abre o item, e essa abertura é uma leitura registrada.

## O texto que se lê, e o que isso custa

O texto pseudonimizado desta tela é cifrado no banco
([0030](../decisoes/0030-qual-texto-fica-em-claro.md)): buscar, filtrar e ordenar abre os itens, e
cada item aberto é uma leitura registrada. Ter passado pela pseudonimização não garante que esteja
limpo: o que o reconhecimento não marcou segue no texto com aparência de conteúdo comum — ver
[privacidade](../privacidade/). É por isso que esta é a maior superfície de exposição do sistema em
operação normal, e que a leitura aqui é acesso registrado como qualquer outro.
