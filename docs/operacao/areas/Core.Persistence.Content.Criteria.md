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
  Projeto de teste próprio: `Core.Persistence.Content.Criteria.Tests`
