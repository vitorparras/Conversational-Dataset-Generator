using System.Globalization;

namespace Core.Host.Endpoints;

/// <summary>The routes of the pages a person walks through, written once so that the forms and the links of the screens and the routes that answer them cannot drift apart.</summary>
internal static class ScreenPaths
{
    internal const string SignIn = "/entrada";
    internal const string FirstOperator = "/primeira-pessoa";
    internal const string SignOut = "/saida";
    internal const string Home = "/";
    internal const string State = "/estado-do-sistema";
    internal const string Configuration = "/configuracao";
    internal const string ConfigurationChanges = "/configuracao/alteracoes";
    internal const string ConfigurationDecision = "/configuracao/alteracoes/decisao";
    internal const string Domains = "/dominios";

    /// <summary>The list of the grants of the domain of work, and the form that grants, renews and revokes one (#601).</summary>
    internal const string Grants = "/concessoes";
    internal const string GrantNew = "/concessoes/nova";
    internal const string GrantRenew = "/concessoes/{id:long}/renovar";
    internal const string GrantRevoke = "/concessoes/{id:long}/revogar";
    internal const string Chain = "/custodia";
    internal const string Tampering = "/custodia/adulteracao";
    internal const string Events = "/auditoria/eventos";
    internal const string ServerLog = "/auditoria/servidor";
    internal const string ChainCheck = "/custodia/verificar";
    internal const string Seal = "/custodia/selo";
    internal const string SealIssue = "/custodia/selo/emitir";
    internal const string SealConfirm = "/custodia/selo/confirmar";
    internal const string Account = "/minha-conta";
    internal const string AccountChange = "/minha-conta/senha";
    internal const string AccountEmail = "/minha-conta/email";
    internal const string AccountEnd = "/minha-conta/sessoes/encerrar";
    internal const string AccountEndOthers = "/minha-conta/sessoes/encerrar-outras";
    internal const string Operators = "/pessoas";
    internal const string OperatorNew = "/pessoas/nova";
    internal const string OperatorEmail = "/pessoas/{id}/email";
    internal const string OperatorReset = "/pessoas/{id}/reposicao";
    internal const string LinkDefine = "/senha/definir";
    internal const string Notices = "/avisos";
    internal const string Campaign = "/campanha";
    internal const string CampaignNew = "/campanha/nova";
    internal const string CampaignReview = "/campanha/conferir";
    internal const string CampaignClose = "/campanha/encerrar";

    /// <summary>Who has what of the campaign, by code; the new draw of what was left; and the lookup of one code, which records who asked.</summary>
    internal const string CampaignAssignment = "/campanha/atribuicao";
    internal const string CampaignRedistribution = "/campanha/atribuicao/redistribuir";
    internal const string CampaignCode = "/campanha/pessoas/{codigo}";
    internal const string Criteria = "/criterios";
    internal const string Glossary = "/glossario";
    internal const string Emptying = "/esvaziamento";
    internal const string EmptyingConfirm = "/esvaziamento/confirmar";
    internal const string Collection = "/acervo";
    internal const string Progress = "/andamento";

    /// <summary>The agreement of the last campaign, the one of the campaign given, and the request that measures it.</summary>
    internal const string Measurement = "/concordancia";
    internal const string MeasurementCampaign = "/concordancia/{id:long}";
    internal const string MeasurementNew = "/concordancia/medir";

    /// <summary>The opinion on the set of the last campaign, and the request of another.</summary>
    internal const string Opinion = "/parecer";
    internal const string OpinionNew = "/parecer/emitir";

    /// <summary>The requests to export the set of a campaign, and the form of another.</summary>
    internal const string Releases = "/exportacoes";
    internal const string ReleaseNew = "/exportacoes/nova";
    internal const string TamperingDecision = "/exportacoes/adulteracao";

    /// <summary>A request as it stands, and the confirmations of who approves it or refuses it.</summary>
    internal const string ReleaseDecision = "/exportacoes/{id:long}/aprovacao";
    internal const string ReleaseApprove = "/exportacoes/{id:long}/aprovar";
    internal const string ReleaseRefuse = "/exportacoes/{id:long}/recusar";

    /// <summary>The production of an export as it stands, and the address that sends it to be produced.</summary>
    internal const string ReleaseProduction = "/exportacoes/{id:long}";

