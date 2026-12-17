# Decisões de critério

> Operacional. 2026-12-16.

- Projeto/pacote: `Core.Persistence.Content.Criteria`
- Piso: 90 %
- Crítica: sim
- Fase: 7
- Partes da mutação: 2
- Motivo: Guarda as decisões de critério do domínio, seladas e só de inclusão, com o evento na mesma
  transação (requisito 019), e responde qual valia em cada momento; separada de
  `Core.Persistence.Content` para que cada mutante rode só os testes dela, dentro do teto da 017.
  Projeto de teste próprio: `Core.Persistence.Content.Criteria.Tests`.
  Com 2 partes, levaram 8,2 e 12,0 min (run 50116939949).
  Mutante equivalente: em `CriterionDecisions.ReadAsync`, o bloco vazio no `catch` que devolve
  `null` no fim do método, porque o método então devolve o valor padrão, que também é `null`
