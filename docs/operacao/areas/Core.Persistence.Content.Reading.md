# Leitura do conteúdo protegido

> Operacional. 2026-11-03.

- Projeto/pacote: `Core.Persistence.Content.Reading`
- Piso: 90 %
- Crítica: sim
- Fase: 2
- Partes da mutação: 6
- Motivo: Lê o conteúdo protegido só depois de a cadeia gravar quem leu qual item e em qual passo;
  leitura que a cadeia não grava não devolve texto (requisito 019); separada de
  `Core.Persistence.Content` para que a mutação de cada uma fique em até 12 min (#557), dentro do
  teto da 017. Projeto de teste próprio: `Core.Persistence.Content.Reading.Tests`.
  Inteira, passou dos 20 min na noturna (run 46761149086): 11,3 min de preparo, 7 deles na
  cobertura dos 711 testes, e 72 mutantes de uns 19 s; com 6 partes, cada uma fica com uns 12.
  Mutantes equivalentes: em `AnnotatedSpanReader.ResolvedAsync` e `MaterialOutlineReader.ReadAsync`,
  a guarda de `actor` nulo, porque `ContentTransaction.BeginAsync` recusa o mesmo argumento com o
  mesmo nome; em `ProtectedContentReader.AccommodationOfAsync`, o `<` no lugar do `<=`, porque
  nenhuma consulta tem a contagem de colunas que os separa
