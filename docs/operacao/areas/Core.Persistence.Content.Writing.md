# Escrita do conteúdo

> Operacional. 2026-11-03.

- Projeto/pacote: `Core.Persistence.Content.Writing`
- Piso: 90 %
- Crítica: sim
- Partes da mutação: 68
- Motivo: Acrescenta item e mapa de reversão ao banco, selando o que vai a coluna protegida para o
  domínio da linha, de modo que o banco nunca guarda o texto protegido em claro; separada de
  `Core.Persistence.Content` para que a mutação de cada uma fique em até 12 min (#557), dentro do
  teto da 017 (#801: a escrita com 3 partes e a cifra inteira passaram dos 20 min, com 24 e 28
  mutantes de 70 a 95 s, a suíte inteira; #846: com a reexecução, a parte 5 de 6 levou 20,6
  min; #101: com o pseudonimizado, duas partes passaram dos 20 min com 7 e com 12, porque cada
  mutante da escrita espera a classe do armazenamento opaco, que ficou de 52 para 68 s e batia no
  timeout por mutante; a adulteração ganhou classes próprias, que correm ao lado das outras, e os
  quatro textos opcionais do item passaram por uma só condição; ainda assim, com 12, uma parte
  levou 19,8 min e outra passou dos 20, porque os membros por onde passa todo item gravado custam
  perto de um minuto por mutante; com 24, cada parte fica com metade deles; #991: com 24, a parte
  21 de 21 do diff levou 11,6 min de preparo, 7 deles na cobertura dos 729 testes, e tinha 16
  mutantes de uns 75 s, e passou dos 20 min; com 68, o número de trechos da área e o máximo de
  partes, fica com 6 a 8, de 19 a 21 min, no limite). Limite conhecido (#991): `WriteInAsync`, de
  `core/src/Core.Persistence/Content/Writing/ContentWriter.Pseudonymized.cs`, é um membro só,
  com 9 mutantes de uns 73 s; sozinho na parte, com 11,8 min de preparo, leva uns 23 min, e mais
  partes não o dividem.
  Sem projeto de teste próprio: roda os testes de `Core.Persistence.Content.Tests`
