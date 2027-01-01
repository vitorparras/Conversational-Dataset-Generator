# 0122 — Verbete, dúvida e decisão de critério têm evento na cadeia

> Decisão vigente. 2027-01-01.

## Contexto

A restauração confere com a cadeia de custódia as linhas que têm evento. O verbete do glossário, a
dúvida de termo e a decisão de critério têm autor, mas eram gravados sem evento: trocar o autor de
um deles numa cópia não era visto. Outras cinco tabelas, que o sistema escreve, também não têm
evento. Há instalação com linhas das três gravadas antes desta decisão.

## Decisão

**Verbete, dúvida e decisão de critério têm evento na cadeia.**

- Cada um, ao ser gravado, deixa um evento com quem gravou e o número, sem o texto. O banco recusa a
  linha sem ele. Responder a uma dúvida não deixa evento próprio: a resposta é um verbete, que tem o
  dele.
- O que existia antes não ganha evento. A migração registra, por domínio e por tabela, quantas
  linhas havia e até que número, e a restauração confere a partir daí. Onde não havia linha, nada
  é registrado.
- Marcador, mapa de reversão, origem do lote e as duas de replicação não têm evento: a linha sem
  item ou lote de origem é recusada.

## Alternativas recusadas

| Opção | Por quê |
|---|---|
| Recusar a cópia com linha antiga | Quem usou o glossário antes não restauraria mais a própria base |
| Criar evento para trás | O evento diria, com a data de hoje, um ato que ninguém registrou então |
| Marcar a linha antiga com uma coluna | A marca viria na mesma cópia que se quer conferir |
| Evento para as oito tabelas | Cinco são escritas pelo sistema, e delas não há autor a conferir |

## Consequências

- **Piora:** dentro do número anotado, uma linha antiga alterada, ou trocada por outra com a
  contagem igual, não é vista. A linha antiga a mais ou a menos é.
- Com a cadeia quebrada ou recusando, nenhum dos três é gravado.
- O conteúdo trocado com o autor e o número iguais continua sem ser visto, como nas outras tabelas.
- Não são vistos qual verbete respondeu a uma dúvida nem o estado do verbete.
- Nas cinco tabelas sem evento, não é vista a linha trocada, a mais ou a menos que o banco aceite.

## O que reabre esta decisão

Uma das cinco tabelas do sistema passar a guardar um ato de uma pessoa.
