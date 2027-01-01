# 0126 — Credencial, segredo e endereço postal dependem de quem revisa e de quem anota

> Decisão vigente. 2027-01-01. Substitui a [0012](0012-pseudonimizacao-reversivel.md) só quanto à
> credencial ser removida pelo sistema.

## Contexto

A 0012 diz que a credencial é removida, sem mapa, e a
[política 001](../privacidade/001-dado-pessoal.md) manda remover também o segredo e o endereço. As
duas se leem como descrição do que o sistema faz. Ele não o faz sozinho: o limite está na
[validação](../pesquisa/010-validacao.md#o-que-não-foi-validado), e a
[#1713](https://github.com/vitorparras/Conversational-Dataset-Generator/issues/1713) pede que ele
seja resolvido ou aceito antes de dado real.

Conferido no código e com o modelo instalado, em 40 frases sintéticas com rua e número: o
reconhecimento de lugar achou o nome da rua em 34 e o número da casa em nenhuma. Não é frequência
em conversa real.

## Decisão

**Os documentos separam o que a política manda tirar do que o sistema tira sozinho, e a retirada de
credencial, segredo e endereço postal é declarada como dependente de pessoas.** O que o sistema
alcança de cada um está na
[arquitetura 006](../arquitetura/006-modulo-sanitizacao.md#credencial-segredo-e-endereço-postal).

O destino não muda: os três continuam a ser removidos, sem volta pelo mapa. Esta decisão declara o
limite e **não o aceita para dado real**.

## Alternativas recusadas

| Opção | Por quê |
|---|---|
| Deixar como está, com o limite só na validação | Quem lê a política confia numa proteção que não existe |
| Mudar o destino para o que o sistema alcança | A política rebaixada ao detector deixaria de dizer o que falta |
| Aceitar o limite aqui | A #1713 decide isso, entre aceitar e construir o reconhecimento |

## Consequências

Quem revisa o lote e quem anota sabem que esses três dependem da leitura deles.

O que piora: a política passa a ter uma parte que nenhum teste prova. A revisão é por amostra, e o
relato só alcança o que alguém leu. Até lá, o trecho fica no texto de trabalho, e a auditoria da
exportação também não tem regra para credencial, segredo nem número da casa.

O nome de rua reconhecido vira marcador e tem volta pelo mapa, o que não cumpre o destino de
remoção. A divergência fica declarada, e se resolve com a #1713.

## O que reabre esta decisão

Um reconhecimento, com teste, de qualquer um dos três, ou a decisão que aceite o limite.
