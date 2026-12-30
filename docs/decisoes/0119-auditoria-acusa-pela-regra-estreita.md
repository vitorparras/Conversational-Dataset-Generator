# 0119 — A auditoria acusa o endereço eletrônico por uma regra estreita

> Decisão vigente. 2026-12-30. Substitui a [0110](0110-auditoria-acusa-o-endereco-que-fica.md).
> Vale para a auditoria de resíduo da exportação. A sanitização não muda.

## Contexto

A 0110 fez a auditoria acusar tudo o que tem cara de endereço eletrônico. Isso acusa 71 dos 72
endereços do conjunto de teste e, por engano, 86 dos 106 textos comuns: preço, versão, sala, menção
e "tod@s" colado a reticências. Cada acusação barra a produção inteira, e quem aprovou libera uma
por vez ([0113](0113-quem-aprovou-libera-o-trecho-acusado.md)). Quem libera texto comum muitas vezes
aprende a liberar sem ler.

## Decisão

**A auditoria acusa como contato a arroba que vem depois de letra, algarismo ou um de "._%+-" e
antes de um domínio com ponto**, em que:

- a primeira parte não é só número nem "v" e número;
- as partes têm só letra, algarismo, "_" e traço comum, com um ponto entre elas;
- alguma parte depois da primeira começa por duas letras.

Valem a arroba e o ponto comuns e os de largura dupla, a arroba pequena (U+FE6B) e o caractere
invisível no meio. O achado continua a ser o trecho inteiro entre espaços. A regra só acusa: não
tira nada do texto. É a regra estreita da 0110, sem nenhuma das três formas somadas a ela.

## Medição

Os mesmos dois conjuntos da 0110, em `core/tests/fixtures/audit/`, contados de novo sobre o texto
que a limpeza deixa hoje. São textos escritos por nós, e não frequência em conversa real.

| Textos | Quantos | A regra da 0110 | Esta regra |
|---|---|---|---|
| Comuns do primeiro conjunto, por engano | 64 | 46 | 14 |
| Comuns escritos depois, por engano | 42 | 40 | 0 |
| Endereços | 72 | 71 | 34 |

**Estes 38 endereços do conjunto passam sem aviso.** Só o do ponto ideográfico já passava. Um teste
fixa a lista: uma forma a mais ou a menos reprova.

| Grupo | Formas |
|---|---|
| Número no início do domínio, com "zqx@" antes (8) | `123.invalid2x`, `360.invalid-zqx`, `v2.invalid2x`, `192.0.2.1`, `24.invalid14`, `v8.invalid220V`, `99.exemplo.invalid2-zqx`, `1.invalid2mais` |
| Pontos seguidos ou no começo do domínio, com "zqx@" antes (8) | `exemplo..invalid`, `zqx..exemplo.invalid`, `exemplo...invalid`, `..exemplo.invalid`, `exemplo..invalid2x`, `exemplo..invalid,`, `.exemplo.invalid`, e `zqx.zqx@exemplo..invalid` inteiro |
| Outro sinal antes da arroba (8) | `zqx!@exemplo.invalid`, `zqx#@exemplo.invalid`, `(zqx)@exemplo.invalid`, `"zqx"@exemplo.invalid`, `zqx*@exemplo.invalid`, `zqx'@exemplo.invalid`, `zqx~@exemplo.invalid2x`, `zqx$@exemplo.invalid` |
| Final que não começa por duas letras (6) | `zqx@exemplo.c0m`, `zqx@exemplo.1nvalid`, `zqx@exemplo.x2`, `zqx@exemplo.i`, `zqx@exemplo.n3t`, `zqx@exemplo.i14h30` |
| Outro traço ou outro ponto no domínio (4) | `zqx@exemplo–zqx.invalid`, `zqx@zqx—exemplo.invalid`, `zqx@exemplo‐zqx.invalid2x`, `zqx@exemplo。invalid` |
| Uma dessas formas, com data colada (4) | `zqx!@exemplo.invalid[data]`, `zqx#@exemplo.invalid[data]`, `zqx@exemplo..invalid[data]`, `zqx@exemplo–zqx.invalid[data]` |

O engano que resta são 14 textos em que a palavra depois do ponto começa por duas letras e segue com
traço ou algarismo, como "tod@s" colado a ".guarda-chuva", "zqx@beta.rc1-x" e "tela@1x.png2x".

## Alternativas recusadas

| Opção | Por quê |
|---|---|
| Manter a regra da 0110 | Barra a produção por 86 dos 106 textos comuns do conjunto |
| Somar uma das três formas | Cada uma traz de volta de 12 a 15 enganos nos 42 textos escritos depois, pela medição da 0110 |
| Não acusar e só declarar | Os 34 que a regra acusa sairiam sem que ninguém soubesse |
| Mudar a limpeza | Ela não sabe onde o endereço termina, e o engano dela apaga texto |

## Consequências

- **Piora:** endereço nas formas da tabela sai no conjunto exportado sem aviso, e não volta depois
  da entrega. A auditoria não prova que não há endereço no conjunto. Passa também o endereço entre
  aspas, como `"zqx)zqw"@exemplo.invalid`. A [006](../arquitetura/006-modulo-sanitizacao.md) reúne
  as formas conhecidas que passam.
- Deixam de barrar textos como o preço "3@8.50", a versão "zqx@1.0.rc1", a sala "sala@bloco.b2" e a
  menção "valeu!@zqx.oficial".
- O modelo de linguagem, "pt_core_news_md@3.8.0", não tem a forma que a regra acusa. A exceção do
  campo "modelo" do manifesto sai: o modelo passa em qualquer lugar, e um endereço nesse campo barra
  como nos outros. "zqx@192.0.2.1" passa, ali também.
- Documento, telefone, nome e data são achados como antes.

## O que reabre esta decisão

- Endereço achado num conjunto exportado, em forma que a regra não acusa.
- Frequência em conversa real que mostre outro equilíbrio entre o que escapa e o que barra por
  engano.
