# 0086 — O que a camada de cliente faz, com o cookie do último envio do rascunho

> Decisão substituída por [0087](0087-rascunho-por-nivel.md) quanto ao rascunho único da pessoa no
> item, e por [0112](0112-pagina-que-se-atualiza-sozinha.md) quanto à lista do que a camada faz.
> 2026-12-17. Substitui a 0084.

## Contexto

A página recarregada pode ser pedida antes de o último envio do rascunho chegar ao servidor, e abria
com as marcas antigas, sem aviso, contra o [requisito 033](../requisitos/033-rascunho-de-anotacao-sobrevive.md).
Só o navegador sabe que havia um envio a caminho.

## Decisão

**A camada de cliente faz só o que esta lista diz, onde a marcação declara, e não decide nada:**

- troca a região declarada e mantém o histórico do navegador coerente com ela;
- põe o foco onde a região declara e não deixa o cabeçalho cobri-lo;
- dispara o atalho declarado, menos em campo de texto e em controle escondido;
- recolhe o menu do cabeçalho na tela estreita;
- mostra o aviso de espera de um formulário e impede o segundo envio enquanto o primeiro não volta;
- envia em segundo plano, a cada mudança, o formulário que declara onde o rascunho é guardado;
- **escreve, ao mandar o rascunho, um cookie da pessoa e do item, de nome que não identifica nenhum
  dos dois, só com o nome do carregamento e o número do envio, sem marca dentro, e o apaga quando o
  servidor aceita esse envio ou em 10 minutos.**

O rascunho vai como está no formulário, um envio de cada vez, o último estado por último. O que a
conexão derrubou vai de novo na próxima mudança, quando ela volta ou quando a página fecha. A
gravação só sai depois que o último envio chegou; sem conexão, a página fica como está, com o aviso
que a marcação traz. Da resposta ao envio, a camada só olha se foi aceito. Ela não lê o texto que a
pessoa selecionou.

Na recarga, o servidor espera por até 2 segundos o envio que o cookie nomeia; se ele não chega, a
página abre com o aviso. O servidor confere sessão, função, domínio e atribuição, guarda só
identificador da taxonomia em vigor e junta o que cada página mudou ao que outra marcou. A gravação
que encontra marcas que a página não mostrou devolve o formulário com tudo junto e grava no segundo
envio. A do material inteiro não encerra o rascunho que ainda é de uma mensagem. O resto da
[0010](0010-tecnologia-da-interface.md) e da [0052](0052-montagem-das-telas.md) continua valendo.

## Alternativas recusadas

| Opção | Por quê |
|---|---|
| Guardar o rascunho no navegador | Fica na máquina, ao alcance de outra conta, e o prazo depende de a página ser aberta |
| Enviar a cada intervalo, ou por botão | Perde o que foi marcado desde o último envio quando a conexão cai |
| Perguntar antes de sair com envio a caminho | Interrompe a recarga, e o navegador não deixa dizer o motivo |
| Só impedir que a página antiga grave por cima | Ela continua abrindo com marcas antigas sem dizer nada |

## Consequências

Toda mudança vira um pedido e uma escrita no banco. Sem script não há rascunho até o envio. O que
piora: fora da gravação, o envio falha em silêncio, e o marcado desde o último envio aceito se perde
se a página fechar. A recarga com envio perdido demora até 2 segundos a mais e repete o aviso até
outro envio chegar ou o cookie vencer, também sem falta de marca se o servidor reiniciou. Ela espera
só o último envio, não os anteriores de outro bloco, e não avisa do que chegou e o banco recusou. A
marca que chega entre a conferência e a gravação some com o rascunho. O rascunho é um por pessoa e
item: escolher "material inteiro" numa página leva para esse nível o que outra marcou na mensagem.

## O que reabre esta decisão

Uma função fora da lista refaz esta decisão por escrito. Regra ou estado no cliente, fora o cookie
descrito aqui, reabre a 0010.
