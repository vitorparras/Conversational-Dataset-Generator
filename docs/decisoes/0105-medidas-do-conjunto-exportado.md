# 0105 — O conjunto publica toda medida que os arquivos dele sustentam

> Decisão vigente. 2026-12-26.

## Contexto

O requisito [016](../requisitos/016-metricas-recalculaveis.md) só deixa publicar o que se recalcula
com o que está no conjunto. O conjunto não é a campanha inteira: item esvaziado ou de condição mais
restrita fica fora, e o não decidível sai sem o texto
([0103](0103-nao-decidivel-sai-so-pelas-leituras.md)). E uma mensagem que aparece várias vezes conta
uma vez ou todas, com números diferentes.

## Decisão

**As medidas saem calculadas só dos outros arquivos do conjunto, e a que eles não sustentam é
nomeada no manifesto, com o motivo.**

- Saem todas as que se refazem, com o denominador, inclusive as que as telas escondem quando o grupo
  é pequeno: as leituras estão no conjunto, e esconder o número não protegeria nada.
- Cada medida entre pessoas sai duas vezes, com um item por conteúdo e com todas as ocorrências, e
  diz qual das duas é. A da pessoa com ela mesma deixa fora o item de conteúdo repetido, porque ela
  pode se lembrar do outro, e diz quantos foram.
- O não decidível entra na concordância como qualquer item. A arbitragem não entra em nenhuma.
- Quando um não decidível tem o conteúdo de outro item, o conjunto diz que ele se repete, e não de
  qual. A medida com um item por conteúdo que mudaria com essa resposta não sai. As outras saem.

- As contas são as do `Core.Agreement`, e o `Core.Export` o referencia direto. É a única referência
  entre módulos que não passa por contrato, e vale enquanto o `Core.Agreement` for só conta, sem
  banco, rede, texto nem pacote.

## Alternativas recusadas

- **Mover as contas para um `Core.Agreement.Contracts`.** A
  [0055](0055-recusas-da-revisao-em-contrato-da-ingestao.md) deixa um contrato levar função pura, mas
  o módulo inteiro é conta: o contrato ficaria com tudo, e o módulo, vazio.
- **Copiar os números das telas.** Eles contam itens que não estão no conjunto, e ninguém de fora
  chegaria a eles.
- **Apontar o item que o não decidível repete.** Entregaria por referência o texto que a 0103 deixa
  fora.
- **Publicar uma contagem só.** Quem recebe não saberia o quanto a repetição pesa no número.
- **Calar a medida que não se refaz.** A ausência pareceria esquecimento.

## Consequências

- Quem recebe refaz cada número com a [065](../operacao/065-formato-cdg-dataset-1.md).
- **Piora:** o número do conjunto pode ser diferente do da tela, e o leitor precisa saber por quê. O
  próprio arquivo diz.
- **Piora:** um não decidível repetido pode tirar do conjunto a concordância geral com um item por
  conteúdo. A de todas as ocorrências continua.
- A medida sem as sugestões aceitas e a da fronteira do trecho não saem: os arquivos não trazem se a
  pessoa aceitou a sugestão, nem o trecho anotado.

## O que reabre esta decisão

- O `Core.Agreement` precisar de banco, rede, texto ou pacote, ou outro módulo precisar das contas
  dele: aí elas vão para um contrato.
- Os arquivos passarem a trazer o destino de cada sugestão ou o trecho anotado.
- Uma revisão da 0103 que deixe sair o texto do não decidível.
