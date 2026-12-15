# Anotação

> Operacional. 2026-12-14.

- Projeto/pacote: `Core.Annotation`
- Piso: 90 %
- Crítica: sim
- Fase: 7
- Motivo: Absorve: `Suggesting`; lê a taxonomia de cada domínio do seu arquivo e recusa a partida
  com qualquer defeito, em todos os domínios ou em nenhum (decisão 0004), julga cada anotação
  contra a versão em vigor antes de gravá-la, com o desempate da principal (decisões 0031 e 0083),
  deriva a procedência do rótulo do que foi sugerido e converte os limites do trecho selecionado
  para pontos de código ou o recusa (requisito 009); anotação gravada não se desfaz, então rótulo,
  procedência ou limite errados aceitos aqui ficam para sempre. O julgamento é testado pelo
  `Core.Annotation.Tests`; a leitura da taxonomia na partida, pelo `Core.Host.Tests`.
