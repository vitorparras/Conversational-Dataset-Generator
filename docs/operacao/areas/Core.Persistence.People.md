# Registro de pessoas

> Operacional. 2026-11-01.

- Projeto/pacote: `Core.Persistence.People`
- Piso: 90 %
- Crítica: sim
- Fase: 2
- Partes da mutação: 2
- Motivo: Grava o histórico de quem fez o quê com cada pessoa e decide a entrada de quem foi
  desativada (política 006). Inteira, a área foi de 295 mutantes em 12,1 a 15,3 min (noturnos de
  07 a 09/12), de 2,5 a 3,1 s por mutante, a 392 com a regra de senha (#1132), que nesse passo
  dão de 16,1 a 20,3 min. Passou dos 20 min no noturno de 11/12, com o mesmo runner (#1251: job
  150292611836), e por isso muta em 2 partes
