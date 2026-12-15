# 023 — Modelo de ameaça

> Descrição. 2026-12-14.
> Estado no código: as defesas existem; os testes estão em `core/tests` e `language-service/tests`.

O que se protege é o material e o que se deriva dele: o bruto, o sanitizado, o mapa de reversão, o
texto do pedido de reversão e o deslocamento de datas, todos selados no banco; e a cadeia de
custódia, que precisa distinguir acidente de adulteração. Cada linha diz o que pode acontecer, como
o sistema responde e o teste que o prova. Ameaça sem teste não entra: vira issue.

Quem ameaça: quem copia o banco ou o backup; quem escuta a rede entre o núcleo e o banco; outro site
aberto no navegador de quem opera; quem tem conta sem a função; quem tem a função e abusa dela; e a
própria operação, quando duas pessoas agem juntas, a requisição cai ou um processo morre no meio.

## Canal, navegador e credencial

| Ameaça | Defesa | Teste |
|---|---|---|
| Escuta ou impostor entre o núcleo e o banco | `DatabaseConfiguration` exige canal cifrado com o servidor verificado pelo nome (VerifyFull) | `ConnectionStringAsksForAnEncryptedChannelWithTheServerVerifiedByName` |
| Script injetado, página enquadrada ou tipo adivinhado | `TransportSecurity` põe CSP com `default-src 'none'` e `frame-ancestors 'none'`, nosniff, no-referrer, HSTS e `Cache-Control: no-store` em toda resposta, inclusive na recusa por falta de sessão, no endereço que não leva a nada e no arquivo das telas | `AnAnswerOfARouteCarriesEveryHeader`; `ARefusalOfTheGateCarriesEveryHeader`; `AnAddressThatLeadsNowhereCarriesEveryHeader`; `AFileOfTheScreensCarriesEveryHeader` |
| Outro site faz o navegador de quem opera escrever | `CrossSiteGate` recusa com 403, antes da rota, todo método além do GET cujo Sec-Fetch-Site não seja da mesma origem, inclusive a entrada | `AnActFromAnotherSiteIsRefusedWith403AndNeverReachesTheRoute`; `EveryMethodButGetFromAnotherSiteIsRefused`; `TheEntryFromAnotherSiteIsRefusedBeforeAnySessionExists` |
| Cookie de sessão lido por script ou mandado em claro | Secure, HttpOnly e Strict; a tentativa em claro morre na negociação | `CookieOfTheEntryIsSecureHttpOnlyStrictForTheWholeHostWithNoDomainAndNoExpiry`; `AttemptInClearThatPresentsTheCookieDiesAtTheNegotiationWithNoAnswer` |
| Senha adivinhável | `PasswordRule`: pelo menos 15 pontos de código, fora da lista de senhas comuns | `FourteenCharactersAreRefusedAsWeak`; `FourteenCodePointsAreRefusedEvenWhenTheyTakeMoreUnits`; `FifteenCharactersOutsideTheListAreAdmitted`; `PasswordOfTheListIsRefusedAsWeak` |
| Quem deu a senha a outra pessoa entra como ela | Senha dada por outra pessoa nasce vencida e só abre as rotas de antes da troca | `APasswordSetByAnotherPersonIsExpired`; `APasswordAnotherSetOpensNothingButTheRoutesMarkedForBeforeTheChangeWhateverTheFunctionAndTheDomains`; `APersonTheAdministrationMakesEntersWithThePasswordExpiredUntilTheyChangeIt` |
| Link de reposição adivinhado, reusado ou lido no log | Segredo de 32 bytes do gerador criptográfico, só o resumo no banco; vale uma vez, até o prazo declarado, e só o mais novo; código que não vale recebe a página inexistente; o código não vai ao log nem à cadeia | `LinkKeepsOnlyTheDigest`; `LinkDefinesOnce`; `OnlyTheNewestLinkDefines`; `UsedExpiredOrSupersededLinkGetsTheUniformRefusal`; `LinkLastsTheLifetimeDeclaredAndThePasswordTakesTheFactorDeclared`; `SecretIsInNoLogNorEvent` |
| Negação de acesso some sem rastro, ou o log leva quem pediu | `ScreenGate` e `CrossSiteGate` registram cada recusa no log com motivo fechado, método e modelo da rota, nunca o caminho pedido, a pessoa ou a origem; a recusa de rota que existe, para uma sessão, vai também à cadeia com quem pediu, o motivo e o modelo sem as chaves, uma por pessoa, rota e motivo a cada minuto, inclusive o item fora do domínio de trabalho pedido pelo endereço do item | `AScreenRefusedIsWrittenToTheLogWithTheTemplateOfTheRouteNeverThePathAsked`; `AnActFromAnotherSiteRefusedIsWrittenToTheLogWithTheMethodAndTheTemplateOfTheRoute`; `RefusalEventCarriesTheTemplateNeverThePath`; `RepeatedRefusalsWithinAMinuteAddOneEvent`; `UnknownRouteStaysOutOfTheChain`; `RouteThatDeclaresNoAccessIsRecordedWithItsReason`; `ExpiredGrantItemAttemptAtTheItemAddressIsRecordedWithWho` |
| Aviso de custódia viaja em claro, vai a endereço do cadastro ou deixa a caixa no log | `MailSending` só fala depois do StartTls e recusa o `Tls` implícito; o aviso vai só a `Mail:AlertRecipient`, sensível na configuração | `AServerThatOffersNoStartTlsIsRefusedBeforeTheSenderIsSaid`; `OverTlsNothingIsSentAndTheLogSaysWhyOncePerPassage`; `TheAlertRecipientIsShownByItsNameAndOriginNeverItsValue` |
| Conta sem Curadoria posta direto numa rota | O portão de telas recusa antes do serviço, e nada é gravado | `SubmissionWithoutCurationIsRefusedAndWritesNothing`; `DrawingWithoutCurationIsRefused`; `MarkingWithoutCurationIsRefused`; `ApprovalWithoutCurationIsRefused`; `FindingWithoutCurationIsRefused` |

