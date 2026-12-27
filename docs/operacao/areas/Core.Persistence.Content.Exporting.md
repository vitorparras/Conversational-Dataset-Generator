# Leitura e pedido da exportação

> Operacional. 2026-12-27.

- Projeto/pacote: `Core.Persistence.Content.Exporting`
- Piso: 90 %
- Crítica: sim
- Fase: 9
- Partes da mutação: 3
- Motivo: Guarda o pedido de exportação, a verificação e a decisão sobre ele, e lê da campanha
  encerrada o que sai, com a leitura dos textos na cadeia antes de qualquer um deles sair
  (requisito 014); separada de `Core.Persistence.Content` para que cada mutante rode só os testes
  dela, dentro do teto da 017. Projeto de teste próprio: `Core.Persistence.Content.Exporting.Tests`.
