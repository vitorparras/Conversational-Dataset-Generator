# Reexecução da sanitização

> Operacional. 2026-12-16.

- Projeto/pacote: `Core.Persistence.Content.Rerun`
- Piso: 90 %
- Crítica: sim
- Fase: 4
- Partes da mutação: 6
- Motivo: Guarda a fila da reexecução da sanitização (decisão 0064) e grava, numa só transação
  serializável, o evento, a conclusão do item e o texto novo, ou nada (requisito 019); separada de
  `Core.Persistence.Content` para que cada mutante rode só os testes dela, dentro do teto da 017.
  Projeto de teste próprio: `Core.Persistence.Content.Rerun.Tests`
