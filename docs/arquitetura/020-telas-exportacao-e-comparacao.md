# 020 — Telas de exportação e comparação

> Descrição. 2026-12-29.
> Estado no código: a X1 é `/exportacoes/nova` e a X2 é `/exportacoes/{id}/aprovacao`, com uma
> confirmação para aprovar e outra para recusar. `/exportacoes` lista primeiro o que a pessoa pode
> decidir e depois todos os pedidos, com a situação, o resultado da conferência, o começo do resumo
> do conteúdo produzido e o dia da entrega. O filtro por período, situação e marca da entrega e a
> página são do servidor; com o filtro em uso, só a segunda lista aparece. Marca que não existe e
> marca de outro domínio têm a mesma resposta. A X5 é essa lista, com dias em UTC, e
> `/exportacoes/{id}/historico`, que cada linha abre. A X3 é `/exportacoes/{id}` e a X4 é
> `/exportacoes/{id}/entrega`, que confirma a retirada e depois mostra a marca. A decisão depois de
> uma adulteração é `/exportacoes/adulteracao`, e o registro dela, `/custodia/adulteracao`. As
> outras não existem. As rotas estão em `core/src/Core.Host/Endpoints/`.

Exportação é ato de duas pessoas distintas (requisito 030) e sai sem identidade (requisito 015).
A comparação entre domínios é trabalho futuro ([0081](../decisoes/0081-um-dominio-por-agora.md)).

| ID | Tela | Função | Mostra | Faz | Fase | Issue |
|---|---|---|---|---|---|---|
| X1 | Pedir exportação | Curadoria | Última campanha encerrada, quantos itens saem e ficam fora, o que impede, parecer, condição mais restritiva, se cada piso de suficiência é atendido, deslocamento de datas | Submete o pedido | 9 | #626 (regra #153, #154, #158, #162, #167) |
| X2 | Aprovar exportação | Curadoria, outra pessoa | Quem recebe, os totais do recorte, as condições e o que mudou desde o pedido, não o conteúdo item a item | Aprova por 7 dias ou recusa com motivo da lista; a mesma pessoa é recusada; recorte alterado invalida | 9 | #627 (regra #156) |
| X3 | Produção | Curadoria | Conferências que bloqueiam: cadeia e selo, auditoria de resíduo, pisos; motivo do bloqueio; item e tipo do que parece dado pessoal | Acompanha; quem aprovou libera um trecho por vez, com motivo da lista | 9 | #628 (regra #155, #165) |
| X4 | Entrega | Curadoria | Artefato, marca da entrega, quem recebe | Retira o artefato, registrado como evento | 9 | #629 (regra #157, #164) |
| X5 | Histórico de exportações | Curadoria | Pedidos, aprovações, manifestos, o que ficou retido, entregas | Consulta | 9 | #630 (regra #164, #168) |
| X6 | Comparar domínios | Curadoria | Os dois domínios lado a lado, sem misturar recortes | Consulta | futura | #180 |

## Observações

- A X2 mostra o que se aprova sem o conteúdo item a item. O próprio pedido não entra em "Para você
  decidir": a página dele só diz que outra pessoa aprova.
- A lista não confere de novo o conjunto do pedido aprovado: diz quando a aprovação vence e que o
  pedido mostra se ela ainda vale. Do pedido cujo conjunto mudou, diz se há relato aberto, texto
  retido ou parecer desatualizado e onde resolver, sem dizer quantos.
- O pedido de uma campanha que já não é a última, com parecer desatualizado, não sai mais: só a
  última recebe parecer. Isso inclui o parecer emitido antes da
  [0123](../decisoes/0123-leitura-sem-decisao-escolhida-conta-igual-no-parecer.md), se a campanha tem item
  cuja leitura escolhida não decidiu.
- A X2 compara só totais, no pedido e agora: por motivo ou por categoria, duas leituras diriam o que
  alguém respondeu de um item.
- A X3 mostra o motivo do bloqueio; o bloqueio é regra da custódia (privacidade
  [005](../privacidade/005-verificacao-da-custodia.md) e [008](../privacidade/008-distribuicao.md)).
- Só quem pediu manda produzir, com a aprovação no prazo e o mesmo conjunto; as outras pessoas da
  Curadoria acompanham. Produção que parou pode ser repetida, e confere tudo de novo.
- O trecho acusado não aparece na lista da X3, só na página que confirma a liberação dele
  ([0113](../decisoes/0113-quem-aprovou-libera-o-trecho-acusado.md)).
- A X3 se atualiza sozinha nos limites da
  [0112](../decisoes/0112-pagina-que-se-atualiza-sozinha.md). O leitor de tela ouve só a frase do
  andamento.
- A cadeia que não confere aparece com o primeiro evento que não fecha, quando a última verificação
  o diz. Quando falta selo, a X3 pede à Administração técnica, que é quem o envia ou guarda.
- Com adulteração registrada, a X3 diz que nada sai e leva à página em que a Curadoria decide
  ([0114](../decisoes/0114-adulteracao-bloqueia-ate-a-curadoria-decidir.md)).
- A entrega registra a marca no manifesto ([0038](../decisoes/0038-marca-da-entrega-no-manifesto.md)).
- O histórico de um pedido junta os atos da cadeia, com quem fez cada um, os totais, os resumos do
  conteúdo e do arquivo e a marca. Não diz o que ficou fora por motivo nem por categoria.
- Quem recebe só aparece no histórico, na aprovação e no pedido refeito, e cada abertura entra antes
  na cadeia. Se o registro falha, o histórico abre sem quem recebe e diz por quê.
- O que ficou retido por esvaziamento aparece no histórico, em número de itens e sem o texto.
- A exportação desloca datas ([0020](../decisoes/0020-exportacao-desloca-datas.md)) e a X1 mostra
  o deslocamento antes do envio.
- A X6 não cria recorte novo: compara os dois, cada um no seu domínio.
- Acessibilidade e teste de navegador do fluxo de aprovação: #591 e #590.
