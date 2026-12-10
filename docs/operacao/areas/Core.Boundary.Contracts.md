# Contrato da fronteira

> Operacional. 2026-11-01.

- Projeto/pacote: `Core.Boundary.Contracts`
- Piso: 90 %
- Crítica: sim
- Fase: 1
- Motivo: A forma JSON recusa campo desconhecido ou nulo no texto que cruza o processo (decisão
  0018)
- Vocabulário do tipo da ocorrência: lista fechada em `OccurrenceKinds`, escrita exatamente assim:
  `PERSON`, `LOCATION` e `ORGANIZATION`. Nenhum tipo de segredo entra enquanto nenhum reconhecedor o
  produzir (issue #1118). A resposta com tipo fora dela é recusada inteira, como resposta fora do
  contrato
