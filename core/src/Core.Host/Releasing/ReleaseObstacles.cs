using Core.Export;
using Core.Host.Endpoints;
using Core.Host.Screens;

namespace Core.Host.Releasing;

/// <summary>
/// The words of every refusal, with where each is mended. What was measured by category or label is never told, nor which one it is:
/// compared before and after an item is emptied, it gives back what a person answered.
/// </summary>
internal static class ReleaseObstacles
{
    internal const string Server = "Administração técnica";

    /// <summary>What can be done about the opinion of a campaign that is no longer the last, which no opinion is given on anymore.</summary>
    internal const string Superseded = "Já há uma campanha mais nova, e só a última recebe parecer: esta não sairá mais. Quando a mais nova estiver encerrada, peça o parecer dela e exporte-a.";

    internal static ReleaseObstacle Of(ExportRefusal refusal, ReleaseView view) => refusal.Kind switch
    {
        ExportRefusalKind.WithoutOpinion => OfOpinion("Sem parecer", "A campanha não tem parecer.", "A Avaliação pode emitir.", view),
        ExportRefusalKind.OutdatedOpinion => OfOpinion("Parecer desatualizado", "O conjunto, ou a forma de contá-lo, mudou depois dele.", "A Avaliação pode emitir outro.", view),
        ExportRefusalKind.NotReady when refusal.Measured > 0 =>
            OfOpinion("Item à espera", $"{ItemsOf(refusal)} sem todas as leituras, em divergência ou fora sem motivo registrado.", "O parecer mostra quais.", view),
        ExportRefusalKind.NotReady => OfOpinion("Parecer não está pronto", "Falta uma conferência.", "O parecer mostra qual.", view),
        ExportRefusalKind.OpenReport => new("Relato de dado pessoal aberto", refusal.Measured == 1 ? "1 relato" : $"{CampaignFacts.Number((long)(refusal.Measured ?? 0))} relatos", "Relatos", ScreenPaths.Reports),
        ExportRefusalKind.HeldText => new("Texto retido", $"{ItemsOf(refusal)} à espera de nova sanitização", RerunScreen.Title, ScreenPaths.Rerun),
        ExportRefusalKind.ForeignLabel => OfCampaign("Rótulo fora da versão", "Há rótulo que a versão da campanha não tem."),
        ExportRefusalKind.MixedVersions => OfCampaign("Leituras de versões diferentes", $"Versões {NamesOf(refusal)}"),
        ExportRefusalKind.ConditionNotCovered => new("Condição que o contrato não cobre", $"{NamesOf(refusal)}: {ItemsOf(refusal)}", "Neste pedido"),
        ExportRefusalKind.FloorNotDeclared => new("Mínimo não declarado", string.Join(", ", refusal.Names.Select(FloorOf)), Server),
        ExportRefusalKind.TooFewItems => OfLimit("Itens abaixo do mínimo", $"O mínimo é {LimitOf(refusal)}.", view),
        ExportRefusalKind.TooFewInCategory => OfLimit("Categoria abaixo do mínimo", $"O mínimo é {LimitOf(refusal)} em cada categoria. A Avaliação vê na Medição quais têm poucas respostas: fale com ela.", view),
        ExportRefusalKind.TooUneven => OfLimit("Categorias desproporcionais", $"A maior pode ter até {LimitOf(refusal)} vezes a menor.", view),
        ExportRefusalKind.StepWithoutACase => OfServer("Conjunto sintético incompleto", refusal),
        ExportRefusalKind.VersionWithoutText => OfServer("Versão da taxonomia sem o texto", refusal),
        ExportRefusalKind.ShiftNotDrawn or ExportRefusalKind.ShiftLost or ExportRefusalKind.ShiftUnread => OfServer("Deslocamento das datas", refusal),
        _ => throw new ArgumentOutOfRangeException(nameof(refusal), refusal.Kind, "A refusal with no words.")
    };

    /// <summary>Whether everything that stops an approved request is mended with the request kept; otherwise only another request leaves.</summary>
    internal static bool CanBeMended(ReleaseView view) => view.Selection.Refusals.All(refusal => refusal.Kind switch
    {
        ExportRefusalKind.WithoutOpinion or ExportRefusalKind.OutdatedOpinion or ExportRefusalKind.NotReady => view.Campaign.IsLast,
        ExportRefusalKind.ConditionNotCovered or ExportRefusalKind.ForeignLabel or ExportRefusalKind.MixedVersions => false,
        _ => true
    });

    /// <summary>The name of a limit of the domain, by the one the rule gives it.</summary>
    internal static string FloorOf(string name) => name switch
    {
        nameof(ExportFloors.Items) => "Itens no total",
        nameof(ExportFloors.PerCategory) => "Itens por categoria",
        _ => "Maior categoria dividida pela menor"
    };

    private static ReleaseObstacle OfOpinion(string name, string fact, string mend, ReleaseView view) => view.Campaign.IsLast
        ? new(name, $"{fact} {mend}", OpinionScreen.Title, ScreenPaths.Opinion)
        : OfCampaign(name, $"{fact} {Superseded}");

    private static ReleaseObstacle OfLimit(string name, string detail, ReleaseView view) =>
        view.Campaign.IsLast ? new(name, detail, OpinionScreen.Title, ScreenPaths.Opinion) : OfCampaign(name, detail);

    private static ReleaseObstacle OfCampaign(string name, string detail) => new(name, detail, CampaignScreen.Title, ScreenPaths.Campaign);

    private static ReleaseObstacle OfServer(string name, ExportRefusal refusal) => new(name, ReleaseWords.Of(refusal)!, Server);

    private static string NamesOf(ExportRefusal refusal) => string.Join(", ", refusal.Names);

    private static string LimitOf(ExportRefusal refusal) => CampaignFacts.Number(refusal.Limit ?? 0);

    private static string ItemsOf(ExportRefusal refusal) => CampaignFacts.ItemsOf((long)(refusal.Measured ?? 0));
}
