# 006 — Módulo de sanitização

> Descrição. 2026-10-04.
> Estado no código: o módulo está em `core/src/Core.Ingestion/Sanitizing`, com passos
> independentes, trilha e nova execução. Ver a [sanitização](../roadmap/004-sanitizacao.md).

A sanitização faz duas coisas que parecem opostas: tira o que a política manda tirar, e não toca em
nada além disso. A dificuldade é que remover ruído e remover sinal se parecem no código e não se
parecem no resultado.

Garante que o texto que segue adiante não contém as formas que ele procura, nem partidas por
caractere invisível ou separador incomum — partir não é esconder
([requisito 004](../requisitos/004-sanitizacao-sem-residuo.md)). O que sai, o que fica e o que vai
para pseudônimo é a política que decide, não este módulo — ver [privacidade](../privacidade/). Ela
manda tirar também credencial, segredo e endereço postal, que ele
[não tira sozinho](#credencial-segredo-e-endereço-postal).

Garante, no mesmo passo, que as marcas linguísticas do original ficam: gíria, erro de grafia, caixa
alta, pontuação expressiva, emoji, mistura de línguas
([requisito 005](../requisitos/005-sanitizacao-preserva-o-sinal.md)). Não é delicadeza com o texto;
é o objeto de estudo. Quando as duas garantias se encontram no mesmo trecho, a remoção ganha, e a
perda de sinal é consequência aceita.

Consome o material lido pela ingestão e os destinos que ela atribuiu a cada trecho detectado.
Produz o mesmo material com o texto sanitizado, e o registro do que cada passo alterou. Fala com a
pseudonimização, que recebe o resultado, e com a custódia — não com o serviço de linguagem: o
reconhecimento já aconteceu.

## Passos independentes

Cada normalização é um passo de escopo estreito, que declara o que altera e não altera mais nada. A
razão é prática: quando um passo corrige codificação e de passagem uniformiza pontuação, não há como
saber qual dos dois efeitos produziu uma diferença inesperada no texto.

A ordem entre passos importa e é declarada. Reordená-los é mudança de comportamento, não arrumação.

## Credencial, segredo e endereço postal

A política manda remover os três, e a retirada depende de pessoas
([0126](../decisoes/0126-o-que-a-sanitizacao-tira-sozinha.md)). O limite do reconhecimento está na
[validação](../pesquisa/010-validacao.md#o-que-não-foi-validado).

| O quê | O que o sistema faz sozinho | O que depende de pessoas |
|---|---|---|
| Credencial e segredo | Nada os procura | Tudo |
| CEP | Sai como `[documento]`, pela regra do número de oito algarismos ou mais | O que não tiver essa forma |
| Nome de rua | Se o reconhecimento o achar como nome, vira marcador, com volta pelo mapa; se o achar sem o ler como nome próprio, sai como `[dado]` | O que ele não achar |
| Número da casa e complemento | Nada os procura | Tudo |

O CEP está em `IdentifierLimitTests`; o destino do lugar achado, em `DestinationPolicyTests`. Parte
de uma credencial pode sair por coincidir com outra forma, ou virar marcador por parecer nome: não
é reconhecimento, e o resto fica.

**Quem revisa o lote** reprova o lote inteiro ao achar um deles na amostra
([035](../requisitos/035-revisao-do-lote-por-amostra.md)). **Quem anota** relata a frase, e
credencial e segredo têm motivo próprio no relato. Confirmado pela Curadoria, o relato troca o
trecho por um marcador no texto pseudonimizado e não guarda o valor no mapa; o bruto e o
sanitizado, cifrados, continuam a tê-lo.

## O endereço eletrônico que fica

O endereço é achado pela forma: algo antes da arroba e, depois dela, um domínio com ponto, cujo
final tem duas letras ou mais, com ou sem algarismos depois delas. O passo só tira o que sabe onde
termina, e as formas abaixo ficam no texto. **A auditoria de resíduo acusa só parte delas**, por uma
regra estreita que a [0119](../decisoes/0119-auditoria-acusa-pela-regra-estreita.md) descreve; o que
passa está na lista mais abaixo:

- o final com letra, "º" ou "ª" depois do algarismo ou do traço, quando os dois não formam hora,
  preço ou medida que os detectores de data e de número leem, como em "zqx@exemplo.invalid2x",
  "zqx@exemplo.invalid2-zqx" e "zqx@exemplo.invalid7mar2024"; neste só a data sai;
- pela mesma razão, a unidade que eles não leem, como em "zqx@exemplo.invalid220V", e o número de
  oito algarismos ou mais colado à unidade, somadas as duas pontas de uma faixa com o traço comum,
  como em "zqx@exemplo.invalid12345678kg" e "zqx@exemplo.invalid98765-4321kg";
- o domínio com "_", como em "zqx@exemplo_zqx.invalid", ou com traço que não seja o comum;
- o domínio seguido de algarismo quando a primeira parte dele é só número, só "v" ou "v" e número,
  como em "zqx@1.0.rc1", que é como se escreve uma versão;
- o domínio com dois pontos seguidos ou começado por ponto, como em "zqx@exemplo..invalid";
- o endereço com outro sinal logo antes da arroba, como em "zqx!@exemplo.invalid";
- o final que não começa por duas letras, como em "zqx@exemplo.c0m".

Com data ou número que um passo tira, o endereço sai inteiro ou fica inteiro, como diz
[a regra mais abaixo](#a-remoção-e-a-troca-não-deixam-pedaço-de-endereço).

**O endereço sai inteiro também quando um sinal o parte**, porque o pedaço sem arroba não seria
acusado:

- antes da arroba, com "&" ou apóstrofo ("'", "’" ou "´") entre duas palavras:
  "zqx'zqw@exemplo.invalid" vira "[contato]". O sinal em volta do endereço fica. Os outros sinais
  que o padrão aceita separam, porque o texto comum cola com eles palavra, data e nome a um contato;
- no domínio que já tem um final e continua, com "_", qualquer traço ou outro sinal fora do ASCII no
  meio, inclusive o ponto ideográfico: "zqx@sub.exemplo_zqx.invalid" vira "[contato]". O que segue
  sem outro ponto fica, como em "[contato]_zqx";
- no final escrito na forma codificada, que começa por "xn--", ou com vogal combinada de outra
  escrita: "zqx@exemplo.zqx.xn--zqx" vira "[contato]";
- no domínio numérico entre colchetes, como em "zqx@[192.0.2.1]", que vira "[contato]";
- no domínio de três partes ou mais com algo colado ao final, de que saem as letras:
  "zqx@exemplo.zqx.invalid2x" vira "[contato]2x".

**O custo é a palavra comum colada a um contato, que sai com ele:** "p'zqx@exemplo.invalid" vira
"[contato]" e "zqx@exemplo.invalid.segunda-feira" vira "[contato]-feira". Nos 106 textos comuns da
0119 nada mais saiu, mas nenhum deles tem palavra colada assim; os 72 endereços deles também ficaram
como antes. Em 40 textos comuns escritos para a palavra colada por sinal, 16 perderam um pedaço,
sempre junto de um contato ou de uma menção que já saía. Não é frequência em conversa real.

**A data e o nome colados por esses sinais saem só em parte**. O que sobra da data passa sem aviso;
o que sobra do nome, a conferência da exportação acha quando ele está no mapa da conversa:

- a data, antes da arroba: "12 de março&zqx@exemplo.invalid" fica "12 de [contato]";
- o nome de duas palavras, antes da arroba: "Zqx Zqw&zqk@exemplo.invalid" fica "Zqx [contato]", e o
  mesmo com traço, ponto, "_", "+" ou "%", que fazem parte do endereço;
- o nome depois do domínio: "zqx@exemplo.invalid.Zqx-Zqw" fica "[contato]-Zqw", e
  "zqx@exemplo.invalid_zqk.Zqx Zqw" fica "[contato] Zqw", também com travessão ou outro sinal fora
  do ASCII no lugar do traço ou do "_".

O nome que a entrada reconheceu naquela mensagem sai inteiro com o endereço. O risco é o que ela não
reconheceu ali. Se outra mensagem da conversa pôs o nome no mapa, a conferência da exportação
bloqueia o que ficou dele logo antes de "[contato]", sem a última palavra, ou logo depois, sem a
primeira
([010](010-modulo-exportacao.md#a-auditoria-lê-o-que-sairia)); se nenhuma pôs, o que sobra passa.
Colado antes do endereço por sinal que não faz parte dele, como em "Zqx Zqw/zqx@exemplo.invalid", o
nome fica inteiro, e ela o acha.

O telefone sai inteiro, mas com o endereço, sob um marcador só: "11 98765-4321&zqx@exemplo.invalid"
fica "[contato]". A data com o mês por nome depois de "_" ou de traço perde o dia e o mês:
"zqx@exemplo.invalid_12.mar.1980" fica "[contato].1980", e a auditoria acusa o ano.

**Estas passam sem aviso.** Primeiro, as 38 formas dos 72 endereços do conjunto de teste que a regra
não acusa, cada uma fixada em teste, como ficam depois da limpeza:

| Grupo | Formas |
|---|---|
| Número no início do domínio, com "zqx@" antes (8) | `123.invalid2x`, `360.invalid-zqx`, `v2.invalid2x`, `192.0.2.1`, `24.invalid14`, `v8.invalid220V`, `99.exemplo.invalid2-zqx`, `1.invalid2mais` |
| Pontos seguidos ou no começo do domínio, com "zqx@" antes (8) | `exemplo..invalid`, `zqx..exemplo.invalid`, `exemplo...invalid`, `..exemplo.invalid`, `exemplo..invalid2x`, `exemplo..invalid,`, `.exemplo.invalid`, e `zqx.zqx@exemplo..invalid` inteiro |
| Outro sinal antes da arroba (8) | `zqx!@exemplo.invalid`, `zqx#@exemplo.invalid`, `(zqx)@exemplo.invalid`, `"zqx"@exemplo.invalid`, `zqx*@exemplo.invalid`, `zqx'@exemplo.invalid`, `zqx~@exemplo.invalid2x`, `zqx$@exemplo.invalid` |
| Final que não começa por duas letras (6) | `zqx@exemplo.c0m`, `zqx@exemplo.1nvalid`, `zqx@exemplo.x2`, `zqx@exemplo.i`, `zqx@exemplo.n3t`, `zqx@exemplo.i14h30` |
| Outro traço ou outro ponto no domínio (4) | `zqx@exemplo–zqx.invalid`, `zqx@zqx—exemplo.invalid`, `zqx@exemplo‐zqx.invalid2x`, `zqx@exemplo。invalid` |
| Uma dessas formas, com data colada (4) | `zqx!@exemplo.invalid[data]`, `zqx#@exemplo.invalid[data]`, `zqx@exemplo..invalid[data]`, `zqx@exemplo–zqx.invalid[data]` |

Além delas:

- a arroba ou o ponto por extenso ou trocado por outra escrita, como em "zqx arroba exemplo ponto
  invalid" e "zqx(at)exemplo.invalid";
- o endereço com espaço ou quebra de linha junto da arroba ou do ponto, ou no meio do domínio antes
  do ponto, como em "zqx@exem plo.invalid";
- o ponto em forma que não seja a comum nem a de largura dupla (U+FF0E), como o ideográfico em
  "zqx@exemplo。invalid";
- o domínio sem ponto, como em "zqx@exemplo", ou com sinal logo depois do único ponto, como em
  "zqx@exemplo.-invalid";
- o domínio com outro sinal antes do primeiro ponto, como em "zqx@exemplo·zqx.invalid" e
  "zqx@exemplo/zqx.invalid";
- a vogal combinada de outra escrita logo antes da arroba, ou no domínio antes que uma parte
  depois do primeiro ponto comece por duas letras, quando a limpeza não tira o endereço;
- o pedaço de um texto que o passo tira só em parte, porque o que sobra não tem arroba e ponto.
  **Quatro formas a gramática aceita** ([RFC 5322](https://www.rfc-editor.org/rfc/rfc5322), 2008, e
  [RFC 6531](https://www.rfc-editor.org/rfc/rfc6531), 2012): antes da arroba, um de
  ``! # $ * / = ? ^ ` { | } ~`` ou outro sinal visível fora do ASCII, como "·", em que
  "zqx/zqw@exemplo.invalid" fica "zqx/[contato]"; o final que não começa por duas letras, em que
  "zqx@exemplo.zqx.c0m" fica "[contato].c0m" e "zqx@exemplo.zqx.c" fica "[contato].c"; o espaço que
  não quebra linha (U+00A0) antes da arroba, que se lê como espaço comum; e o domínio numérico
  depois de aspas ou de outro sinal colado à arroba, em que o número de oito algarismos ou mais sai
  como documento e deixa o resto. O da sexta versão, nesse lugar, fica inteiro e também passa.
  **Quatro não são endereço válido**, nem no padrão internacional, a não ser que a parte antes da
  última arroba esteja entre aspas: com sinal do ASCII que o padrão não aceita antes da arroba,
  "zqx)zqw@exemplo.invalid" fica "zqx)[contato]"; com sinal do ASCII depois de um domínio completo,
  "zqx@exemplo.zqx&zqx.invalid" fica "[contato]&zqx.invalid"; com dois pontos seguidos ali,
  "zqx@exemplo.zqx..zqx.invalid" fica "[contato]..zqx.invalid"; e com duas arrobas,
  "zqx@zqw@exemplo.invalid" fica "zqx@[contato]" e "@zqw'zqx@exemplo.invalid" fica "@zqw'[contato]".

O endereço entre aspas com domínio de nome, como em `"zqx)zqw"@exemplo.invalid`, fica com a arroba e
também passa, porque a aspa antes dela está fora da regra.

### A remoção e a troca não deixam pedaço de endereço

**A regra:** o que um passo tira só deixa o resto do endereço quando o resto ainda é o endereço
todo, com a arroba. Endereço, aqui, é todo o trecho entre espaços que tem letra ou algarismo antes
da arroba e, depois dela, um ponto seguido de letra ou algarismo, ou o marcador que um passo já pôs
ali. As 38 formas da tabela entram. É mais larga que a regra da auditoria: a auditoria barra a
exportação, e esta só age onde já ia entrar um marcador.

- **Trecho reconhecido ou relatado, a remover ou a trocar, que toca o endereço:** leva o endereço
  inteiro, sob um marcador só, na entrada, no reprocessamento e no relato confirmado. O
  reconhecimento, ou a pessoa que relata, pode marcar só um pedaço dele.
- **Número ou data que toca um trecho reconhecido no endereço:** leva o endereço inteiro, seja qual
  for o destino do trecho.
- **Número ou data no começo ou no meio, ou que contém a arroba, sem trecho reconhecido:** também
  leva o endereço inteiro, mesmo com outra arroba colada antes ou depois.
- **A ponta final:** quando depois do número ou da data não há letra nem algarismo, e a arroba fica,
  sai só ele, e o endereço que resta é acusado ou passa como se ele não estivesse ali.
  "zqx@exemplo_zqx.invalid7mar2024" fica "zqx@exemplo_zqx.invalid[data]", que é acusado, e
  "zqx!@exemplo.invalid7mar2024" fica "zqx!@exemplo.invalid[data]", que passa.
- **A exceção:** o endereço que o passo de identificadores acha pela forma sai só até onde o passo o
  lê, mesmo com trecho reconhecido em cima. A vírgula e a palavra coladas ficam, porque não se
  distinguem do texto comum: "zqx@exemplo.invalid, ok" fica "[contato], ok". Por isso ficam também
  os pedaços das formas que o passo tira só em parte, na lista acima, como "zqx/[contato]" e
  "[contato].c0m".

A data que o passo lê só em parte também leva o endereço inteiro: de
"zqx@exemplo_zqx.invalid12mar24" sobrava o endereço com "[data]24", e agora sai tudo. Por isso, dos
72 endereços dos conjuntos da auditoria, ela hoje acusa 33, e não os 34 medidos na
[0119](../decisoes/0119-auditoria-acusa-pela-regra-estreita.md); a lista das 38 formas não mudou.

**O que se perde:** texto comum ou link colado com arroba, ponto e data ou número pode sair inteiro,
mesmo sem ser endereço, e o que saiu não volta do texto sanitizado:

- "aula" colada a "@3.mar-abr, confere" deixa só "[data] confere";
- "tod@s.98765-4321,ligue já" fica "[contato] já";
- "https://exemplo.invalid/@zqx/2024-05-12/texto.html ok" fica "[data] ok".

O que mais decorre da regra:

- fora da exceção, o que está colado ao endereço sem espaço sai com ele, seja sinal, palavra ou
  outro endereço: "zqx@exemplo_zqx.invalid,zqw@exemplo_zqx.invalid" vira um marcador só. No relato,
  isso inclui um marcador antigo colado ao endereço, que sai do texto e continua no mapa;
- duas marcas ou mais no mesmo endereço dão um marcador só: o da remoção, quando uma delas é a
  remover, e a troca da outra deixa de existir; sem remoção, o da que começa primeiro;
- a menção sem nada antes da arroba, como "@zqx" e "@zqx.zqw", sai só no pedaço marcado, para a
  mesma pessoa não ter dois marcadores;
- o ponto que só fecha a frase não faz domínio: em "zqx@casa.", com "zqx" marcado, fica "@casa.".

O mapa guarda o trecho inteiro que a troca tirou, a não ser no relato, que não muda o mapa. No texto
que já entrou, o reprocessamento refaz a remoção com esta regra. A troca
([007](007-modulo-pseudonimizacao.md)) só é refeita quando ele muda o texto sanitizado, e então
mantém o marcador que tinha; quando não muda, o texto trocado fica como estava, com o pedaço que uma
troca antiga tenha deixado. O pedido de reprocessamento só toma item de lote aceito: o de lote ainda
aberto mantém a versão antiga e entra, depois do aceite, quando alguém confirma de novo: no pedido
que já está aberto para a mesma versão ou, sem ele, num pedido novo.

O contato acusado barra a produção inteira, e a conferência nomeia o item sem mostrar o trecho.
O relato confirmado o troca por um marcador; o que não é dado pessoal, quem aprovou o pedido libera
a partir da tela da produção, um por vez ([010](010-modulo-exportacao.md)). **Algum texto comum
também é acusado**, quando a palavra depois do ponto começa por duas letras e segue com traço ou
algarismo, como em "tod@s" colado a ".guarda-chuva" e "tela@1x.png2x". Em 106 textos comuns
fabricados para provocar esse engano, a regra acusou 14 de 64 num conjunto e nenhum de 42 no outro.
Não é frequência em conversa real. O preço "3@8.50", a versão "zqx@1.0.rc1" e o nome do modelo de
linguagem, "pt_core_news_md@3.8.0", não são acusados.

O algarismo colado às letras do final faz parte do endereço, a não ser que comece uma data, uma
hora, um preço, uma medida ou uma fração: "zqx@exemplo.invalid14:30" vira "[contato]14:30",
"zqx@exemplo.invalid14h30" vira "[contato]14h30", "zqx@exemplo.invalid14-16h" vira "[contato]14-16h"
e "zqx@exemplo.invalid50 reais" vira "[contato]50 reais". Sem unidade conhecida depois dele, o
algarismo sai junto: "zqx@exemplo.invalid2 pessoas" vira "[contato] pessoas". Na faixa com o traço
comum, os dois ficam: "zqx@exemplo.invalid14-16 pessoas" vira "[contato]14-16 pessoas". O número de
oito algarismos ou mais sai junto também antes de unidade separada por espaço e antes de dois
pontos, vírgula ou barra. Na faixa de oito ou mais com traço que não seja o comum, sai só a primeira
ponta: "zqx@exemplo.invalid98765–4321kg" vira "[contato]–4321kg". A hora e a unidade que só o
detector de data lê são achadas até 32 caracteres depois do número, contados os invisíveis. O ponto
seguido de letras continua o domínio, e o que vem antes delas sai junto:
"zqx@exemplo.invalid14h30.zqx" vira "[contato]" e
"zqx@exemplo.invalid.custa5kg" vira "[contato]5kg". O algarismo depois de ponto ou traço fica:
"zqx@exemplo.invalid.2 pessoas" vira "[contato].2 pessoas" e "zqx@exemplo.invalid-14h30" vira
"[contato]-14h30". A data de algarismos colada, como em "zqx@exemplo.invalid12/03" e
"zqx@exemplo.invalid.12/03", sai inteira pelo passo dela. Com algarismo a mais antes da barra, como
em "zqx@exemplo.invalid212/03", vale a data mais longa que o texto forma, "12/03". Quatro formas
deixam pedaço da data no texto, sem aviso:

- o mês por nome depois do ponto, que se lê como final do domínio: "zqx@exemplo.invalid.jan-24" vira
  "[contato]-24";
- o algarismo a mais antes de data com traço ou ponto: "zqx@exemplo.invalid212-03" vira
  "[contato]212-03";
- a data colada ao final codificado, cujos algarismos podem ser dele: "zqx@exemplo.xn--zqx12/03"
  vira "[contato]/03";
- a data colada que se estende por mais de 32 caracteres, contados os invisíveis.

O algarismo circulado ou sobrescrito depois da moeda conta como algarismo.

O que tem a forma de endereço sai mesmo sem ser um, como o nome de arquivo ou de pacote escrito
depois da arroba, em "zqx@foto.mp3" e "zqx@zqx.rc1".

## Auditável, não confiável

O texto bruto, cifrado, continua disponível para conferência. Toda alteração feita aqui é
verificável contra o original, e é esse par — bruto e sanitizado — que torna a etapa auditável em
vez de confiável ([0003](../decisoes/0003-cifra-em-repouso.md)).

Sanitizar duas vezes dá o mesmo resultado que sanitizar uma vez, e é o que permite reprocessar sem
que o texto derive a cada passagem. As exceções conhecidas são o identificador colado a outro trecho
e o texto que chega ao teto de leitura das datas, em que a segunda vez pode remover mais
([0101](../decisoes/0101-data-escrita-vira-marcador.md)). Reprocessar, porém, exige que o original
ainda esteja recuperável: sem ele o sistema recusa, em vez de trabalhar sobre texto já alterado
([requisito 002](../requisitos/002-origem-preservada-e-rastreavel.md)).

## Os dois invariantes

Remover sem resíduo e preservar o sinal são afirmações sobre todo texto possível, não sobre os
textos que alguém pensou em testar, e por isso se verificam por propriedade
([0007](../decisoes/0007-garantia-de-qualidade.md)).

O que sai daqui ainda tem nome próprio, alcunha e nome de organização. Eles não são removidos: são
trocados por pseudônimo na etapa seguinte, porque é a relação entre as pessoas que a análise precisa
— ver [pseudonimização](007-modulo-pseudonimizacao.md).