    /// <summary>An export from the asking to the delivery.</summary>
    internal const string ReleaseHistory = "/exportacoes/{id:long}/historico";
    internal const string ReleaseProduce = "/exportacoes/{id:long}/produzir";

    /// <summary>The delivery of an export, before and after it, and the address that hands the file over.</summary>
    internal const string ReleaseDelivery = "/exportacoes/{id:long}/entrega";
    internal const string ReleaseRetrieve = "/exportacoes/{id:long}/retirar";

    /// <summary>The confirmation of who releases one finding of the files of an export.</summary>
    internal const string ReleaseFinding = "/exportacoes/{id:long}/liberar/{finding:long}";
    internal const string Codebook = "/taxonomia";
    internal const string CollectionItem = "/acervo/itens/{id:long}";
    internal const string Reports = "/relatos";
    internal const string Report = "/relatos/{id:long}";
    internal const string ReportRejection = "/relatos/{id:long}/rejeitar";
    internal const string ReportConfirmation = "/relatos/{id:long}/confirmar";
    internal const string WorkList = "/lista";
    internal const string MarkingItem = "/anotar/itens/{id:long}";
    internal const string MarkingDraft = "/anotar/itens/{id:long}/rascunho";
    internal const string MarkingCriteria = "/anotar/itens/{id:long}/criterios";
    internal const string MarkingGlossary = "/anotar/itens/{id:long}/glossario";
    internal const string Divergences = "/arbitragem";
    internal const string Divergence = "/arbitragem/{id:long}";
    internal const string Batches = "/lotes";
    internal const string BatchNew = "/lotes/novo";
    internal const string BatchDetail = "/lotes/{id:long}";
    internal const string BatchDraw = "/lotes/{id:long}/amostra";
    internal const string BatchInterrupted = "/lotes/{id:long}/interrompido";
    internal const string BatchReview = "/lotes/{id:long}/revisao";
    internal const string BatchReviewMark = "/lotes/{id:long}/revisao/itens/{place:int}/revisado";
    internal const string BatchReviewApprove = "/lotes/{id:long}/revisao/aprovar";
    internal const string BatchReviewFinding = "/lotes/{id:long}/revisao/itens/{place:int}/achado";
    internal const string BatchReviewRefusal = "/lotes/{id:long}/revisao/itens/{place:int}/sem-pseudonimizado";
    internal const string BatchReviewWithheld = "/lotes/{id:long}/revisao/itens/{place:int}/retido";
    internal const string Rerun = "/sanitizacao";
    internal const string RerunConfirm = "/sanitizacao/reexecutar";
    internal const string RerunProgress = "/sanitizacao/reexecucoes/{id:long}";
    internal const string ReversalAsk = "/reversao/pedir";
    internal const string ReversalMine = "/reversao/meus-pedidos";
    internal const string ReversalMineOne = "/reversao/meus-pedidos/{id:long}";
    internal const string ReversalReveal = "/reversao/meus-pedidos/{id:long}/revelar";
    internal const string ReversalAuthorize = "/reversao/autorizar";
    internal const string ReversalDecide = "/reversao/autorizar/{id:long}";

    /// <summary>The address of an item of the stock.</summary>
    internal static string CollectionItemOf(long id) => string.Create(CultureInfo.InvariantCulture, $"/acervo/itens/{id}");

    /// <summary>The address of the agreement of a campaign.</summary>
    internal static string MeasurementOf(long id) => string.Create(CultureInfo.InvariantCulture, $"/concordancia/{id}");

    /// <summary>The address of a report of personal data.</summary>
    internal static string ReportOf(long id) => string.Create(CultureInfo.InvariantCulture, $"/relatos/{id}");

    /// <summary>The address that confirms the rejection of a report of personal data.</summary>
    internal static string ReportRejectionOf(long id) => $"{ReportOf(id)}/rejeitar";

    /// <summary>The address that confirms a report of personal data, with the other open reports of its item.</summary>
    internal static string ReportConfirmationOf(long id) => $"{ReportOf(id)}/confirmar";

    /// <summary>The address of an item to annotate.</summary>
    internal static string MarkingItemOf(long id) => string.Create(CultureInfo.InvariantCulture, $"/anotar/itens/{id}");

