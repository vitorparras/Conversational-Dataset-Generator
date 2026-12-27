# 0101 — A data escrita no texto vira `[data]` na sanitização

> Decisão vigente. 2026-12-26. Completa a 0020, que segue valendo para o campo da data.

## Contexto

A [0020](0020-exportacao-desloca-datas.md) desloca as datas do acervo por uma quantidade secreta. O
deslocamento alcança o campo da data, e não a data que alguém escreveu na mensagem. Quem recebe uma
mensagem com o dia escrito subtrai um do outro, acha a quantidade e recupera a data real do acervo
inteiro.

## Decisão

**Um passo da sanitização troca por `[data]` a data escrita no texto, antes da anotação.** O texto
anotado e o exportado são o mesmo.

- **Sai:** dia e mês, com ou sem ano, e mês e ano, em número ou por extenso, também partidos por
  caractere invisível ou separador incomum. O ano de dois algarismos basta: "3/24", "03-24" e
  "mar 24".
- **Fica:** "ontem", dia da semana, hora, dia, mês ou ano sozinho, preço e "24/7".
- **Na dúvida, sai:** a fração que também é dia e mês, como "7/10", é trocada. Com ponto ou traço,
  dia e mês sem ano só saem com dois algarismos cada, como "12.03", porque "9.5" é decimal e "1-5" é
  intervalo; o mês com ano de dois algarismos não sai com ponto, como "3.24", e com traço pede os
  dois algarismos do mês; e não saem ao lado de moeda ou unidade, nem quando se leem como a própria
  hora, como em "R$ 10.12", "às 08.10" e "08.10 da manhã". A fração também fica junto do preço ou da
  unidade, como "10/12 reais"; junto de "mil", "dias", "semanas", "meses" ou "anos", que também
  continuam a frase, ela sai.

A regra está em `WrittenDates`, e o passo é `WrittenDateStep`.

## Alternativas recusadas

| Opção | Por quê |
|---|---|
| Deslocar também a data do texto | Exige entender cada forma para reescrevê-la; a que escapa revela a quantidade, e o texto exportado deixa de ser o anotado |
| Só advertir na auditoria de resíduo | A data já teria sido lida e marcada, e tirá-la depois mudaria o texto sob a anotação |
| Trocar só a data completa | O dia e o mês bastam para a subtração, porque o ano se adivinha |

## Consequências

- A versão da sanitização muda, e o material sanitizado antes volta para a fila da reexecução.
- Perde-se sinal: a fração, as notas "7/10" e "3/24", o decimal "10.12" sem unidade, a faixa "10-20"
  sem unidade e a contagem "nove de dez" ou "3 de 5" viram `[data]`. O número de dois algarismos
  depois do mês se lê como ano, e "em maio 30 pessoas" vira "em [data] pessoas". De duas datas na
  mensagem não se lê mais o intervalo entre elas.
- **O que não alcança:** feriado e evento nomeado, que também ancoram no calendário; ano sozinho; o
  primeiro dia de "3 e 4 de março"; mês em outra língua, em algarismo romano ou com erro de grafia;
  dia e mês, sem ano, separados só por espaço, quebra de linha, vírgula, ponto e vírgula ou dois
  pontos finais, como "12 03" e "12, março"; data sem separador, como "120324"; mês de um algarismo
  com traço e ano curto, como "3-24"; a data com ponto ou traço logo depois da moeda, como "R$ 200 -
  12-03", logo antes de unidade, como "12.03 dias", ou que se lê como hora, como "às 12.03" e "das
  10.03 a 12.03"; a fração logo antes da unidade ou da hora, como "12/03h"; a fração logo depois da
  moeda, que é preço também quando vem depois de uma data, como o "10/12" de "12/03 R$ 10/12"; e
  duas datas com ponto ou traço unidas por dois pontos, como "12.03:12.03" e "12-03:12-03", que
  ficam inteiras. O feriado e o evento ficam para a auditoria de resíduo.
- **O que estraga sem ser data:** o preço sem moeda, "5,10-12,90", vira "5,[data],90"; "R$ 5 de 10",
  "R$ [data]"; o horário sem "das", "8/9:30", "[data]:30"; o número de quatro partes,
  "10.11.12.13", "[data].13"; e o código que traz uma data escrita, "ZQX4DE10ZQX", "ZQX[data]ZQX",
  porque a data colada a uma palavra se escreve igual.
- **Hora ao lado da data:** os minutos ficam quando a data é de algarismos com traço, barra ou barra
  vertical e está separada deles por espaço, com um sinal só entre espaços ou sem sinal, como em
  "8h30 - 3/2024", que vira "8h30 - [data]". Nas outras formas eles se leem como o dia e saem:
  "14:30-3/2024" vira "14:[data]", e "8h30 - março de 2024" vira "8h[data]". O passo do
  identificador corre antes e, na lista completa, leva a hora junto quando os algarismos se escrevem
  como um número: "14:30 - 12 - 03" sai inteiro como `[documento]`, e "14:30 3 2024", como
  `[contato]`.
- **Teto de leitura:** o passo lê o texto em até 16 rodadas, para uma mensagem hostil não travar a
  fila. Cada rodada tira a cadeia inteira de datas coladas, como "3 de 2024," repetido. Se ainda
  houver data depois da última rodada, ela fica no texto, sem aviso, e só sai se o material for
  sanitizado de novo. Só chegaria ao teto o texto em que cada rodada descobre uma data nova; nenhuma
  cadeia testada chega.
- **Segunda passagem:** abaixo do teto, o passo da data não muda nada ao repetir. A lista inteira
  ainda pode remover mais quando um identificador vem colado a outro trecho, como "ref1012mar2024",
  que sai como "ref1012[data]" e depois como "[documento][data]". A lista sem este passo já faz o
  mesmo com um documento colado a uma placa, como "000.000.000-01ZQX1234".
- Desfazer custa caro: a reexecução muda texto que já pode ter sido anotado.

## O que reabre

Se a exportação deixar de deslocar datas, ou se a fração trocada fizer falta à anotação de algum
domínio, a troca é reavaliada.
