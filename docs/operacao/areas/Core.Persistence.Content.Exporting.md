# Leitura e pedido da exportação

> Operacional. 2026-12-27.

- Projeto/pacote: `Core.Persistence.Content.Exporting`
- Piso: 90 %
- Crítica: sim
- Fase: 9
- Partes da mutação: 16
- Motivo: Guarda o pedido de exportação, a verificação e a decisão sobre ele, e lê da campanha
  encerrada o que sai, com a leitura dos textos na cadeia antes de qualquer um deles sair
  (requisito 014); separada de `Core.Persistence.Content` para que cada mutante rode só os testes
  dela, dentro do teto da 017. Com 3 partes, repartidas pelos tokens, a 1 e a 3 passaram dos 20 min
  (run 52200262878); com 16, repartidas pelo tempo medido, a maior prevista leva 11,1 min na máquina
  mediana (decisão 0108). Projeto de teste próprio: `Core.Persistence.Content.Exporting.Tests`.