## Domínio, concessão e custódia

| Ameaça | Defesa | Teste |
|---|---|---|
| A função vale em outro domínio: quem anota num cura em outro, ou a Curadoria de um esvazia ou reverte em outro | A função é a do domínio de trabalho ativo; o ato postado da página de outro domínio não é feito; o banco não deixa esvaziar fora do domínio nem com o portão da aplicação desligado | `PersonWithTwoDomainsHasTheFunctionOfTheActiveOne`; `ActPostedFromThePageOfAnotherDomainIsNotDoneAndSaysTheDomainOfWork`; `CurationOfAnotherDomainCannotEmptyTheItem`; `CurationOfAnotherDomainCannotAskOrAuthorizeTheReversal`; `CurationOfAnotherDomainEmptiesNothingEvenPastTheApplication` |
| Administração ou Auditoria recebe concessão e alcança conteúdo, ou a concessão perde a função depois de gravada | O banco recusa concessão a função sem domínio, e a função gravada não muda nem some | `GrantToAnAdministratorIsRefusedByTheDatabase`; `GrantFunctionCannotBeChanged`; `GrantFunctionTakenAwayByAChangeIsRefusedAsMissing` |
| Autoconcessão | O banco a recusa; a tela o diz na pessoa e nada grava | `GrantToSelfIsRefusedByTheDatabase`; `GrantToSelfIsSaidOnThePersonAndWritesNothing` |
| Revogação não corta a sessão aberta, inclusive pelo comando | A pessoa revogada é negada na requisição seguinte, sem reinício; a revogação, pela tela ou pelo comando, encerra as sessões dela | `RevokedPersonIsDeniedOnTheNextRequestWithoutRestart`; `RevocationByCommandEndsTheSessionsToo`; `RevocationEndsEverySessionOfThePerson` |
| Renovação revoga sem conceder, ou duas concessões vigentes ao mesmo tempo | Renovar revoga e concede numa transação; duas concessões simultâneas deixam uma, e o banco recusa a segunda em vigor da mesma pessoa no domínio | `RenewalRevokesAndGrantsInOneTransaction`; `TwoGrantsAtOnceKeepOne`; `SecondGrantInForceIsRefusedByTheDatabase` |
| Concessão além do prazo máximo, ou que não termina no fim do dia | A tela recusa o prazo além do máximo no campo; a concessão termina no fim do dia em UTC, qualquer que seja o fuso da sessão, e a vencida não dá nada | `GrantLongerThanTheMaximumIsSaidOnTheField`; `GrantEndsAtTheEndOfTheDayInUtcWhateverTheZoneOfTheSession`; `ExpiredGrantGivesNothing` |
| Transação sem ator, ator que passa de um pedido a outro na conexão reaproveitada, ou defeito no portão da aplicação | Sem ator não se abre conexão e nada se vê; a declaração acaba com a transação e não passa a quem toma a conexão depois; sem concessão, ou desativada, a pessoa não vê nada mesmo declarando o domínio; com o portão da aplicação desligado o banco ainda nega | `OpeningWithoutWhoTheTransactionActsForIsRefusedByTheActorParameterWithoutOpeningAConnection`; `TransactionWithoutActorSeesNothing`; `DeclarationEndsWithItsCommittedTransactionOnASessionThePoolDoesNotReset`; `TwoPeopleInSequenceOnOneConnectionDoNotSeeEachOther`; `DeclarationDoesNotOutliveItsBorrowerOnAPooledConnection`; `PersonWithoutAGrantSeesNothingEvenDeclaringTheDomain`; `DeactivatedPersonSeesNothingEvenWithAGrantInForce`; `WithTheApplicationGateOffTheDatabaseStillDenies` |
| Rota nova nasce aberta para quem não tem concessão | Toda rota mapeada que pede concessão nega a sessão sem ela, e cada recusa vai à cadeia | `EveryMappedRouteDeniesASessionWithoutGrant` |
| Restauração perde o ator e o domínio declarados | A carga e o fechamento devolvem o ator e o domínio declarados antes deles | `LoadAndCloseGiveBackTheActorAndTheDomainDeclaredBeforeThem` |
| Leitura sob concessão alheia, com a finalidade reescrita, ou com o evento suprimido ou alterado | O banco recusa o evento de leitura com a concessão de outra pessoa ou de outro domínio; a finalidade é a da concessão em vigor; o evento não se altera nem se remove; a leitura sem evento é acusada na comparação | `ReadEventWithAnotherPersonsGrantIsRefused`; `ReadEventNamesAGrantOfTheDomainOfTheItem`; `PurposeOfAReadIsTheOneOfTheGrantInForceThen`; `ReadEventCannotBeChangedNorRemoved`; `ReadWithItsEventSuppressedIsAccusedByTheComparison` |
| Quem anota alcança a anotação de outra pessoa antes da comparação, ou anota de novo e conta como independente | O banco só mostra a cada pessoa as anotações dela, e a quem arbitra as de um item que duas ou mais pessoas anotaram sem ela; a segunda passagem da mesma pessoa é gravada não independente; o item servido não muda com a anotação alheia; a cópia e o evento seguem alcançando todas | `AnnotationOfAnotherIsInvisibleBeforeClosing`; `AnnotatorReachesOnlyTheirOwn`; `ArbitrationReachesBothAfterClosing`; `ArbiterWhoAnnotatedTheItemDoesNotReachTheOthers`; `SecondPassIsMarkedNotIndependentByTheDatabase`; `ItemWithAndWithoutAPendingAnnotationAnswerTheSameBytes`; `ReadSweepFindsNoAnnotationOfAnother`; `CopyAndRestoreCarryAnnotations`; `EventDomainOfAnAnnotationIsFound` |
| Quem anota descobre que outra pessoa tem o mesmo item, ou alcança item que não é seu | O banco só mostra a cada pessoa as próprias atribuições; item não atribuído responde como o que não existe, na tela e na gravação; só se atribui item aceito a quem anota no domínio, e atribuir ou remover sem o evento é recusado | `AssignmentOfAnotherIsInvisible`; `MyListShowsNoHintOfAnotherPerson`; `N2ServesOnlyWhatIsAssignedToMe`; `ItemNotAssignedToMeAnswersAsOneThatDoesNotExist`; `OnlyAnAcceptedItemAndWhoAnnotatesAreAssigned`; `AssignmentWithoutItsEventIsRefused`; `AssignmentWithoutGrantIsRefusedAndRecorded` |
| O apoio marcado por uma pessoa aparece para a outra antes de as duas fecharem | O banco só mostra o trecho de apoio a quem vê a anotação a que ele pertence; o marcado e não gravado fica no rascunho, que é só de quem marcou | `SupportOfAnotherIsInvisibleBeforeClosing`; `ArbitrationSeesTheSupportAfterClosing`; `MarksNotRecordedComeBackToWhoMarkedThemAndToNobodyElse` |
| O rascunho de uma pessoa aparece para outra, conta como anotação ou fica guardado para sempre | O banco só mostra a cada pessoa os rascunhos dela; o rascunho guarda só identificadores da taxonomia e a posição dos trechos de apoio, nunca o texto, não entra em progresso nem em estado, e é apagado ao gravar a anotação ou no prazo obrigatório da configuração | `DraftOfAnotherIsNotInThePage`; `DraftIsPerPersonAndTarget`; `DraftCountsInNoProgressNorState`; `ExpiredDraftLeavesNothing`; `DraftDeadlineIsRequiredAtStart` |
| Uma decisão de critério é reescrita e a anotação antiga passa a parecer feita sob outra, ou alguém que não cura decide | O banco recusa alterar ou apagar a decisão, e substituir é gravar outra que a nomeia; a data é a do banco; só quem cura o domínio decide, em nome próprio; a consulta de quem anota não abre o texto do item | `CriterionCannotBeChanged`; `CriteriaInForceOnTheDateOfAnAnnotationAreExact`; `DatabaseRefusesADecisionOfWhoIsNotTheCuratorActing`; `OnlyCurationRecordsACriterion`; `ConsultingCriteriaOpensNoItemText` |
| Métrica lida sem concessão, ou sem o registro | Sem concessão, a negativa não diz se há material; a leitura e o registro são uma transação, e sem registro não há contagem; o evento sob a concessão de outra pessoa ou domínio é recusado | `MetricsWithoutGrantAreDeniedWithoutSayingIfThereIsMaterial`; `MetricsReadAndItsRecordAreOneTransaction`; `MetricsTheChainDoesNotRecordAreNotRecordedAndGiveNoCount`; `MetricsEventUnderTheGrantOfAnotherPersonOrDomainIsRefused` |
| Contagem pequena aponta um item, ou a soma e outro recorte devolvem a parte escondida | Abaixo do limite, exigido por domínio na subida, a contagem é dita pequena demais; nem o total nem outro recorte a devolvem | `CountBelowTheLimitIsSaidTooSmall`; `HiddenPartCannotBeRecoveredFromTheTotal`; `NoSliceGivesBackACountHiddenInAnother`; `DomainLessTheBatchesShownNeverGivesBackACountHiddenInABatch`; `SmallSliceLimitIsRequiredPerDomainAtStart` |
| Acervo, andamento ou avaliação entregam texto | O acervo e as métricas não leem coluna de texto; o item listado não traz trecho; a avaliação não alcança texto por rota nenhuma | `CollectionReadsNoTextColumn`; `MetricsReadNoTextColumn`; `ListedItemBringsNoPassageOfItsText`; `EvaluationReachesNoTextByAnyRoute` |
| Eventos e registro do servidor lidos fora da Auditoria, ou com conteúdo | Só a Auditoria abre os eventos, e a Administração não lê o registro do servidor; nenhuma linha de evento leva conteúdo nem identidade revelada; o registro lista as linhas sem o texto do comando; só o dono e a aplicação rodam as funções do domínio de um evento | `EventsScreenRequiresAuditOnly`; `AdministrationNoLongerReadsTheServerLog`; `NoEventLineCarriesContentNorRevealedIdentity`; `ServerLogListsLinesWithoutTheCommandText`; `OnlyTheOwnerAndTheApplicationRunTheFunctionsOfTheDomainOfAnEvent` |
| A conta mostra a concessão de outra pessoa, ou a concessão fica sem autoria | A conta não lista concessão alheia; a concessão, a renovação e a revogação gravam quem as fez, na linha e no evento da cadeia | `AccountShowsNoOtherPersonsGrant`; `AGrantThroughTheScreenIsThePersonsWhoGranted`; `RevocationKeepsWhoRevokedAsAPerson`; `RenewalRevokesAndGrantsInOneTransaction` |
| Quem repõe a senha a vê, ou o link vaza pela tela, pelo endereço, pelo envio que falhou ou por um host forjado | Quem administra nunca vê a senha definida, e a reposição encerra as sessões da pessoa; o envio que falha oferece a entrega manual sem levar endereço nem link ao log; o link manual aparece uma vez, sem cache e fora do endereço; o link nasce do endereço https configurado, e o host pedido não o muda | `AdministratorNeverSeesThePasswordDefined`; `ResetEndsEverySessionOfThePerson`; `FailedSendingOffersManualDeliveryAndLogsNoAddressNorLink`; `ManualLinkIsShownOnceWithoutCacheAndNotInTheAddress`; `AForgedHostDoesNotChangeTheLink`; `LinkAddressThatIsNotAnHttpsAddressIsRefusedNamingTheKey` |
| Rota que punha a senha de outra pessoa continua de pé | Retirada | `PasswordRouteOfAnotherPersonIsGone` |
| A mesma pessoa guarda a chave e a credencial do banco, a declaração usa a credencial da aplicação, o comando imprime a credencial ou a instalação real fica com os valores de exemplo | Quem é declarado guardião de uma não é declarado da outra; o comando recusa a mesma pessoa nos dois papéis e, com a credencial da aplicação, sai sem gravar; sem banco, falha com código próprio sem imprimir a credencial; a instalação real com os valores de exemplo é recusada nomeando cada chave | `HolderOfOneGuardIsRefusedTheOther`; `DeclareCommandRefusesTheSamePersonInBothRoles`; `DeclareCommandWithTheApplicationCredentialExitsWith78AndWritesNothing`; `DatabaseThatCannotBeReachedFailsWithItsOwnCodeAndNeverPrintsTheCredential`; `RealInstallationWithTheExampleValuesIsRefusedNamingEachKeyThatNeedsItsOwn`; `RealInstallationWithTheExampleSafekeepingEndsWithTheRefusalCodeAndNamesBothKeysWithoutTheHolder` |
| Falha do aviso de fim de concessão derruba o serviço | A rodada que encontra falha não prevista a registra pelo tipo e tenta de novo, com o serviço de pé; o aviso cuja concessão não se lê ainda diz que um acesso termina | `RoundThatMeetsAFailureNotForeseenIsLoggedByTypeAndTriedAgainAfterTheRetryWithTheHostUp`; `EndingNoticeWhoseGrantCannotBeReadStillSaysAnAccessIsEnding` |

