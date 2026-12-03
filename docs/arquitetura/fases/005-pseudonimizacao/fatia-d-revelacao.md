# Fatia D — registro antes de revelar

> Norma pendente. 2026-11-22. Fecha #105, #616 e os CA-2 e CA-3 da #104. Teto da fatia: 900
> linhas de produção.

Num pedido autorizado e dentro do prazo, a página do pedido da fatia C oferece revelar. O GET de
`/reversao/meus-pedidos/{id}/revelar` confirma numa página própria o que vai acontecer
([0051](../../../decisoes/0051-navegacao-gestao-e-relatorio.md)). O POST grava a revelação e o
evento reversal_revealed e confirma a transação; só então abre a entrada do mapa do item e responde
a identidade, uma vez, sem cache. Recarregar, voltar ou abrir o pedido de novo mostra só "revelado
em", nunca o valor. Negada, a revelação grava reversal_denied com o motivo.

A revelação é de um marcador por vez, e cada uma é um evento. A autorização vale só para o pedido
dela: a chave estrangeira impede usá-la em outro, e a revelação única impede usá-la duas vezes.
Item esvaziado não tem mais mapa: a revelação é negada com o motivo. O protótipo é
`meus-pedidos.html`, em [protótipos](prototipos/index.html).

**Ordem que o teste prova (#105 CA-1).** O teste lê a cadeia por outra conexão entre a confirmação
do evento e a leitura do mapa, e reprova se o valor sair antes de o evento estar lá. Para o CA-2, o
teste derruba a gravação do evento e confere que o mapa não foi aberto.

## Critérios de aceite

| Projeto | Testes |
|---|---|
| `Core.Persistence.Content.Tests` | RevelationEventIsInTheChainBeforeTheValueLeaves (#105 CA-1); FailureToRecordTheEventRevealsNothingAndLeavesTheRequestOpen (#105 CA-2); RevelationEventCannotBeRemovedOrChangedAndTheAttemptIsDetected (#105 CA-3); TwoRevelationsAreTwoEventsEachWithItsMarker (#105 CA-5); ExpiredAuthorizationDeniesAsIfItNeverExistedAndIsRecorded (#104 CA-2); AuthorizationServesOnlyItsOwnRequest (#104 CA-3); TwoRevealPostsAtOnceRevealOnce; EachReversalStepPointsToItsListedKindAndReference (as linhas da fatia D) |
| `Core.Host.Tests` | RevealedValueIsInNoTableLogOrCache (#105 CA-4, semeado); RevealPostRecordsBeforeTheIdentityAppears e RevelationTheChainRefusesShowsAndWritesNothing (#616 CA-1); RevealedPageIsNotCachedAndIsNotShownAgain (#616 CA-2); ExpiredRequestIsRefusedOnReveal e AlreadyRevealedRequestIsRefusedOnReveal (#616 CA-3); RecordAndLogCarryNoRevealedIdentity (#616 CA-4); RevealIsConfirmedOnItsOwnPage; RevealOfAnEmptiedItemIsDeniedWithTheReason; OthersCannotOpenMyRequest |
| `Core.Host.Tests.Browser` | RevelationIsReadByKeyboardAndPassesTheAccessibilityCheck |

O CA-4 da #105 semeia um original, revela e procura o valor no despejo do banco, nas linhas do log
e nas respostas seguintes do mesmo pedido. O CA-2 da #616 confere o cabeçalho sem cache da resposta
do POST e que o GET do pedido não traz o valor.

## Peças e padrões

| Peça | Arquivos | Padrão |
|---|---|---|
| Migração | a reversal-revelation em `core/src/Core.Persistence/Migrations/Sql` | [001](../../padroes/001-armazenamento.md) |
| Revelação | a pasta de reversão da fatia C | [002](../../padroes/002-servico-de-dominio.md) |
| Leitura do mapa | `ProtectedContentReader`, depois do evento | [001](../../padroes/001-armazenamento.md) |
| Rotas e tela | a revelação no endpoint da fatia C, `ScreenPaths`, `ScreenResult` | [003](../../padroes/003-rota.md), [004](../../padroes/004-tela.md) |
| Testes | os nomes acima | [005](../../padroes/005-teste-com-banco.md), [006](../../padroes/006-teste-de-navegador.md) |

## Riscos, raia e dependências

- **Riscos:** POST repetido, evento que falha, prazo vencido e identidade guardada, nas linhas da
  fatia D em [riscos](riscos.md).
- **Raia:** a revelação, a tabela nova e as páginas dela. Não muda o pedido nem a autorização.
- **Depende de:** a fatia C. **Bloqueia:** a fatia E.

Ver [contratos](contratos.md) e [modelo de dados](modelo-de-dados.md).
