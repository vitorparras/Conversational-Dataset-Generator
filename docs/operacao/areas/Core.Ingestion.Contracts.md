# Contrato da ingestão

> Operacional. 2026-11-17.

- Projeto/pacote: `Core.Ingestion.Contracts`
- Piso: 90 %
- Crítica: sim
- Fase: 3
- Motivo: Absorve: `Dating`, `Measuring`, `Reversal`; decide o deslocamento de datas de cada
  domínio, sorteado uma vez e nunca sorteado de novo sobre a linha perdida (decisão 0020). Julga o
  pedido de reversão e a autorização dele, sem leitura nem escrita, antes do banco (issues 103 e
  104). Decide pelo estado do lote o que a revisão por amostra recusa, uma só vez, para o banco e
  para o domínio, sem leitura nem escrita (decisão 0055); um erro aqui deixaria a recusa do banco
  e a do domínio diferirem. Decide se uma contagem nova pode dar lugar à publicada sem mostrar,
  pela diferença, o que o recorte pequeno esconde (decisão 0088).
  Mutantes equivalentes: em `DateShift.Draw`, o sinal trocado, porque os dois sentidos saem com a
  mesma chance; em `SmallGroups`, não guardar os caminhos já montados e a ordem das linhas em
  `Groups`, que só mudam o tempo, e a comparação com ou sem o igual em `IsZero`, `IsSmall` e
  `Take`, porque a conta não cai na margem exata. Em `SmallGroups.Weigh`, a negação ao listar os
  caminhos de cada grupo não mudou a resposta em 605.930 comparações com contagens sorteadas, a
  maior parte com itens esvaziados entre as telas: é simulação, não prova, e o programa que as
  sorteou não está no repositório. Fica vivo, sem ser equivalente,
  `Repeated` sem a negação em `CampaignScreen`: com itens esvaziados entre as telas, a resposta já
  depende da ordem em que os caminhos são montados, e um teste só fixaria essa ordem (issue #1550)