## Cópia do banco, tela, log e cache

| Ameaça | Defesa | Teste |
|---|---|---|
| Cópia do banco expõe sanitizado, mapa ou porquê do pedido | Vão selados com a finalidade e a chave da linha; a varredura da cópia não acha o texto semeado | `DatabaseCopyHasNoReadableSanitizedText`; `DatabaseCopyHasNoReadableMapEntry`; `DatabaseCopyHasNoReadableRequestText` |
| Sanitizado vai para a coluna em claro | Gravar o sanitizado deixa nula a coluna do pseudonimizado, a única em claro ([0030](../decisoes/0030-qual-texto-fica-em-claro.md)) | `ClearTextColumnHoldsNoMaterialAtTheEndOfThePhase` |
| Nome do arquivo traz caminho ou nome de pessoa | Descartado e registrado só por código; a tela não o ecoa | `PathNameIsNeverEchoed`; `PathNameIsRecordedOnlyByItsCode` |
| Tela do lote ou relato do removido mostra texto | Só números e contagens por passo; o rastro com as posições é selado | `BatchDetailNeverShowsMaterialText`; `ReportAndLogsOfASeededBatchCarryNoSeededValue` |
| Texto da amostra, ou de fora dela, é lido sem rastro | A leitura grava o evento sem conteúdo; item fora da amostra é recusado | `SampleReadIsRecordedWithoutTheContent`; `SampleReadWritesNoTextToTheLog`; `TextOutsideTheSampleIsRefused` |
| Item do acervo lido sem concessão, de outro domínio ou guardado no navegador | O banco recusa o evento de leitura sem a concessão vigente da própria pessoa, e sem evento nada abre; o item de outro domínio responde como o inexistente; o texto sai sem cache | `ReadWithoutAGrantInForceOpensNothing`; `ReadEventWithItsOwnGrantOutOfForceIsRefused`; `ItemOfAnotherDomainAnswersNotFound`; `TextResponseIsNotCached` |
| Exceção num passo leva o texto ao log | O registro traz lote, posição, passo e motivo; a redação apaga o campo marcado | `StepFailureLogCarriesNoMaterialText`; `ExceptionWhilePseudonymizingLogsBatchPositionStepAndReasonOnly` |
| Deslocamento de datas vaza | Selado; nenhuma tela, registro ou resposta o leva | `ShiftValueAppearsInNoLogScreenOrResponse` |
| Identidade revelada fica em tabela, log ou cache | Nenhuma coluna a guarda; a página sai sem cache e o GET não a repete | `RevealedValueIsInNoTableLogOrCache`; `RevealedPageIsNotCachedAndIsNotShownAgain` |
| Leitura nova devolve o original sem reversão | A varredura semeia e procura em toda leitura do inventário; leitura fora dele reprova | `NoReadWithoutReversalReturnsASeededValue`; `ContentReadOutsideTheInventoryFailsTheCheck` |
| Reprovação por achado deixa resto | Marcas, ocorrências, mapas e itens saem juntos | `RejectionForFindingRemovesMarksAndOccurrences` |

