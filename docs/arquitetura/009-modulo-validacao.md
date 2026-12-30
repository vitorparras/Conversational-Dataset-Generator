# 009 — Módulo de validação e métricas

> Descrição. 2026-12-30.
> Estado no código: `core/src/Core.Agreement` calcula a concordância observada, por dimensão e de
> fronteira, o kappa de cada par de pessoas e o alfa da campanha. O sorteio da dupla, também dele,
> roda ao abrir a campanha, e a regra da divergência, ao gravar a segunda leitura.
> `core/src/Core.Persistence/Content/Measuring` mede uma campanha e guarda o resultado em
> `content.measurement`, sem a fronteira. `core/src/Core.Persistence/Content/Opinions` emite o
> parecer e o guarda em `content.readiness_opinion`, pela regra de `core/src/Core.Agreement`. As
> telas são a [concordância e o parecer](019-telas-campanha-avaliacao-e-parecer.md).
> A tela de marcar o trecho, sem a qual a fronteira fica fora do que se guarda, vem na
> [fase 10](../roadmap/010-isolamento-e-maquina-nova.md).

Este módulo responde a uma pergunta: este recorte de anotação está bom o suficiente para sair? Ele
não melhora nada — mede, aponta divergência, e deixa a decisão para quem tem autoridade sobre o
recorte.

Garante que nenhum número circula sem contexto. Uma medição diz qual métrica, sobre qual recorte, em
que momento e com quais anotações dentro; sem isso, dois números do mesmo nome não se comparam.
Garante também que a comparação entre domínios é possível, porque é ela que demonstra que o método
se transfere ([0001](../decisoes/0001-as-duas-contribuicoes.md)).

Consome anotações, com a versão de taxonomia de cada uma. Produz medições guardadas, a lista de
divergências e o parecer sobre o recorte. Fala com a anotação, de onde vêm os dados e para onde
voltam as divergências, e com a exportação, que não deixa sair recorte sem parecer.

## O que se mede, e quando

Concordância entre pessoas sobre o mesmo alvo é a medida central, e recai sobre a fração do material
que foi anotada duas vezes. Ao lado dela, a cobertura do material e a distribuição das categorias,
que revela tanto desequilíbrio real do domínio quanto categoria mal definida na taxonomia.

A concordância é medida **antes da arbitragem**, sobre as duas anotações originais
([0017](../decisoes/0017-dupla-anotacao-e-arbitragem.md)). Medida depois, mediria o acerto da
arbitragem, que concorda consigo mesma por construção, e não a clareza das definições — que é o que
interessa saber.

Também é calculável desconsiderando os rótulos que vieram de sugestão aceita sem alteração
([requisito 010](../requisitos/010-sugestao-nao-e-anotacao.md)): o mesmo cálculo sobre um
subconjunto, para separar o que as pessoas decidiram do que apenas não contestaram.

Métrica por domínio, e comparável entre domínios
([0006](../decisoes/0006-dominios-coexistem.md)). Anotações sob taxonomias diferentes não entram na
mesma medida ([0004](../decisoes/0004-taxonomia-configuravel.md)): o cálculo recusa, em vez de somar
o que não se soma. Quais métricas, calculadas como, é assunto de metodologia — ver
[pesquisa](../pesquisa/).

A concordância observada sai em duas leituras do conjunto de categorias. A total só dá crédito ao
conjunto idêntico; a parcial dá às categorias comuns sobre todas as marcadas pelas duas pessoas. A
principal se mede à parte, com denominador próprio. Cada item vale um, e com três leituras ou mais o
seu crédito é a média dos pares. O resultado leva consigo o que comparou, a função de crédito, essa
convenção, o denominador e o que ficou fora dele, contado por motivo.

Cada dimensão tem o seu resultado, nunca somado a outro: o item sem valor nela em alguma leitura sai
e é contado, e o domínio sem dimensões diz que não as tem. A fronteira do trecho também é medida à
parte da categoria: concorda quando o início e o fim diferem no máximo a tolerância da campanha, que
sai junto do número, e a anotação cujo texto mudou fica fora e é contada.

Descontam o acaso dois coeficientes. O kappa é de cada par de pessoas e só sobre a principal; fora
disso o cálculo recusa e diz a condição que faltou. Ele vem com a concordância observada, as
categorias que cada pessoa usou e o peso da mais usada, e o valor negativo leva o aviso de que
costuma indicar defeito de instrução ou de mapeamento de rótulo. O alfa é da campanha, com qualquer
número de leituras por item; nele, ao contrário da concordância observada, o item pesa pelo número
de leituras. Sai duas vezes: com a distância uniforme e com a da sobreposição da parcial, cada um
com o seu nome. Quando o acaso sozinho explica tudo, o coeficiente fica sem valor.

## Com e sem sugestão aceita

Cada medida da campanha sai duas vezes: com todos os rótulos e sem os que são sugestão aceita sem
alteração. Cada resultado tem o seu denominador, e o item cujas leituras são todas de sugestão
aceita é contado à parte. Junto sai a taxa de leituras aceitas, corrigidas e criadas. A campanha que
não ofereceu sugestão diz isso: os dois resultados coincidem e a taxa fica sem valor.

