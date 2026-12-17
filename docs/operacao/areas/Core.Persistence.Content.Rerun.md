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
  Projeto de teste próprio: `Core.Persistence.Content.Rerun.Tests`.
  Com 6 partes, levaram de 5,5 a 10,8 min (run 50116939949).
  Mutantes equivalentes: em `ItemResanitizer.WriteAsync`, selar sempre o texto sanitizado, porque
  as consultas da recontagem não usam o parâmetro, e o bloco vazio na recusa da escrita, porque o
  item lido não esvaziado na mesma transação serializável sempre recebe a mudança; em
  `ItemResanitizer.FinishAsync`, devolver o evento acrescentado quando a reserva se perdeu, porque
  nada é confirmado e a resposta é a mesma; em `RerunMarkers.LostAsync`, o bloco vazio na lista sem
  marcador novo, porque a inserção de lista vazia não grava nada; em `RerunMarkers.RemapAsync`,
  selar de novo sob a chave guardada, que é a mesma; em `RerunItemSource.OpenedAsync`, a resposta
  do item sem texto bruto, porque o banco não guarda item não esvaziado sem ele