## Marcador e reversão

| Ameaça | Defesa | Teste |
|---|---|---|
| Marcador revela tamanho, letra, ordem ou parte do original | Número sorteado sem relação com o nome; o marcador do removido traz só o tipo | `MarkerCarriesNoInitialLengthNorAlphabeticalPosition`; `MarkerDoesNotRevealTheOrderOfAppearance`; `RemovedValueLeavesATypedMarkerWithNoCharacterOfIt` |
| Mesmo marcador em duas conversas liga pessoas | Escopo na conversa ([0057](../decisoes/0057-escopo-do-marcador-e-a-conversa.md)) e unicidade na instalação, com novo sorteio ao perder no índice | `NoMarkerAppearsInTwoConversations`; `MarkerIsUniqueInTheInstallation`; `RedrawnMarkerNeverRepeatsOneInUse`; `DrawLosingToAnotherDomainDrawsAgainWithoutReadingIt` |
| Homônimos numa conversa dividem o marcador | Limite declarado da regra por nome ([0060](../decisoes/0060-correferencia-na-resposta-da-fronteira.md)); vale só dentro da conversa | `HomonymsInOneConversationShareTheMarker` |
| Senha ou outro trecho removido vai para o mapa | O gravador não sela a entrada, e o lote é rejeitado por isso | `RemovedSpanNeverBecomesAMapEntry`; `RemovedSpanNeverReachesTheMapAndTheBatchIsRejectedForIt`; `OccurrenceOfAnotherDestinationRejectsTheBatchAsPseudonymOfRemoved` |
| Nome de lugar fica no pseudonimizado | `DestinationPolicy` o pseudonimiza; o `Preserve` de lugar de item antigo vira marcador ([0056](../decisoes/0056-toponimo-vira-marcador.md)) | `ProperNameOfAPlaceIsPseudonymized`; `PreservedPlaceOfAnOldItemBecomesAMarker` |
| Item antigo ganha ocorrência que a resposta de agora não traz | Sem par de texto, posição e tipo, o item é recusado com o motivo e fica fora da anotação | `OldItemWithAnOccurrenceWithoutPairIsRefusedWithTheReason` |
| Duas autorizações do mesmo pedido, ou duas revelações | O banco recusa a segunda autorização em vigor; a revelação é única por autorização | `SecondAuthorizationWhileOneIsValidIsRefused`; `TwoRevealPostsAtOnceRevealOnce` |
| Revelação sem rastro, ou com autorização vencida | A identidade só é lida depois de o evento confirmar; o prazo é conferido na transação, e a negativa é gravada | `FailureToRecordTheEventRevealsNothingAndLeavesTheRequestOpen`; `ExpiredAuthorizationDeniesAsIfItNeverExistedAndIsRecorded` |
| Reversão autorizada com a cadeia quebrada | Com a cadeia quebrada nenhuma autorização nova é gravada | `BrokenChainRefusesNewAuthorizations` |