## Divergência não é defeito

Duas pessoas que discordam sobre um item disseram algo sobre a taxonomia, não sobre si mesmas.
Divergência concentrada numa categoria é sintoma de definição ambígua, e a resposta certa pode ser
redefinir a categoria — mudança cujo efeito sobre o que já foi anotado tem decisão própria
([0016](../decisoes/0016-mudanca-de-taxonomia-com-anotacao-existente.md)), porque anotação não se
reescreve nem se converte em lote.

Por isso a medição guarda onde a divergência está. Para cada categoria, em quantos itens alguém a
usou e em que proporção a outra pessoa também a marcou; para cada par de categorias, quantas vezes
uma pessoa pôs uma como principal e a outra pôs a outra; e a proporção de cada categoria por pessoa,
pelo código dela. A categoria que ninguém da dupla usou sai com zero.

A arbitragem é de uma terceira pessoa, que escolhe uma das duas leituras, inteira, ou diz que o item
não é decidível, e registra o motivo. Não apaga as duas anotações originais: elas e a resolução
ficam. São as duas que produziram a medida, que não muda com a resolução, e é nelas que está a
evidência de onde a taxonomia é ambígua.

## Guardar a medição, e deixá-la refazível

Recalcular dá o número de hoje; guardar dá a série, e é a série que diz se a qualidade melhorou
depois de uma mudança na taxonomia ou no treinamento de quem anota.

Quem mede é a Avaliação, uma campanha por vez: pedir duas juntas é recusado. Entram as anotações
originais e independentes. A correção e a segunda passagem da mesma pessoa ficam fora da medida
entre pessoas e são contadas; as de trecho também, porque a fronteira só foi provada com dado
sintético. A da conversa inteira é contada à parte, por não ser de um item.

A consistência de cada pessoa consigo sai à parte, pelo código dela: a concordância observada entre
a primeira e a segunda leitura dos itens que voltaram, com e sem sugestão aceita, e quantos dos
sorteados ainda não voltaram ou não foram lidos de novo. Medida depois do encerramento, essa
contagem é o que não voltou. Quem não tem item sorteado não aparece.

A medição guarda os números, o resumo criptográfico das leituras e as convenções que mudam o
resultado: a função de crédito, a distância, se o item replicado conta uma vez ou todas e as casas
do arredondamento. O resto da base — taxonomia com versão, forma do material, itens, de quantos a
dupla pôde sair e se havia sugestão — está na campanha, que não muda depois de aberta, e sai junto
na consulta. A conta é exata até o fim e se arredonda uma vez, para seis casas, ao guardar; a ordem
das leituras não a altera, e as mesmas leituras dão os mesmos bytes. Não há texto nela, nem nome ou
identificador de quem anotou: cada par de pessoas sai pelos códigos sorteados da campanha, e quem
mede não alcança o nome. Ela não se edita nem se apaga. Medir deixa um evento na cadeia, com a
concessão de quem mediu; ler as medições de uma campanha deixa outro, e sem ele nada é entregue.

O replicado conta uma vez, no item de menor número, a menos que se peça para contar todos. Replicado
é o item em que toda mensagem repete um mesmo item anterior.

Duas medições se comparam quando têm a mesma unidade e as mesmas convenções, a sugestão incluída;
senão o sistema nomeia cada ponto que impede. Dentro de um domínio, a versão da taxonomia também
impede. Entre domínios ela não se compara, porque cada um tem a sua, e o tamanho da base não impede,
porque a série existe para vê-lo crescer.

Com a campanha aberta, uma medição nova só é guardada quando a base mudou o bastante desde a última
([0088](../decisoes/0088-contagem-escondida-entre-leituras.md)); senão a subtração das duas mostraria
o que o limite do recorte pequeno esconde. Encerrada a campanha, a da base inteira é sempre guardada
([0096](../decisoes/0096-medicao-final-da-campanha-encerrada.md)). Sobre as mesmas leituras, só se
guarda outra para contar os replicados do outro modo.

As partes pesadas são, em cada modo de contar o replicado, os itens medidos, os medidos sem as
sugestões aceitas e a diferença entre os dois, e também os itens que cada pessoa leu duas vezes e os
que não voltaram a ela. Por isso, com itens a reapresentar, uma medição nova espera mais: a segunda
leitura de poucos itens de uma só pessoa já a recusa. As demais contagens da medição ficam guardadas
sem peso na regra, e a tela esconde a contagem pequena ou pouco mudada.

A tela esconde a contagem abaixo do limite do recorte pequeno e a que mudou, por menos que o limite,
desde qualquer medição anterior da mesma campanha; zero e igual aparecem. Com a contagem some o
valor calculado sobre ela. Onde a soma é conhecida, somem também as menores seguintes, até que nem a
soma das escondidas nem a mudança dela entregue poucos itens
([0080](../decisoes/0080-supressao-complementar-do-recorte-pequeno.md)), e a tela não diz qual das
escondidas é a pequena, porque isso poderia deixar uma só resposta. Os itens medidos aparecem
quando chegam ao limite, porque a medição guardada já é pesada por eles, ou é a final, salvo se,
somados ou subtraídos com o que o andamento e o parecer já mostraram, devolverem poucos itens. "De
uma leitura só", "Alguém não decidiu" e "Repetidas" se escondem antes deles pela mesma conta, que
está na [019](019-telas-campanha-avaliacao-e-parecer.md). Quando os itens medidos se escondem,
nenhum número da medição aparece.

