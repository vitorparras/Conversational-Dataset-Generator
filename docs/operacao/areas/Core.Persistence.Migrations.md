# Migração do esquema

> Operacional. 2026-11-01.

- Projeto/pacote: `Core.Persistence.Migrations`
- Piso: 90 %
- Crítica: sim
- Fase: 2
- Partes da mutação: 4
- Motivo: Altera o esquema do banco; erro corrompe custódia (requisito 019).
  Muta em partes: inteira, com 172 mutantes de uns 8 s e 2,8 min de preparo, passou dos 20 min
  (#973, run 47271850234); com 3, levaram de 6,6 a 10,9 min (run 47360605408),
  e depois a parte 1 passou dos 20 (run 50043443611), e por isso muta em 4
