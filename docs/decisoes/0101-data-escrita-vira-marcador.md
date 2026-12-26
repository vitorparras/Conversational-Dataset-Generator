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
  caractere invisível ou separador incomum.
- **Fica:** "ontem", dia da semana, hora, dia, mês ou ano sozinho, preço e "24/7".
- **Na dúvida, sai:** a fração que também é dia e mês, como "7/10", é trocada. Com ponto ou traço,
  dia e mês sem ano só saem com dois algarismos cada, como "12.03", porque "9.5" é decimal e "1-5" é
  intervalo; e não saem ao lado de moeda, unidade ou hora, como em "R$ 10.12" e "às 08.10".

A regra está em `WrittenDates`, e o passo é `WrittenDateStep`.

## Alternativas recusadas

| Opção | Por quê |
|---|---|
| Deslocar também a data do texto | Exige entender cada forma para reescrevê-la; a que escapa revela a quantidade, e o texto exportado deixa de ser o anotado |
| Só advertir na auditoria de resíduo | A data já teria sido lida e marcada, e tirá-la depois mudaria o texto sob a anotação |
| Trocar só a data completa | O dia e o mês bastam para a subtração, porque o ano se adivinha |

## Consequências

- A versão da sanitização muda, e o material sanitizado antes volta para a fila da reexecução.
- Perde-se sinal: a fração, a nota "7/10", o decimal "10.12" sem unidade e a contagem "nove de dez"
  viram `[data]`. Da mensagem que fala de duas datas não se lê mais o intervalo entre elas.
- **O que não alcança:** feriado e evento nomeado, que também ancoram no calendário; ano sozinho; o
  primeiro dia de "3 e 4 de março"; mês em outra língua, em algarismo romano ou com erro de grafia;
  dia e mês separados só por espaço ou quebra de linha, como "12 03", ou por dois pontos finais; data
  sem separador nenhum, como "120324"; mês e ano curto que também são outra coisa, como "3/24",
  "03-24" e "mar 24". O feriado e o evento ficam para a auditoria de resíduo.
- Desfazer custa caro: a reexecução muda texto que já pode ter sido anotado.

## O que reabre

Se a exportação deixar de deslocar datas, ou se a fração trocada fizer falta à anotação de algum
domínio, a troca é reavaliada.
