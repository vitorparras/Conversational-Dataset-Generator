# Cadeia de custódia

> Operacional. 2026-11-01.

- Projeto/pacote: `Core.Persistence.Custody`
- Piso: 90 %
- Crítica: sim
- Fase: 2
- Partes da mutação: 3
- Motivo: Dá nome ao evento que encadeia o acervo (autor, item, passo, motivo, resultado e recusas)
  e recusa autor desativado ou inexistente (requisito 019); a transação que o grava é a área
  `Core.Persistence.Custody.Chain`. Inteira, foi cortada em 20 min com 346 de 410 mutantes
  iniciados (run 50083114545); em 2 partes, a segunda levou 18 min, e por isso muta em 3 (#1414)