## Concorrência, queda e falha no meio

| Ameaça | Defesa | Teste |
|---|---|---|
| Duas recusas no mesmo minuto, e a primeira não chega à cadeia | A segunda espera a gravação da primeira: é admitida para a cadeia se a primeira não chegou, e fica fora se chegou; de duas à espera, só uma é admitida; a que espera mais de 10 s desiste e fica só no log, sem tomar o minuto | `ARefusalWhileTheFirstIsWrittenWaitsAndGoesWhenTheChainDidNotTakeTheFirst`; `ARefusalWhileTheFirstIsWrittenWaitsAndStaysOutWhenTheChainTookTheFirst`; `OfTwoRefusalsWaitingOnAFirstNotTakenOnlyOneGoes`; `ARefusalThatGivesUpWaitingStaysOutAndLeavesTheMinuteToTheNext`; `ARefusalThatWaitsOnAWritingThatNeverEndsGivesUpAtTheDeadlineWithoutTheChain` |
| Mesmo arquivo entra duas vezes | Rejeitado como já recebido; a cópia aberta esbarra no índice ao ser aceita | `SameFileAsAnAcceptedBatchIsRejectedAsAlreadyReceived`; `ApprovingACopyOfAnAcceptedFileRejectsItAsAlreadyReceived`; `ApprovingACopyLeadsToTheFirstBatch` |
| Duas pessoas sorteiam, revisam ou marcam o mesmo lote | Gravação condicional e releitura: a segunda vê o que a primeira fez, sem 500 | `DrawingTwiceShowsTheSampleAlreadyDrawn`; `ReviewLostToAnotherShowsWhoReviewedFirst`; `MarkingTheSameItemTwiceKeepsOneMark` |
| Requisição cai durante a gravação, a análise ou a troca | Lote rejeitado sem item, nenhum item sem sanitizado ou sem mapa; o mesmo arquivo abre lote novo | `CancelledWhileWritingRejectsTheBatchAsSubmissionCancelled`; `CancelledWhileWritingLeavesNoItems`; `ResubmittingAfterSubmissionCancelledOpensANewBatch`; `CancelledWhileAnalyzingLeavesTheBatchRejectedWithNoItems`; `CancelledWhileSanitizingLeavesNoItemWithoutSanitized`; `CancelledWhilePseudonymizingLeavesNoItemWithoutItsMap` |
| Aprovação ou reprovação cai no meio | Uma transação: cai inteira e o lote segue aberto, com os itens | `ApprovalCancelledLeavesTheBatchOpenAndUnreviewed`; `RejectionCancelledLeavesEveryItemInPlace` |
| Banco some durante o envio ou a aprovação | A tela diz que nada foi guardado ou que o serviço está fora; ao recarregar, o estado real | `DatabaseLostWhileWritingAnswersThatNothingWasKept`; `ApprovalWithTheDatabaseLostAnswersUnavailable`; `ReloadAfterALostApprovalShowsTheBatchStillOpen` |
| Serviço de linguagem não responde | Lote rejeitado na entrada, sem item e sem pseudonimizado | `LanguageServiceDownRejectsTheBatchAsAnalysisUnavailable`; `BatchRejectedForAnalysisLeavesNoPseudonymizedText` |
| Arquivo vazio abre lote | Recusado sem lote aberto | `EmptyFileIsRefusedAndLeavesNoOpenBatch` |
| Mesma versão, ou mesmo deslocamento, gravado duas vezes | Índice único: fica o primeiro, e o segundo o lê | `SameVersionFromTwoBatchesIsStoredOnce`; `TwoDrawsAtOnceKeepTheFirstShift` |
| Reexecução pedida duas vezes | Um só pedido aberto por item; confirmar de novo leva a ele, e item novo entra nele | `AnItemAskedTwiceIsQueuedOnce`; `SecondConfirmationLeadsToTheOpenRerun`; `RequestWithANewItemQueuesItInTheOpenRerun` |
| Dois trabalhadores tomam o mesmo item, ou a transação perde (40001) | Posse com prazo e SKIP LOCKED; o conflito devolve o item sem gastar tentativa | `TwoWorkersTakeEachQueuedItemOnce`; `SerializationConflictReturnsTheItemWithoutSpendingATry`; `TwoWorkersOnOneConversationEndWithOneMarker` |
| Deploy muda a lista de passos com pedido aberto | O pedido aparece superado, não é tomado, e o novo o conclui | `OpenRerunWhoseTargetIsNoLongerCurrentIsShownSupersededAndNotTaken`; `NewRequestClosesTheOpenRerunOfAnotherTargetAsSuperseded` |
| Reexecução troca o sanitizado de um lote que alguém lê | A revisão só lê lote aberto e a fila só toma lote aceito; a tela do lote lê na hora e nomeia a versão nova | `ReviewAfterRerunShowsTheNewVersion` |
| Reexecução interrompida deixa texto de uma versão e registro de outra | Uma transação por item; o sanitizado novo leva o pseudonimizado e o mapa juntos | `InterruptedRerunLeavesNoItemWithTextOfOneVersionAndRecordOfAnother`; `ResanitizedItemIsPseudonymizedAgainInTheSameTransaction` |
| Acervo grande prende a requisição | A confirmação só enfileira | `ConfirmationQueuesWithoutTreatingAnyItem` |
| Fila travada por posse vencida, item que sempre falha ou processo que cai | A posse vencida volta; a última tentativa recusa o item com o motivo; a fila no banco retoma na subida; a tela mostra o pedido parado | `ExpiredHoldIsTakenAgain`; `ItemThatKeepsFailingIsRefusedAtTheLastTry`; `RerunResumesAfterTheProcessRestarts`; `RerunWithNoItemConcludedWithinTheHoldIsShownStopped`; `DatabaseLostWhileRerunningKeepsTheItemsAlreadyTreated` |
| Reexecução trabalha sobre o sanitizado | Ela decifra o bruto; item esvaziado é recusado com o motivo | `RerunOfAnEmptiedItemIsRefusedWithTheReason` |

