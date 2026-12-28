# 006 — Módulo de sanitização

> Descrição. 2026-10-04.
> Estado no código: o módulo está em `core/src/Core.Ingestion/Sanitizing`, com passos
> independentes, trilha e nova execução. Ver a [sanitização](../roadmap/004-sanitizacao.md).

A sanitização faz duas coisas que parecem opostas: tira o que a política manda tirar, e não toca em
nada além disso. A dificuldade é que remover ruído e remover sinal se parecem no código e não se
parecem no resultado.

Garante que o texto que segue adiante não contém o que deveria ter saído, nem partido por caractere
invisível ou separador incomum — partir não é esconder
([requisito 004](../requisitos/004-sanitizacao-sem-residuo.md)). Sai o que identifica sem carregar
relação analítica, e sai credencial ou segredo sempre; o que fica e o que vai para pseudônimo é a
política que decide, não este módulo — ver [privacidade](../privacidade/).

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

## O endereço eletrônico que fica

O endereço é achado pela forma: algo antes da arroba e, depois dela, um domínio com ponto, cujo
final tem duas letras ou mais, com ou sem algarismos depois delas. O passo só tira o que sabe onde
termina, e as formas abaixo ficam no texto. **A auditoria de resíduo as acusa**, por uma regra só
dela: algo, uma arroba e, antes de qualquer espaço, um ponto seguido de letra ou algarismo
([0110](../decisoes/0110-auditoria-acusa-o-endereco-que-fica.md)):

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

Com data colada, só ela sai, e o endereço que fica também é acusado: "zqx!@exemplo.invalid7mar2024"
fica "zqx!@exemplo.invalid[data]".

**O endereço sai inteiro também quando um sinal o parte**, porque o pedaço sem arroba não seria
acusado:

- antes da arroba, com um de ``! # $ & ' * / = ? ^ ` { | } ~`` ou com os apóstrofos "’" e "´" entre
  duas palavras: "zqx'zqw@exemplo.invalid" vira "[contato]". O sinal em volta do endereço fica;
- no domínio que já tem um final e continua, com "_" ou qualquer traço no meio:
  "zqx@sub.exemplo_zqx.invalid" vira "[contato]". O que segue sem outro ponto fica, como em
  "[contato]_zqx";
- no domínio de três partes ou mais com algo colado ao final, de que saem as letras:
  "zqx@exemplo.zqx.invalid2x" vira "[contato]2x".

**O custo é a palavra comum colada a um contato, que sai com ele:** "valeu!zqx@exemplo.invalid" vira
"[contato]", "12/03/zqx@exemplo.invalid" perde a data e "zqx@exemplo.invalid.segunda-feira" vira
"[contato]-feira". Nos 106 textos comuns da 0110 nada mais saiu, mas nenhum deles tem essa forma. Em
32 escritos para ela, 31 perderam um pedaço, sempre junto de um contato ou de uma menção que já
saía. Não é frequência em conversa real.

**Estas passam sem aviso:**

- a arroba ou o ponto por extenso ou trocado por outra escrita, como em "zqx arroba exemplo ponto
  invalid" e "zqx(at)exemplo.invalid";
- o endereço com espaço ou quebra de linha junto da arroba ou do ponto, ou no meio do domínio antes
  do ponto, como em "zqx@exem plo.invalid";
- o ponto em forma que não seja a comum nem a de largura dupla (U+FF0E), como o ideográfico em
  "zqx@exemplo。invalid";
- o domínio sem ponto, ou com sinal logo depois do único ponto, como em "zqx@exemplo.-invalid";
- o pedaço de um endereço que o passo tira só em parte, porque o que sobra não tem arroba e ponto:
  com sinal fora da lista acima antes da arroba, "zqx)zqw@exemplo.invalid" fica "zqx)[contato]"; com
  sinal que não seja "_" nem traço depois de um domínio completo, "zqx@exemplo.zqx&zqx.invalid" fica
  "[contato]&zqx.invalid"; com dois pontos seguidos ali, que se leem como reticências,
  "zqx@exemplo.zqx..zqx.invalid" fica "[contato]..zqx.invalid"; com final que não começa por duas
  letras, "zqx@exemplo.zqx.c0m" fica "[contato].c0m"; e com duas arrobas, "zqx@zqw@exemplo.invalid"
  fica "zqx@[contato]".

O contato acusado barra a produção inteira, e a conferência nomeia o item sem mostrar o trecho.
Enquanto a produção não aceita liberar um trecho, a saída é relatar: o relato confirmado o troca por
um marcador. **Texto comum com cara de endereço também é acusado**, como o preço "3@8.50", a versão
"zqx@1.0.rc1", a sala "sala@bloco.b2" e "tod@s" colado a reticências. Em 106 textos comuns
fabricados para provocar esse engano, a regra acusou 86: 46 de 64 num conjunto e 40 de 42 no outro.
Não é frequência em conversa real.

O nome do modelo de linguagem, "pt_core_news_md@3.8.0", tem essa forma. Ele só está no manifesto, o
arquivo de descrição do conjunto, que ainda não é escrito nem auditado em produção; quem passar a
auditá-lo leva a exceção que a 0110 descreve.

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
em "zqx@exemplo.invalid212/03", vale a data mais longa que o texto forma, "12/03". Três formas
deixam pedaço da data no texto, sem aviso:

- o mês por nome depois do ponto, que se lê como final do domínio: "zqx@exemplo.invalid.jan-24" vira
  "[contato]-24";
- o algarismo a mais antes de data com traço ou ponto: "zqx@exemplo.invalid212-03" vira
  "[contato]212-03";
- a data colada que se estende por mais de 32 caracteres, contados os invisíveis.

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
