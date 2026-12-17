# 0084 — O que a camada de cliente faz, com o envio do rascunho

> Decisão substituída por [0086](0086-cookie-do-ultimo-envio-do-rascunho.md). 2026-12-15. Substitui a 0052 e a
> 0010 quanto à lista do que a camada faz.

## Contexto

O [requisito 033](../requisitos/033-rascunho-de-anotacao-sobrevive.md) pede que o marcado e não
gravado sobreviva à conexão que cai. Só o navegador sabe o que foi marcado antes do envio, então a
camada de cliente precisa mandá-lo. A [0052](0052-montagem-das-telas.md) limita `client.js` a três
funções e manda refazer a decisão por escrito na quarta; o arquivo já faz outras, e a
[0010](0010-tecnologia-da-interface.md) lista a leitura da seleção de trecho, que ele não faz.

## Decisão

**A camada de cliente faz só o que esta lista diz, sempre onde a marcação declara, e não decide
nada:**

- troca a região declarada e mantém o histórico do navegador coerente com ela;
- põe o foco onde a região declara e não deixa o cabeçalho cobri-lo;
- dispara o atalho declarado, menos em campo de texto e em controle escondido;
- recolhe o menu do cabeçalho na tela estreita;
- mostra o aviso de espera de um formulário e impede o segundo envio enquanto o primeiro não volta;
- **envia em segundo plano, a cada mudança, o formulário que declara onde o rascunho é guardado.**

O envio do rascunho leva o formulário como está, um de cada vez, e o último estado é sempre o último
a ir. O que a conexão derrubou vai de novo na próxima mudança, quando ela volta ou quando a página
fecha. O formulário só sai para gravar depois que o último envio chegou; se a conexão o derruba, a
página fica como está, com o aviso que a marcação traz. A camada não lê o que o servidor respondeu,
não o mostra e não guarda nada depois que a página fecha. O servidor confere
sessão, função, domínio e atribuição, guarda só identificador que a taxonomia em vigor tem e devolve
o rascunho na página seguinte.

A leitura da seleção de trecho sai da lista: a camada não lê o que a pessoa selecionou no texto.

O resto da 0010 e da 0052 continua valendo, inclusive a proibição de regra de decisão no cliente.

## Alternativas recusadas

| Opção | Por quê |
|---|---|
| Guardar o rascunho no navegador | Fica na máquina, ao alcance de outra conta, e o prazo depende de a página ser aberta |
| Enviar a cada intervalo de tempo | Perde o que foi marcado desde o último envio e manda pedido sem mudança |
| Botão de guardar rascunho | Quem perde a conexão é quem não teve tempo de apertar o botão |

## Consequências

Toda mudança no formulário da anotação vira um pedido e uma escrita no banco. Sem script, o rascunho
não é guardado até o envio: o formulário funciona, e o recusado continua voltando com as marcas.

O que piora: fora da gravação, o envio falha em silêncio. Com a sessão vencida ou o servidor fora
do ar, a tela continua igual. O que o servidor recusou só vai de novo na próxima mudança, e o que
foi marcado desde o último envio aceito se perde se a página fechar antes de outro envio ser aceito.

## O que reabre esta decisão

Uma função fora da lista refaz esta decisão por escrito. Regra ou estado no cliente reabre a 0010.
