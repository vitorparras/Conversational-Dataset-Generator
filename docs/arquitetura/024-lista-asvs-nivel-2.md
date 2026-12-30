# 024 — Lista ASVS nível 2

> Descrição. 2026-12-30.
> Estado no código: os testes citados estão em `core/tests` e `tools/ci/tests`.

O projeto usa o OWASP ASVS 5.0.0, nível 2, como lista de verificação. Cada item abaixo está coberto
pelo teste citado ao lado; item sem teste não entra. O nível 2 tem 253 itens (os 70 do nível 1 e
183 próprios): 52 estão aqui e faltam 201. A lista fica completa antes da versão, com cada item
coberto por teste ou com o motivo de não se aplicar, e a
[revisão de segurança da fase](../operacao/063-revisao-de-seguranca-da-fase.md) acrescenta os que
cada fase fecha. As ameaças que esses testes respondem estão no
[modelo de ameaça](023-modelo-de-ameaca.md).

| Item | O que se verifica | Teste |
|---|---|---|
| V1.2.4 | Consulta parametrizada, sem texto concatenado | Exemplos da regra em `tools/ci/tests/semgrep/sql.cs` e `tools/ci/tests/semgrep/sql.py` |
| V2.3.3 | Operação inteira ou desfeita | `ApprovalCancelledLeavesTheBatchOpenAndUnreviewed`; `RejectionCancelledLeavesEveryItemInPlace` |
| V2.3.4 | Recurso único não é tomado duas vezes | `TwoWorkersTakeEachQueuedItemOnce`; `SecondAuthorizationWhileOneIsValidIsRefused`; `TwoRevealPostsAtOnceRevealOnce` |
| V3.3.1 | Cookie Secure com prefixo `__Host-` | `CookieIssuedIsSecureHttpOnlyStrictForTheWholeHostAndHasNoDomain` |
| V3.3.2 | Cookie SameSite | `CookieOfTheEntryIsSecureHttpOnlyStrictForTheWholeHostWithNoDomainAndNoExpiry` |
| V3.3.3 | Prefixo `__Host-` | `CookieIssuedIsSecureHttpOnlyStrictForTheWholeHostAndHasNoDomain` |
| V3.4.4 | nosniff em toda resposta | `AnAnswerOfARouteCarriesEveryHeader`; `ARefusalOfTheGateCarriesEveryHeader` |
| V3.4.5 | Referrer-Policy em toda resposta | `AnAnswerOfARouteCarriesEveryHeader`; `ARefusalOfTheGateCarriesEveryHeader` |
| V3.4.6 | frame-ancestors em toda resposta | `AnAnswerOfARouteCarriesEveryHeader`; `ARefusalOfTheGateCarriesEveryHeader` |
| V3.7.2 | A volta depois da entrada só leva a caminho local: outro host, duas barras, barra invertida, quebra de linha ou caractere fora do ASCII são ignorados | `OriginWithAnotherHostOrTwoSlashesIsIgnored` |
| V5.2.1 | Arquivo acima do limite é recusado | `AContentPastTheLimitIsRefusedAtTheFirstByteExceedingAndNothingMoreIsRead`; `FileFarPastTheLimitIsRecordedAsTooLargeAndAnsweredByTheScreen` |
| V5.2.2 | O conteúdo confirma o formato | `AFormatTheContentDoesNotConfirmIsRefusedWhateverTheNameSays` |
| V5.3.2 | Nome do arquivo não vira caminho | Exemplos da regra em `tools/ci/tests/semgrep/path.cs` e `tools/ci/tests/semgrep/path.py` |
| V5.4.1 | O nome do arquivo baixado é dado pelo servidor no `Content-Disposition`, e nenhum nome pedido é usado; a retirada da exportação é a única rota de download | `AnswerIsNeverCached` |
| V5.4.2 | O nome do arquivo baixado é fixo, com o número do pedido, sem texto escrito por pessoa | `AnswerIsNeverCached` |
| V6.2.1 | Senha de pelo menos 15 caracteres | `FifteenCharactersOutsideTheListAreAdmitted`; `FourteenCharactersAreRefusedAsWeak` |
| V6.2.2 | A pessoa troca a própria senha | `ARightCurrentPasswordChangesItEndsTheOtherSessionsKeepsTheOneThatAskedAndTheEventSaysHowMany` |
| V6.2.3 | A troca pede a senha atual | `AWrongCurrentPasswordIsRefusedWithTheSameTextChangesNothingEndsNoSessionAndCountsInTheDelayOfTheEntry` |
| V6.2.5 | Sem regra de composição | `FifteenCharactersOutsideTheListAreAdmitted`; `FifteenCodePointsOutsideTheBasicPlaneAreAdmitted` |
| V6.2.6 | Campo de senha mascarado | `ThePageAsksForTheCurrentAndTheNewPasswordWithTheRightAutocompleteAndTheFocusOnTheFirstField` |
| V6.2.9 | Senha longa admitida | `AVeryLongPasswordOutsideTheListIsAdmitted` |
| V6.3.1 | Contenção de tentativa em massa | `EightEntriesInParallelFromOneOriginWithTheCheckBlockedLetNoMoreThanFourReachIt`; `AnEntryThatIsNotCheckedStillCountsAsARefusalSoTheDelayKeepsRising` |
| V6.4.1 | Link de reposição guardado só pelo resumo, de uso único, com prazo, e só o mais novo vale | `LinkKeepsOnlyTheDigest`; `LinkDefinesOnce`; `OnlyTheNewestLinkDefines`; `UsedExpiredOrSupersededLinkGetsTheUniformRefusal` |
| V6.4.3 | A reposição pelo administrador nunca alcança a própria senha, que se troca na própria conta com a atual: a rota e o serviço recusam | `TheAdministratorAskingTheResetOfTheirOwnPasswordGetsTheAnswerOfARouteThatDoesNotExistAndNoLink`; `TheServiceRefusesTheResetOfTheOwnPasswordAndChangesNothing` |
| V7.2.1 | Sessão conferida no servidor | `RequestWithAnIdentifierNoSessionHasGetsTheSame401` |
| V7.3.1 | Limite de inatividade | `SessionWithoutActivityForMoreThanTheIdleLimitIsRefusedWithTheIdentifierIntact` |
| V7.3.2 | Limite absoluto | `SessionInContinuousUseIsRefusedOnceTheAbsoluteLimitPasses`; `ActivityDoesNotRenewTheAbsoluteLimit` |
| V7.4.1 | Sessão encerrada não volta | `SessionClosedByWhoUsedItIsRefusedWhenTheSameIdentifierComesBack`; `TheExitEndsTheSessionOnTheServerAndTheIdentifierPresentedAgainIsAnAnswerWithNoSession` |
| V7.4.2 | Pessoa desativada perde as sessões | `Ca4ThePersonDeactivatedLosesTheSessionAndTheEntryAndKeepsWhatTheySignedWithTheChainVerifying` |
| V7.4.3 | Troca de senha encerra as outras sessões | `Ca2AChangeAcceptedEndsTheOtherSessionsAtOnceKeepsTheCurrentOneAndTellsHowManyEndedWithNoPasswordAnywhere` |
| V8.2.1 | Rota exige a função | `DrawingWithoutCurationIsRefused`; `SubmissionWithoutCurationIsRefusedAndWritesNothing`; `ASessionOfAnotherFunctionGetsTheAnswerOfARouteThatDoesNotExist` |
| V8.2.2 | Dado só de quem tem o domínio ou é dono | `SessionThatDeclaresADomainSeesItsRowsAndNoneOfTheOther`; `TheActRefusesASessionOfAnotherPersonAndAnIdentifierThatIsNoListingAndEndsNothing` |
| V8.2.3 | Acesso por campo: acervo e andamento sem coluna de texto, avaliação sem texto por rota nenhuma | `CollectionReadsNoTextColumn`; `MetricsReadNoTextColumn`; `EvaluationReachesNoTextByAnyRoute` |
| V8.3.1 | Recusa no servidor | `APageRequestWithNoSessionGoesToTheEntryWith303WhetherTheRouteExistsOrNot`; `MarkingWithoutCurationIsRefused` |
| V8.4.1 | Um domínio não alcança outro | `SessionThatDeclaresADomainSeesItsRowsAndNoneOfTheOther`; `WritingARowOfAnotherDomainIsRefusedByTheDatabase` |
| V11.3.2 | AES-GCM | `ContentSealedWithTheRightKeyAndTheHeaderAsAssociatedDataIsOpened`; `EnvelopeHasTheSizeOfItsHeaderNonceContentAndTag` |
| V11.3.3 | Cifra autenticada | `EnvelopeWithTheTagChangedIsRefused`; `EnvelopeWithAnyByteChangedIsRefused` |
| V11.4.2 | Senha guardada por PBKDF2 | `KnownVectorOfPbkdf2WithSha256IsReproduced`; `FactorBelowTheFloorOfARealInstallationIsRefusedNamingTheKeyTheMinimumAndTheKindOfInstallation` |
| V12.2.1 | Navegador só por canal cifrado | `RequestInClearToTheEncryptedPortGetsNoContent`; `AddressInClearIsRefusedNamingTheKeyAndTheValue` |
| V12.3.2 | Certificado do servidor verificado | `ConnectionStringAsksForAnEncryptedChannelWithTheServerVerifiedByName`; `ServerWithACertificateItSignedItselfIsRejectedByTheHandlerTheHostSendsWithAndNeverGetsTheSeal` |
| V13.2.2 | Banco com o menor privilégio | `ApplicationRoleHoldsNoExcessPrivilege`; `SuperuserIsRefusedNamingTheAttribute`; `StartWithTheOwnerRoleIsRefusedByThePrivilegeCheck` |
| V13.3.2 | Arquivo da chave só do dono | `AnyBitOfGroupOrOthersIsRefusedNamingTheModeInOctal`; `FileOnWindowsOpenToUsersIsRefusedByTheSourceNamingTheFile` |
| V14.2.2 | Identidade revelada fora de cache | `RevealedValueIsInNoTableLogOrCache` |
| V14.3.2 | `Cache-Control: no-store` em toda resposta | `AnAnswerOfARouteCarriesEveryHeader`; `ARefusalOfTheGateCarriesEveryHeader`; `AnAddressThatLeadsNowhereCarriesEveryHeader` |
| V15.3.3 | A gravação da anotação, pelo JSON e pelo formulário, ignora a procedência e o escopo enviados e grava os que o núcleo deriva | `ProvenanceSentByTheClientIsIgnored`; `AcceptanceSentByTheFormWithNothingSuggestedIsIgnored`; `CreationSentByTheFormOfWhatWasSuggestedIsIgnored`; `ScopeSentByTheClientIsIgnored` |
| V16.2.5 | Segredo do link fora do log e da cadeia; endereço de e-mail e link fora do log; caminho pedido fora da cadeia | `SecretIsInNoLogNorEvent`; `FailedSendingOffersManualDeliveryAndLogsNoAddressNorLink`; `RefusalEventCarriesTheTemplateNeverThePath` |
| V16.3.1 | Entrada aceita e recusada registradas | `AnAcceptedAttemptIsARowAndAnEventAuthoredByThePersonWhoSignedIn`; `ARefusalForAWrongPasswordIsAuthoredByThePerson` |
| V16.3.2 | Acesso negado registrado na cadeia, com quem pediu; a recusa concorrente do mesmo minuto é admitida quando a primeira não chegou à cadeia, e desiste depois do prazo da espera | `ExpiredGrantAttemptIsRecordedWithWho`; `RouteThatDeclaresNoAccessIsRecordedWithItsReason`; `EveryMappedRouteDeniesASessionWithoutGrant`; `OfTwoRefusalsWaitingOnAFirstNotTakenOnlyOneGoes`; `ARefusalThatWaitsOnAWritingThatNeverEndsGivesUpAtTheDeadlineWithoutTheChain` |
| V16.4.1 | Log sem injeção de linha | `LineBreaksInTheMessageAreFlattened` |
| V16.5.1 | Erro sem detalhe interno | `APageThatFailsIsA500OnTheBasePageWithNothingOfTheFailure`; `ARequestThatDoesNotAskForAPageIsA500WithNoBodyAndEveryHeader` |
| V16.5.2 | Dependência fora degrada com segurança | `LanguageServiceDownRejectsTheBatchAsAnalysisUnavailable`; `DatabaseLostWhileWritingAnswersThatNothingWasKept` |
| V16.5.3 | Falha fecha, não abre | `BrokenChainRefusesNewAuthorizations`; `BatchRejectedForAnalysisLeavesNoPseudonymizedText` |
