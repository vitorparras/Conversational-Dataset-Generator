# Exportação

> Operacional. 2026-12-26.

- Projeto/pacote: `Core.Export`
- Piso: 90 %
- Crítica: sim
- Fase: 9
- Partes da mutação: 1
- Motivo: Absorve: `Auditing`, `Writing`; diz o que sai de uma campanha, o que fica fora e por quê,
  a condição de uso do conjunto, os limites de suficiência medidos, o resumo do que sairia e tudo o
  que impede a saída, escreve os arquivos do conjunto, com as medidas que eles sustentam (requisitos
  014 e 016), a ficha e o conjunto sintético da sanitização, e procura resíduo nos bytes deles
  (requisito 015). Recebe registros e devolve bytes, sem banco e sem rede; o texto que passa por
  aqui é o pseudonimizado. O que sai não volta, e uma recusa que falhe aqui não tem outra barreira
  depois. É testado pelo `Core.Export.Tests`.
