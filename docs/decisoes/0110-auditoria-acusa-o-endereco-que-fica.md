# 0110 — A auditoria acusa tudo o que tem cara de endereço eletrônico

> Decisão substituída por [0119](0119-auditoria-acusa-pela-regra-estreita.md). 2026-12-28. Vale para
> a auditoria de resíduo da exportação. A sanitização não muda.

## Contexto

A auditoria usava só os detectores da sanitização. O endereço eletrônico que o passo deixa, por não
saber onde ele termina, como "zqx@exemplo.invalid2x", ficava no texto sem aviso (#1638). A
[006](../arquitetura/006-modulo-sanitizacao.md) lista essas formas.

O contato achado barra a produção inteira ([015](../requisitos/015-exportacao-sem-identidade.md)), e
em conversa a arroba também escreve preço, versão, lugar, menção e a vogal de "tod@s". A regra que
não perde endereço acusa também esses textos, e a que não os acusa perde endereço.

## Decisão

**A auditoria acusa como contato todo trecho sem espaço em que há algo, uma arroba e, depois dela,
um ponto seguido de letra ou algarismo.** Valem a arroba e o ponto comuns e os de largura dupla, a
arroba pequena (U+FE6B) e o caractere invisível no meio. O achado é o trecho inteiro.

O endereço que escapa sai no conjunto e não volta depois da entrega. O engano a mais segura a
produção, e nada sai enquanto isso. Entre os dois erros, vale o que tem volta.

A regra só acusa: não tira nada do texto, e o achado guarda a posição, nunca o trecho.

## Medição

É contagem em dois conjuntos escritos por nós, e não frequência em conversa real. Eles estão em
`core/tests/fixtures/audit/`, e cada texto diz se é endereço. Conta-se sobre o texto que a limpeza
deixa. A regra estreita é a que foi posta de lado; está descrita abaixo.

| Textos | Quantos | A regra acusa | A estreita acusaria |
|---|---|---|---|
| Comuns do primeiro conjunto, por engano | 64 | 46 | 14 |
| Comuns escritos depois, por engano | 42 | 40 | 0 |
| Endereços | 72 | 71 | 34 |

**São 86 enganos em 106 textos comuns, todos fabricados para provocar o engano:** cada um tem arroba
e quase todos têm ponto depois dela. Nos 20 que sobram, a limpeza já tirou a data ou o trecho, não
há ponto seguido de letra ou algarismo, ou não há nada antes da arroba. O número não diz quantas
mensagens reais a regra barra.

O primeiro conjunto foi escrito antes das regras, menos os oito endereços com data colada, que a
revisão pediu depois. Os 42 vieram depois da estreita, de quem conhecia as formas que ela perdia. As
bases sintéticas que já existiam não provam nada: têm um texto com arroba, um endereço que a limpeza
tira.

### A regra estreita e as formas somadas a ela

Fica guardada para rever a escolha com frequência real. Ela acusa a arroba que vem depois de letra,
algarismo ou um de "._%+-" e antes de um domínio com ponto, em que a primeira parte não é só número
nem "v" e número, as partes têm só letra, algarismo, "_" e traço comum, com um ponto entre elas, e
alguma depois da primeira começa por duas letras. Cada forma somada a ela dá:

| Forma | Endereços a mais | Enganos a mais nos 64 | Enganos nos 42 |
|---|---|---|---|
| Sinal antes da arroba, um de `! # ) " ' * ~ $` | 10 | 0 | 15 |
| Outro traço no domínio (– — ‐) | 4 | 0 | 12 |
| Pontos seguidos entre letras | 7 | 1 | 13 |
| As três | 21 | 1 | 40 |

Nenhuma forma, nem um sinal sozinho, entra sem engano: "zqx!@exemplo.invalid" se escreve como a
menção colada a "valeu!".

## Alternativas recusadas

| Opção | Por quê |
|---|---|
| A regra estreita | Deixa sair 38 dos 72 endereços do conjunto sem aviso |
| A estreita com as três formas | Deixa sair 17 dos 72 e ainda acusa 55 dos 106 textos comuns |
| Não acusar e só declarar | O endereço sairia no conjunto exportado sem que ninguém soubesse |
| Mudar a limpeza | Ela não sabe onde o endereço termina, e o engano dela apaga texto |

## Consequências

- O item acusado barra a produção, e a conferência o nomeia sem mostrar o trecho. A produção
  ainda não aceita liberar um trecho; até lá a saída é relatar, e o relato confirmado o troca por
  um marcador, mesmo quando ele é texto comum.
- Preço, versão, sala, menção colada a uma palavra e "tod@s" colado a reticências ou a
  ".segunda-feira" barram a produção.
- Do conjunto escapa um endereço, "zqx@exemplo。invalid", com o ponto ideográfico. Também passam sem
  aviso o endereço por extenso, o que tem espaço junto da arroba ou do ponto ou no meio do
  domínio, e o domínio sem ponto seguido de letra ou algarismo. A 006 os lista, e um teste fixa cada
  um.
- O modelo de linguagem é gravado como nome, arroba e versão, "pt_core_news_md@3.8.0", e tem a
  forma que a regra acusa. Ele só está no manifesto, o arquivo de descrição do conjunto, que ainda
  não é escrito nem auditado em produção. Nos outros arquivos, o que o sistema escreve sozinho não
  tem essa forma; um teste passa a regra em todos e no manifesto e fixa o modelo como único achado.
- **Quem passar a auditar o manifesto leva a exceção do modelo:** só o valor do campo "modelo"
  desse arquivo, só com a versão de exatamente três números, e só se for o modelo que o sistema
  usou. A forma sozinha não basta, porque "zqx@192.0.2.1" também é nome, arroba, números e pontos.
  O teste vai nos dois sentidos: o campo passa com a versão real, e barram o mesmo texto em outro
  campo ou em mensagem e um endereço dentro do campo, inclusive "zqx@192.0.2.1".

## O que reabre esta decisão

- Texto comum que barre a produção, quando já houver liberação, com frequência que atrapalhe quem
  libera. A medida da estreita e das formas está acima para essa conta.
- Endereço achado num conjunto exportado, em forma que a regra não acusa.