## Reexecução numa conversa e precisão do grupo

A reexecução numa conversa abre mais conteúdo, cada abertura com o evento gravado antes; o custo
contado está na [0061](../decisoes/0061-reexecucao-numa-conversa.md), e as medidas da correferência,
com o limiar, na [0060](../decisoes/0060-correferencia-na-resposta-da-fronteira.md).

| Ameaça | Defesa | Teste |
|---|---|---|
| Reexecução abre conteúdo sem registro, ou o mapa de outra conversa | Só a reexecução e a revelação abrem mapa, cada abertura com o evento gravado antes | `EveryMapOpeningAddsAnEventWithoutTheValue`; `SwapTakesNoMapButTheOneOfItsItem`; `ItemsOfADocumentOpenTheirOwnMapAlone`; `OtherMessagesOpenOnceWithTheirEventsBefore`; `RawTextsOfTheBatchOpenWithTheirEvents`; `ReadsStayWhenTheRerunIsUndone` |
| Reexecução dá dois marcadores a uma pessoa, ou um a duas | A regra da entrada, com recusa quando outra mensagem pode guardar a pessoa com outra grafia | `PersonTheRerunBringsBackInOneMessageGetsTheMarkerItHasInAnother`; `TwoSpellingsOfOnePersonGetOneMarkerInEitherOrder`; `TwoSpellingsOfANewPersonInOneMessageGetOneMarker`; `AuthorNamedWithAnotherSpellingGetsTheMarkerOfTheAuthor`; `OrphanOfTheSameKindRefusesTheNewPerson`; `ConversationThatLostAMessageIsRefusedWithoutAskingTheService`; `ServiceDownLeavesEveryMapAsItWas` |
| Grupo liga entidades distintas ou separa a mesma | A medição separa precisão e fusão e reprova abaixo do limiar; menção de uma palavra só entra no único nome mais longo que a contém | `test_coreference_measurement_reports_precision_and_fusion_apart`; `test_model_below_the_threshold_fails_the_measurement`; `test_one_word_mention_joins_the_only_longer_name_holding_it`; `test_one_word_mention_with_two_candidate_names_keeps_its_own_group` |
| Mensagem em outra língua, ligação ao autor errado ou conversa longa demais | A medição cobre as mensagens mistas, separa a ligação ao autor e mede tempo e memória pelo tamanho; o apelido do autor ganha marcador próprio | `test_measurement_covers_messages_mixing_languages`; `test_measurement_reports_the_link_to_authors_apart`; `test_measurement_reports_time_and_memory_by_conversation_size`; `MentionLinkedToAnAuthorGetsTheAuthorMarker`; `NicknameOfAnAuthorGetsItsOwnMarker` |

