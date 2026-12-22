# Criação de domínio

> Operacional. 2026-11-02.

- Projeto/pacote: `Core.Persistence.Domains`
- Piso: 90 %
- Crítica: sim
- Fase: 2
- Partes da mutação: 2
- Motivo: Grava o domínio, os rótulos de derivação das duas finalidades e o evento da cadeia numa
  transação só, e recusa o que o arquivo de custódia não cobre (decisão 0045). Inteira, nenhuma
  noturna a cortou, mas a de 221 mutantes levou 19,2 dos 20 min do teto (run 49388707770), e
  por isso muta em 2 partes
