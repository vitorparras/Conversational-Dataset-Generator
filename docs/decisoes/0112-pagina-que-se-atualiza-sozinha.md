# 0112 — O que a camada de cliente faz, com a página que se atualiza sozinha

> Decisão vigente. 2026-12-28. Substitui a
> [0086](0086-cookie-do-ultimo-envio-do-rascunho.md) só quanto à lista do que a camada faz.

## Contexto

A produção de uma exportação corre no servidor e pode demorar. Quem a acompanha precisa ver em que
conferência ela está e onde parou, sem recarregar a página a cada vez. A 0086 fecha a lista do que a
camada de cliente faz, e pedir a página de novo não está nela (#628).

## Decisão

**A camada de cliente faz só o que esta lista diz, onde a marcação declara, e não decide nada:**

- troca a região declarada e mantém o histórico do navegador coerente com ela;
- põe o foco onde a região declara e não deixa o cabeçalho cobri-lo;
- dispara o atalho declarado, menos em campo de texto e em controle escondido;
- recolhe o menu do cabeçalho na tela estreita;
- mostra o aviso de espera de um formulário e impede o segundo envio enquanto o primeiro não volta;
- envia em segundo plano, a cada mudança, o formulário que declara onde o rascunho é guardado;
- escreve e apaga o cookie do último envio do rascunho, como a 0086 descreve;
- **pede de novo a própria página, a cada 5 segundos, enquanto ela traz uma região que se declara em
  acompanhamento, e troca só essa região e a frase do andamento, sem mudar o foco nem o histórico.**

O pedido novo tem três limites:

- **Só com a página à vista.** Escondida, ela não pede nada, e o tempo escondido não conta.
- **No máximo 60 pedidos por carregamento**, perto de cinco minutos à vista.
- **Só enquanto o servidor declara a região.** A resposta sem a declaração encerra os pedidos.

**A resposta que não traz a região recarrega a página**, e nada dela entra na região. É o que leva à
entrada quem teve a sessão encerrada: esse carregamento não a renova. Se o endereço voltar a trazer
a região declarada, é um carregamento novo, com a sua própria conta de 60. Falha do servidor (5xx)
não recarrega: a página fica como está, o pedido conta, e a volta seguinte pede de novo.

Cada pedido conta como atividade da sessão. Por isso há o teto: a página esquecida à vista adia
o fim por inatividade em cerca de cinco minutos por carregamento, e depois o prazo corre como em
qualquer outra. O prazo absoluto da [0029](0029-identidade-e-sessao.md) não muda.

Sem script, a página abre inteira com a situação daquele momento, e a pessoa a recarrega para ver a
seguinte. A produção não depende da página aberta.

Outra tela só usa esta função declarando a região dela, com os mesmos limites. O resto da 0086
continua valendo.

## Alternativas recusadas

| Opção | Por quê |
|---|---|
| Só recarregar à mão | Quem acompanha não sabe quando a situação mudou |
| Recarregar a página inteira de tempos em tempos | Perde o foco e a posição de quem lê, e o leitor de tela recomeça |
| Pedir sem teto | A página esquecida aberta manteria a sessão viva até o prazo absoluto |
| Conexão aberta pela qual o servidor avisa | Prende uma conexão por página para uma situação que muda poucas vezes |

## Consequências

Cada página à vista faz um pedido a cada 5 segundos, com a mesma conferência de sessão, função e
domínio de qualquer outro. O que piora: a mudança aparece com até 5 segundos de atraso, e a produção
que passa de cinco minutos exige recarregar. A frase que promete a atualização vem do servidor e
aparece também a quem está sem script.

## O que reabre esta decisão

Uma função fora da lista refaz esta decisão por escrito. Regra ou estado no cliente, fora o cookie
da 0086, reabre a [0010](0010-tecnologia-da-interface.md).