O alfa se esconde quando os itens medidos mudaram, por menos que o limite, desde uma medição
anterior, também quando a mudança vem só do modo de contar os replicados. A total e a parcial ficam.
Quando os itens medidos quase não mudaram e as repetidas mudaram, só as duas aparecem, e cada pessoa
contra si mesma: uma repetida pode ter tomado o lugar da que estava medida, e os valores mudariam
por ela só. O item que volta à mesma pessoa nunca é repetido: essa conta não depende das repetidas.

Uma tabela também não devolve o que a outra esconde. Quando a contagem de um par de pessoas some,
some o que as pessoas dele usaram, porque o total de cada uma, menos os pares à vista, seria a
contagem; quando some a dos itens fora da principal, some o de todas. Com só duas pessoas o total é
a base, que já aparece, e isso não acrescenta nada. Quando some a dos itens fora da principal, some
também a menor categoria, se nenhuma estava escondida, porque as categorias somadas, menos a base,
dariam esses itens. Some ainda a menor troca, e a tela não diz que não há nenhuma, porque os
desacordos, que a taxa do conjunto dá, menos as trocas, os dariam.

Quando alguém leu quase tudo, o total dessa pessoa é a base: se um uso se esconde e a categoria dele
não, some o de todas as pessoas, porque a tabela de categorias o devolveria. Os itens que alguém não
decidiu e os repetidos aparecem juntos ou não aparecem, porque o andamento dá a soma dos dois. A
troca escondida sai da tabela sem o nome das categorias, e a tela só diz que trocas com poucos itens
não aparecem.

**O que ainda se deduz.** Primeiro, as trocas escondidas. Com duas leituras por item e uma categoria
em cada uma, os itens das categorias somados, menos a base, são as trocas ao todo: 26 e 26 em 50
itens dão 2. As contagens bastam, e esconder a taxa não mudaria isso; a taxa da principal diz o
mesmo. Se a divergência fica entre duas ou três categorias, todas à vista, sempre se sabe também
entre quais; com quatro ou mais, só em alguns casos, como o de uma categoria que está em todas as
trocas. A taxa de cada par diz entre que pessoas foi. Entre duas medições, sabe-se quanto cada soma
dessas mudou.

Segundo, a soma dos itens que alguém não decidiu com os repetidos, e quanto ela mudou, por quem
anotou as duas telas nas duas medições; quanto é de cada um, não. Terceiro, o alfa e o kappa: não
são soma, mas em bases pequenas estreitam a categoria escondida, às vezes a uma só resposta. Quarto,
os itens fora da principal por empate: as taxas total e parcial dão um teto para eles, que é o
número certo quando toda leitura com duas categorias foi empate. Quinto, o que cada pessoa usou: as
taxas dos pares às vezes o devolvem. Com três pessoas em 40 itens, se P2 e P3 sempre coincidem em
`a` e P1 coincide com P2 em 3, P1 usou `a` em 3.

**Entre medições seguidas**, em poucos casos, uma contagem que cresceu além do limite devolve a que
a medição anterior escondeu. É um limite aceito, com o exemplo e a medida na
[decisão 0093](../decisoes/0093-medicoes-seguidas-podem-devolver-contagem.md). A final da campanha
encerrada pode ter poucos itens a mais que a anterior, e as duas dizem quantos são e quantos
divergiram: a [decisão 0096](../decisoes/0096-medicao-final-da-campanha-encerrada.md) traz a medida.

**Com o parecer já emitido**, em poucos casos, a resposta "sim" dele devolve poucos itens a quem
guarda o que o andamento e a concordância mostraram. É outro limite aceito, com o exemplo e a medida
na [decisão 0094](../decisoes/0094-resposta-do-parecer-pode-devolver-contagem.md). As três telas
somadas também podem, em casos raros, aceitos na 0096, na
[0098](../decisoes/0098-item-esvaziado-e-proporcao-no-andamento.md) e na
[0106](../decisoes/0106-esvaziados-fora-do-parecer-e-do-andamento.md). A [0117](../decisoes/0117-residuo-do-item-esvaziado.md)
mediu de novo o do item esvaziado, e a [0118](../decisoes/0118-aviso-de-que-o-total-ja-foi-maior.md)
o aceita. As medidas das quatro primeiras valem para quem não sabe a proporção declarada para mais
de uma leitura; quem a sabe por fora, ou a adivinha, ainda descobre quantos itens da dupla ninguém
leu.

Guardar não basta. Toda métrica que acompanha um dataset precisa ser refazível por quem o recebe, a
partir do que está no artefato ([requisito 016](../requisitos/016-metricas-recalculaveis.md)).
Métrica que o artefato não permita recalcular não é publicada — é afirmação, e quem recebe só
poderia acreditar.
