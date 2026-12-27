# Exportação

> Operacional. 2026-12-26.

- Projeto/pacote: `Core.Export`
- Piso: 90 %
- Crítica: sim
- Fase: 9
- Partes da mutação: 1
- Motivo: Absorve: `Auditing`; só a regra, sem banco e sem rede: diz o que sai de uma campanha, o
  que fica fora e por quê, a condição de uso do conjunto, os limites de suficiência medidos, o
  resumo do que sairia e tudo o que impede a saída (requisito 014), e procura resíduo nos bytes do
  que sairia (requisito 015). O que sai não volta, e uma recusa que falhe aqui não tem outra
  barreira depois.
  É testado pelo `Core.Export.Tests`.
