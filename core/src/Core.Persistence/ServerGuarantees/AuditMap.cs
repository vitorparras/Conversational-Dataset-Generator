using Core.Persistence.Custody;

namespace Core.Persistence.ServerGuarantees;

/// <summary>
/// What a step of the chain must leave in the server's audit log: the commands on a table that the steps account for, in the application's role.
/// A table that is not here is seen by the server and listed by the log, but nothing compares it; a step that is not here has to be declared
/// without a table, with its reason, and a test refuses a step that is neither, so that a new step cannot escape the comparison unseen.
/// </summary>
public static class AuditMap
{
    private const string Insert = "INSERT";
    private const string Update = "UPDATE";

    /// <summary>The tables the steps account for. Every change of a person also writes a row to person_change, which is why that table lists all four steps.</summary>
    public static IReadOnlyList<AuditExpectation> Expectations { get; } =
    [
        new("public.person", [Insert], [CustodyStep.PersonCreated]),
        new("public.person", [Update], [CustodyStep.PersonDeactivated, CustodyStep.PersonFunctionChanged]),
        new("public.person_credential", [Insert, Update], [CustodyStep.PersonPasswordSet, CustodyStep.PasswordChanged, CustodyStep.CredentialRecomputed, CustodyStep.PasswordResetIssued]),
        new("public.sign_in_attempt", [Insert], [CustodyStep.SignInAccepted, CustodyStep.SignInRefused]),
        new(
            "public.person_change",
            [Insert],
            [CustodyStep.PersonCreated, CustodyStep.PersonDeactivated, CustodyStep.PersonFunctionChanged, CustodyStep.PersonPasswordSet, CustodyStep.PasswordChanged]),
        new("content.item_text", ["SELECT"], [CustodyStep.RawTextRead, CustodyStep.SanitizedTextRead, CustodyStep.OccurrencesRead, CustodyStep.PseudonymizedTextRead, CustodyStep.ItemCleared]),
        new("content.reversal_map", ["SELECT"], [CustodyStep.ReversalEntriesRead]),
        new("content.batch_origin", Of("SELECT"), Of(CustodyStep.OriginRead)),
        new("content.item_text", [Update], [CustodyStep.ItemEmptied]),
        new("content.reversal_map", [Update], [CustodyStep.ItemEmptied]),
        new("content.ingestion_batch", Of(Insert), Of(CustodyStep.BatchOpened)),
        new("content.ingestion_batch", Of(Update), Of(CustodyStep.BatchClosed, CustodyStep.BatchSampled, CustodyStep.BatchReviewed)),
        new("public.configuration_change", Of(Insert), Of(CustodyStep.ConfigurationSubmitted)),
    ];

    private static T[] Of<T>(params T[] values) => values;

