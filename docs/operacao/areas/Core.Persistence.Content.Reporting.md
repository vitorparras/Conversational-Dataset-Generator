# Relato de dado pessoal

> Operacional. 2026-12-16.

- Projeto/pacote: `Core.Persistence.Content.Reporting`
- Piso: 90 %
- Crítica: sim
- Fase: 7
- Partes da mutação: 4
- Motivo: Guarda a fila dos relatos de dado pessoal e, na confirmação, troca o trecho por um
  marcador e fecha os relatos do item, com os eventos na mesma transação (requisito 019); separada
  de `Core.Persistence.Content` para que cada mutante rode só os testes dela, dentro do teto da 017.
  Projeto de teste próprio: `Core.Persistence.Content.Reporting.Tests`.
  Com 4 partes, levaram de 8,4 a 11,6 min (run 50116939949)
