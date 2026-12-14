# 023 — Modelo de ameaça

> Descrição. 2026-12-10.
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
- **Concessão por domínio e papéis.** A recusa por função usa `PersonFunctions` e os domínios
  concedidos de hoje; consolidá-los é da [fase de acesso](../roadmap/006-acesso.md).
- **Classificação da quebra.** Com a cadeia quebrada a gravação é recusada, mas separar acidente
  de adulteração, como manda a [verificação](../privacidade/005-verificacao-da-custodia.md),
  ainda não existe no código.

Ver [custódia](012-modulo-custodia.md), [privacidade](../privacidade/README.md), a
[lista ASVS](024-lista-asvs-nivel-2.md) e a
[revisão de segurança da fase](../operacao/063-revisao-de-seguranca-da-fase.md), que acrescenta
aqui as ameaças de cada fase.
