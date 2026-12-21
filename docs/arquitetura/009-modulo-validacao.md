# 009 — Módulo de validação e métricas

> Descrição. 2026-10-04.
> Estado no código: `core/src/Core.Agreement` calcula a concordância observada, por dimensão e de
> fronteira, o kappa de cada par de pessoas e o alfa da campanha, e nada ainda chama essas medidas;
> o sorteio da dupla, também dele, roda ao abrir a campanha, e a regra da divergência, ao gravar a
> segunda leitura. A resolução é serviço, ainda sem tela.
> O resto vem com a [concordância](../roadmap/008-concordancia.md).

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

## Divergência não é defeito

Duas pessoas que discordam sobre um item disseram algo sobre a taxonomia, não sobre si mesmas.
Divergência concentrada numa categoria é sintoma de definição ambígua, e a resposta certa pode ser
redefinir a categoria — mudança cujo efeito sobre o que já foi anotado tem decisão própria
([0016](../decisoes/0016-mudanca-de-taxonomia-com-anotacao-existente.md)), porque anotação não se
reescreve nem se converte em lote.

A arbitragem é de uma terceira pessoa, que escolhe uma das duas leituras, inteira, ou diz que o item
não é decidível, e registra o motivo. Não apaga as duas anotações originais: elas e a resolução
ficam. São as duas que produziram a medida, que não muda com a resolução, e é nelas que está a
evidência de onde a taxonomia é ambígua.

## Guardar a medição, e deixá-la refazível

Recalcular dá o número de hoje; guardar dá a série, e é a série que diz se a qualidade melhorou
depois de uma mudança na taxonomia ou no treinamento de quem anota.

Guardar não basta. Toda métrica que acompanha um dataset precisa ser refazível por quem o recebe, a
partir do que está no artefato ([requisito 016](../requisitos/016-metricas-recalculaveis.md)).
Métrica que o artefato não permita recalcular não é publicada — é afirmação, e quem recebe só
poderia acreditar.