    /// <summary>The steps that touch no table, each with the reason.</summary>
    public static IReadOnlyDictionary<CustodyStep, string> StepsWithoutTable { get; } = new Dictionary<CustodyStep, string>
    {
        [CustodyStep.Correction] = "é o evento que corrige outro evento: grava só na cadeia e não altera tabela de domínio",
        [CustodyStep.VerifyChain] = "o verificador só lê a cadeia (CustodyStatements.ReadChain) e grava o veredito nela: não toca tabela de domínio",
        [CustodyStep.ItemEmptyingRefused] = "a recusa de esvaziar não altera o conteúdo (o item fica como estava): grava só o evento na cadeia",
        [CustodyStep.EpochRotated] = "a rotação regrava a chave de cada linha antiga, uma instrução por linha, e grava um só evento: os comandos do log não casam com os eventos",
        [CustodyStep.DomainCreated] = "o domínio e os rótulos são escritos com a credencial do dono (não a da aplicação) em tabelas que o mapa não compara: a cadeia guarda o evento",
        [CustodyStep.SealRecorded] = "o selo é lido da cadeia (ChainSealer) e grava só o evento nela: não toca tabela de domínio",
        [CustodyStep.DomainLabelRotated] = "os rótulos da nova geração são escritos com a credencial do dono (não a da aplicação) em tabela que o mapa não compara: a cadeia guarda o evento",
        [CustodyStep.KeyLossDeclared] = "a perda é declarada por quem opera e grava só o evento na cadeia, com a credencial do dono (modo declare-key-loss): não toca tabela de domínio",
        [CustodyStep.RecoveryTested] = "só o evento vai à cadeia, com a credencial do dono (modo record-recovery-test): não toca tabela de domínio",
        [CustodyStep.DomainLabelRevoked] = "a revogação é escrita com a credencial do dono (não a da aplicação) em tabela que o mapa não compara: a cadeia guarda o evento",
        [CustodyStep.DomainRewrapped] = "a recifragem troca só a chave embrulhada das linhas, com a credencial do dono: o evento do lote vai à cadeia, e o conteúdo não é tocado",
        [CustodyStep.VerifyGuarantees] = "a conferência lê o catálogo e a amostra pelos passos de leitura e grava o veredito na cadeia: não toca tabela de domínio",
        [CustodyStep.OwnerWindowOpened] = "a abertura da janela da credencial de dono grava só o evento na cadeia: o que a migração muda é de esquema, não de tabela de domínio",
        [CustodyStep.OwnerWindowClosed] = "o fechamento da janela grava só o veredito na cadeia, depois de verificar a cadeia e conferir as garantias",
        [CustodyStep.Restored] = "a restauração grava as linhas pelas funções do dono, que a cadeia não vê, e termina com este evento depois de verificar a cadeia e conferir as garantias",
        [CustodyStep.RestoreRehearsed] = "o ensaio lê a cadeia (CustodyVerifier) e o catálogo e grava só o resultado nela: não toca tabela de domínio",
        [CustodyStep.ConfigurationApproved] = "a decisão sobre uma alteração de configuração é só o evento na cadeia, que aponta a submissão: não toca tabela de domínio nem o arquivo",
        [CustodyStep.ConfigurationRefused] = "a recusa de uma alteração de configuração é só o evento na cadeia, que aponta a submissão: não toca tabela de domínio nem o arquivo",
        [CustodyStep.ConfigurationInForce] = "o valor em vigor é só o evento na cadeia, escrito pelo núcleo ao partir com o valor aprovado: não toca tabela de domínio nem o arquivo",
        [CustodyStep.ConfigurationNotApplied] = "a alteração que não será aplicada é só o evento na cadeia, escrito pelo núcleo com o motivo: não toca tabela de domínio nem o arquivo",
        [CustodyStep.BatchSanitized] =
            "o evento acompanha a inserção dos itens do lote, que o mapa não compara; a versão dos passos vai uma vez por domínio a uma tabela que o mapa também não compara",
        [CustodyStep.BatchPseudonymized] =
            "o evento acompanha o aceite do lote, cuja mudança o fechamento já conta; os itens, os mapas e os marcadores foram escritos antes, em tabelas que o mapa não compara",
        [CustodyStep.PersonEmailCorrected] =
            "a tabela public.person_email fica fora do mapa: a própria pessoa muda o endereço sem passo da cadeia (política 009), e os comandos do log não casam com os eventos",
        [CustodyStep.SanitizationRerun] = "o pedido de reexecução grava a fila, tabelas que o mapa não compara: a cadeia guarda o evento do pedido",
        [CustodyStep.ItemResanitized] =
            "a reexecução lê o item e o mapa e troca a sanitização, o pseudonimizado e o mapa só quando há o que trocar; o recusado e o superado não alteram a tabela, então os comandos do "
            + "log não casam com os eventos",
        [CustodyStep.ReversalRequested] = "o pedido de reversão grava uma linha em tabela que o mapa não compara: a cadeia guarda o evento do pedido",
        [CustodyStep.ReversalRequestRefused] = "a recusa do pedido não cria linha nenhuma: grava só o evento na cadeia",
        [CustodyStep.ReversalRequestRead] = "a leitura do texto do pedido é um SELECT em tabela que o mapa não compara: a cadeia guarda o evento da leitura",
        [CustodyStep.ReversalAuthorized] = "a autorização grava uma linha em tabela que o mapa não compara: a cadeia guarda o evento da autorização",
        [CustodyStep.ReversalAuthorizationRefused] = "a recusa da autorização não cria linha nenhuma: grava só o evento na cadeia",
        [CustodyStep.ReversalDeclined] = "o declínio do pedido não cria nem altera linha: grava só o evento na cadeia",
        [CustodyStep.ReversalRevealed] = "a revelação grava uma linha em tabela que o mapa não compara; a leitura do mapa que vem depois tem o evento dela",
        [CustodyStep.ReversalDenied] = "a negativa da revelação não cria nem altera linha: grava só o evento na cadeia",
        [CustodyStep.DomainGranted] = "a concessão é escrita com a credencial do dono (não a da aplicação) em tabela que o mapa não compara: a cadeia guarda o evento",
        [CustodyStep.DomainGrantRevoked] = "a revogação da concessão é escrita com a credencial do dono (não a da aplicação) em tabela que o mapa não compara: a cadeia guarda o evento",
        [CustodyStep.AccessRefused] = "a recusa de uma rota não cria nem altera linha: grava só o evento na cadeia",
        [CustodyStep.CustodianDeclared] = "a declaração do responsável é escrita com a credencial do dono (não a da aplicação) em tabela que o mapa não compara: a cadeia guarda o evento",
        [CustodyStep.AnnotationRecorded] = "a anotação grava uma linha em tabela que o mapa não compara: a cadeia guarda o evento da gravação",
        [CustodyStep.ReadingRecorded] = "a leitura por trecho grava linhas em tabelas que o mapa não compara: a cadeia guarda o evento de quem leu",
        [CustodyStep.AssignmentMade] = "a atribuição grava uma linha por item com um evento só por ato e pessoa, então os comandos do log não casam com os eventos",
        [CustodyStep.AssignmentRemoved] = "a retirada altera uma linha por item com um evento só por ato e pessoa, então os comandos do log não casam com os eventos",
        [CustodyStep.AssignmentRefused] = "a recusa da atribuição não cria linha nenhuma: grava só o evento na cadeia",
        [CustodyStep.GlossaryExampleRefused] = "a recusa do exemplo não cria linha nenhuma: grava só o evento na cadeia",
        [CustodyStep.ReportRecorded] = "o relato grava uma linha em tabela que o mapa não compara: a cadeia guarda o evento do relato",
        [CustodyStep.ReportConfirmed] =
            "a confirmação altera o relato, em tabela que o mapa não compara, e troca o pseudonimizado uma vez para todos os relatos do item: os comandos do log não casam com os eventos",
        [CustodyStep.ReportRejected] = "a rejeição do relato altera uma linha em tabela que o mapa não compara: a cadeia guarda o evento da decisão",
        [CustodyStep.TaxonomyChangeDeclared] = "a versão da taxonomia grava uma linha com um evento por categoria declarada, em tabela que o mapa não compara: a cadeia guarda os eventos",
        [CustodyStep.CampaignOpened] = "a abertura grava a campanha, as pessoas e os itens em tabelas que o mapa não compara: a cadeia guarda o evento da abertura",
        [CustodyStep.CampaignClosed] = "o encerramento altera uma linha em tabela que o mapa não compara: a cadeia guarda o evento do encerramento",
        [CustodyStep.DivergenceOpened] = "a divergência grava uma linha junto com a segunda leitura, em tabela que o mapa não compara: a cadeia guarda o evento da abertura",
        [CustodyStep.DivergenceResolved] = "a resolução grava uma linha em tabela que o mapa não compara: a cadeia guarda o evento da resolução",
        [CustodyStep.CampaignRedistributed] = "a redistribuição grava atribuições em tabela que o mapa não compara: a cadeia guarda o evento dela e um por pessoa que recebeu",
        [CustodyStep.CampaignLabelRead] = "a consulta de um código é um SELECT do nome da pessoa, sem tabela de conteúdo de texto: a cadeia guarda o evento da consulta",
        [CustodyStep.MeasurementRecorded] = "a medição grava uma linha em tabela que o mapa não compara: a cadeia guarda o evento da medição",
        [CustodyStep.ExampleWithheld] = "a retirada do exemplo grava uma linha em tabela que o mapa não compara: a cadeia guarda o evento da retirada",
        [CustodyStep.TaxonomyExamplesChecked] = "a conferência da versão que volta a valer não cria linha nenhuma: grava só o evento na cadeia",
        [CustodyStep.OpinionIssued] = "o parecer grava uma linha em tabela que o mapa não compara: a cadeia guarda o evento do parecer",
        [CustodyStep.LanguageServiceRestarted] = "a religação do serviço de linguagem não cria linha nenhuma: grava só o evento na cadeia",
        [CustodyStep.LanguageServiceNotRestarted] = "a tentativa que não religou o serviço de linguagem não cria linha nenhuma: grava só o evento na cadeia",
        [CustodyStep.DateShiftDrawn] = "o sorteio do deslocamento das datas grava uma linha em tabela que o mapa não compara: a cadeia guarda o evento do sorteio",
        [CustodyStep.ExportRequested] = "o pedido de exportação grava uma linha em tabela que o mapa não compara: a cadeia guarda o evento do pedido",
        [CustodyStep.ExportApproved] = "a aprovação da exportação grava uma linha em tabela que o mapa não compara: a cadeia guarda o evento da decisão",
        [CustodyStep.ExportRefused] = "a recusa da exportação grava uma linha em tabela que o mapa não compara: a cadeia guarda o evento da decisão",
        [CustodyStep.ExportProduced] = "a produção pronta da exportação fecha uma linha em tabela que o mapa não compara: a cadeia guarda o evento da produção",
        [CustodyStep.ExportBlocked] = "a produção bloqueada da exportação fecha uma linha em tabela que o mapa não compara: a cadeia guarda o evento do bloqueio",
        [CustodyStep.ExportReleased] = "a liberação de um trecho muda uma linha em tabela que o mapa não compara: a cadeia guarda o evento da liberação",
        [CustodyStep.ExportDelivered] = "a retirada da exportação grava uma linha em tabela que o mapa não compara: a cadeia guarda o evento da entrega",
        [CustodyStep.TamperingRecorded] = "o registro de adulteração não muda tabela: só a cadeia o guarda",
        [CustodyStep.TamperingDecided] = "a decisão de voltar a exportar não muda tabela: só a cadeia a guarda",
        [CustodyStep.ExportRequestRead] = "a leitura de quem recebe e do contrato é um SELECT em tabela que o mapa não compara: a cadeia guarda o evento da leitura",
        [CustodyStep.FreeTextConfirmed] = "a confirmação do texto acompanha a linha do verbete ou do critério, em tabela que o mapa não compara: a cadeia guarda o evento",
        [CustodyStep.GlossaryEntryWritten] = "o verbete grava uma linha em tabela que o mapa não compara: a cadeia guarda o evento de quem escreveu",
        [CustodyStep.GlossaryDoubtRaised] = "a dúvida grava uma linha em tabela que o mapa não compara: a cadeia guarda o evento de quem levantou",
        [CustodyStep.CriterionDecided] = "a decisão de critério grava uma linha em tabela que o mapa não compara: a cadeia guarda o evento de quem decidiu",
        [CustodyStep.GlossaryEntryCounted] = "a contagem dos verbetes de antes do evento é da migração: só a cadeia a guarda",
        [CustodyStep.GlossaryDoubtCounted] = "a contagem das dúvidas de antes do evento é da migração: só a cadeia a guarda",
        [CustodyStep.CriterionDecisionCounted] = "a contagem das decisões de critério de antes do evento é da migração: só a cadeia a guarda",
        [CustodyStep.MetricsRead] = "a leitura das contagens e das medições é um SELECT em tabelas de conteúdo, sem nenhum texto do acervo: a cadeia guarda o evento da leitura",
    };
}