    /// <summary>The address the draft of an item to annotate is sent to.</summary>
    internal static string MarkingDraftOf(long id) => $"{MarkingItemOf(id)}/rascunho";

    /// <summary>The address that shows the decisions of criterion beside the form of an item to annotate.</summary>
    internal static string MarkingCriteriaOf(long id) => $"{MarkingItemOf(id)}/criterios";

    /// <summary>The address that shows the glossary beside the form of an item to annotate.</summary>
    internal static string MarkingGlossaryOf(long id) => $"{MarkingItemOf(id)}/glossario";

    /// <summary>The address of the detail of a batch.</summary>
    internal static string BatchOf(long id) => string.Create(CultureInfo.InvariantCulture, $"/lotes/{id}");

    /// <summary>The address of the review of the sample of a batch.</summary>
    internal static string BatchReviewOf(long id) => string.Create(CultureInfo.InvariantCulture, $"/lotes/{id}/revisao");

    /// <summary>The address where the sample of a batch is drawn.</summary>
    internal static string BatchDrawOf(long id) => string.Create(CultureInfo.InvariantCulture, $"/lotes/{id}/amostra");

    /// <summary>The address where a batch whose submission was interrupted is rejected.</summary>
    internal static string BatchInterruptedOf(long id) => $"{BatchOf(id)}/interrompido";

    /// <summary>The address where a finding of personal data is told at a place of the sample.</summary>
    internal static string BatchFindingOf(long id, int place) => string.Create(CultureInfo.InvariantCulture, $"/lotes/{id}/revisao/itens/{place}/achado");

    /// <summary>The address where the review refuses a batch at the item of the sample without the pseudonymized text.</summary>
    internal static string BatchRefusalOf(long id, int place) => string.Create(CultureInfo.InvariantCulture, $"/lotes/{id}/revisao/itens/{place}/sem-pseudonimizado");

    /// <summary>The address where the review refuses a batch at the withheld item of the sample.</summary>
    internal static string BatchWithheldOf(long id, int place) => string.Create(CultureInfo.InvariantCulture, $"/lotes/{id}/revisao/itens/{place}/retido");

    /// <summary>The address of the two readings of a divergence.</summary>
    internal static string DivergenceOf(long id) => string.Create(CultureInfo.InvariantCulture, $"/arbitragem/{id}");

    /// <summary>The address where a request of the rerun is followed.</summary>
    internal static string RerunProgressOf(long id) => string.Create(CultureInfo.InvariantCulture, $"/sanitizacao/reexecucoes/{id}");

    /// <summary>The address of a request of the person of the session, as whoever asked follows it.</summary>
    internal static string ReversalMineOf(long id) => string.Create(CultureInfo.InvariantCulture, $"/reversao/meus-pedidos/{id}");

    /// <summary>The address where whoever asked a request authorized reveals its marker.</summary>
    internal static string ReversalRevealOf(long id) => string.Create(CultureInfo.InvariantCulture, $"/reversao/meus-pedidos/{id}/revelar");

    /// <summary>The address where another person of the curation decides a request.</summary>
    internal static string ReversalDecideOf(long id) => string.Create(CultureInfo.InvariantCulture, $"/reversao/autorizar/{id}");

    /// <summary>The address of one of the pages of a request to export.</summary>
    /// <param name="route">The route of the page.</param>
    /// <param name="id">The request.</param>
    internal static string ReleaseOf(string route, long id) => route.Replace("{id:long}", id.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);

    /// <summary>The address that releases a finding of a request to export.</summary>
    internal static string ReleaseFindingOf(long id, long finding) => string.Create(CultureInfo.InvariantCulture, $"/exportacoes/{id}/liberar/{finding}");

    /// <summary>The address where the curation asks who is behind a code of the campaign.</summary>
    internal static string CampaignCodeOf(string code) => $"/campanha/pessoas/{Uri.EscapeDataString(code)}";

    /// <summary>The address where the curation renews a grant.</summary>
    internal static string GrantRenewOf(long id) => string.Create(CultureInfo.InvariantCulture, $"/concessoes/{id}/renovar");

    /// <summary>The address where the curation confirms the revocation of a grant.</summary>
    internal static string GrantRevokeOf(long id) => string.Create(CultureInfo.InvariantCulture, $"/concessoes/{id}/revogar");
}
