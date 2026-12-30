# Ingestão

> Operacional. 2026-11-06.

- Projeto/pacote: `Core.Ingestion`
- Piso: 90 %
- Crítica: sim
- Fase: 3
- Partes da mutação: 21
- Motivo: Absorve: `Reading`, `Entrance`, `Deciding`, `Review`, `Sanitizing`, `Pseudonymizing`,
  `Measuring`;
  sorteia o marcador de cada referente da conversa (decisão 0057); confere a forma
  declarada do material contra o conteúdo lido e recusa o lote inteiro quando não se sustenta ou
  quando a leitura é parcial, sem tirar ordem nem autoria do nome do arquivo (decisão 0005); ao
  acomodar o material numa forma que não é a sua, declara por unidade a forma recebida e o que ela
  perde, em código de conjunto fechado (#81). Muta em 21 partes: com 2, depois dos passos de
  normalização (#844), a parte 2 passou dos 20 min com a 1 em 11,7 min; com 3, depois do passo do
  identificador e das propriedades de resíduo (#845), a 1 levou 19 min e a 2 e a 3 passaram dos 20
  min; com 5, depois da leitura por leiaute (#845), a 1, a 3 e a 5 levaram de 12,8 a 16,6 min e a 2
  e a 4 passaram dos 20 min (run 44759379047); com 7, depois da reexecução (#846), a 5 passou dos 20
  min com 213 mutantes, 39 deles de mais de 9 s, quase todos do passo do identificador e esgotados
  (run 44854644709); com 10, a 8 e a 9 passaram dos 20 min em noturnas (#945) e a 8 levou 19,1 min
  na última (run 47271850234); com 16, as partes levaram de 6,7 a 12,8 min (run 47360605408), e
  depois a 8 levou 19,1 min (run 49150507450) e passou dos 20 min (20,4 min, run 49207111326),
  com o tempo nos testes dos mutantes; com 18, repartidas pelos tokens, a 8 passou dos 20 min
  (runs 52151642296 e 52180410855) e a 7 também, no primeiro; com 21, repartidas pelo tempo medido,
  a maior prevista levava 13,6 min na máquina mediana (decisão 0107) e, com os tempos medidos de
  novo, leva 16,0 min (runs 52845423178, 52845770873 e 52826929197, #1691).
  Mutantes equivalentes: em `PseudonymSwap.Original`, a condição sempre falsa, porque com larguras
  iguais o trecho é o mesmo e os dois cortes dão o mesmo texto, e a soma no lugar da diferença entre
  o fim e o começo, porque ela só iguala a largura da ocorrência quando o trecho é o dela e começa
  em zero; em `AddressStretches.Whole`, o começo e o fim do trecho postos antes dos outros, e não
  depois, porque o menor e o maior não dependem da ordem; em `WholeRemovals.Parted`, a comparação
  com o igual entre o começo da remoção e o fim do endereço, porque a remoção que começa ali só é
  achada quando nenhuma outra o toca, e o resultado é falso do mesmo jeito; em
  `SanitizationMarkers.WidthAtStart`, o bloco vazio no retorno antecipado, porque todo marcador
  começa por colchete e a busca devolve zero do mesmo jeito; em `SanitizedText.Version`, outro valor
  inicial, porque quem cria o texto sempre preenche a versão; e em `WrittenDateStep.Scope`, vazia a
  segunda parte da frase do que o passo altera, porque o produto só confere se a frase existe.