## O que este modelo não cobre

- **Cliente sem Sec-Fetch-Site.** `CrossSiteGate` deixa passar quem não manda o cabeçalho; a
  defesa contra outro site vale para navegador que o manda
  (`AClientThatSendsNoSiteReachesTheRoute`).
- **Canal com o serviço de linguagem.** É local e sem TLS; quem escuta na porta prova o segredo
  ([0043](../decisoes/0043-quem-escuta-na-porta-prova-o-segredo.md)).
- **Recusa do Kestrel antes do pipeline.** A resposta 400 a uma requisição malformada sai do
  servidor antes de `TransportSecurity` e não traz os cabeçalhos. Não leva conteúdo, e o 400 não é
  guardado por cache sem ordem explícita
  ([RFC 9110, seção 15.1](https://www.rfc-editor.org/rfc/rfc9110.html#section-15.1)).
- **Exportação.** Aplicar o deslocamento de datas e declarar a unidade é da fase de exportação.
- **Ator declarado pela aplicação.** O banco confere a concessão da pessoa que a aplicação declara
  como ator da transação; quem é a pessoa, prova a sessão na aplicação, não o banco.
- **Separação da custódia.** A declaração dos guardiões torna visível que a chave e a credencial
  do banco estão com pessoas diferentes, mas não a impõe: quem tem a chave decifra fora da
  aplicação.
- **Classificação da quebra.** Com a cadeia quebrada a gravação é recusada, mas separar acidente
  de adulteração, como manda a [verificação](../privacidade/005-verificacao-da-custodia.md),
  ainda não existe no código.

Ver [custódia](012-modulo-custodia.md), [privacidade](../privacidade/README.md), a
[lista ASVS](024-lista-asvs-nivel-2.md) e a
[revisão de segurança da fase](../operacao/063-revisao-de-seguranca-da-fase.md), que acrescenta
aqui as ameaças de cada fase.
