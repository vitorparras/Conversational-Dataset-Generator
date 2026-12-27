using System.Globalization;
using Core.Export;
using Core.Host.Endpoints;
using Core.Host.Screens;

namespace Core.Host.Releasing;

/// <summary>The words of every refusal, with where each is mended.</summary>
internal static class ReleaseObstacles
{
    internal const string Server = "Administração técnica";

    /// <summary>What can be done about the opinion of a campaign that is no longer the last, which no opinion is given on anymore.</summary>
    internal const string Superseded = "Já há uma campanha mais nova, e só a última recebe parecer. Encerre a mais nova, peça o parecer dela e exporte-a.";

    private static readonly NumberFormatInfo Format = new() { NumberGroupSeparator = ".", NumberDecimalSeparator = "," };

    internal static ReleaseObstacle Of(ExportRefusal refusal, ReleaseView view) => refusal.Kind switch
    {
        ExportRefusalKind.WithoutOpinion => OfOpinion("Sem parecer", "A campanha não tem parecer.", "A Avaliação pode emitir.", view),
        ExportRefusalKind.OutdatedOpinion => OfOpinion("Parecer desatualizado", "O conjunto mudou depois dele.", "A Avaliação pode emitir outro.", view),
        ExportRefusalKind.NotReady when refusal.Measured > 0 =>
            OfOpinion("Item à espera", $"{ItemsOf(refusal)} sem todas as leituras, em divergência ou fora sem motivo registrado.", "O parecer mostra quais.", view),
        ExportRefusalKind.NotReady => OfOpinion("Parecer não está pronto", "Falta uma conferência.", "O parecer mostra qual.", view),
        ExportRefusalKind.OpenReport => new("Relato de dado pessoal aberto", refusal.Measured == 1 ? "1 relato" : $"{NumberOf(refusal.Measured)} relatos", "Relatos", ScreenPaths.Reports),
        ExportRefusalKind.HeldText => new("Texto retido", $"{ItemsOf(refusal)} à espera de nova sanitização", RerunScreen.Title, ScreenPaths.Rerun),
        ExportRefusalKind.ForeignLabel => OfCampaign("Rótulo fora da versão", $"{NamesOf(refusal)}: {ItemsOf(refusal)}"),
        ExportRefusalKind.MixedVersions => OfCampaign("Leituras de versões diferentes", MixedOf(refusal, view)),
        ExportRefusalKind.ConditionNotCovered => new("Condição que o contrato não cobre", $"{NamesOf(refusal)}: {ItemsOf(refusal)}", "Neste pedido"),
        ExportRefusalKind.FloorNotDeclared => new("Mínimo não declarado", string.Join(", ", refusal.Names.Select(FloorOf)), Server),
        ExportRefusalKind.TooFewItems => OfCampaign("Itens abaixo do mínimo", $"{NumberOf(refusal.Measured)} de {NumberOf(refusal.Limit)}"),
        ExportRefusalKind.TooFewInCategory =>
            OfCampaign("Categoria abaixo do mínimo", $"{DivergenceTexts.NameOf(refusal.Names[0], view.InForce)}: {NumberOf(refusal.Measured)} de {NumberOf(refusal.Limit)}"),
        ExportRefusalKind.TooUneven => OfCampaign("Categorias desproporcionais", $"A maior tem {NumberOf(refusal.Measured)} vezes a menor; o limite é {NumberOf(refusal.Limit)}."),
        ExportRefusalKind.StepWithoutACase => OfServer("Conjunto sintético incompleto", refusal),
        ExportRefusalKind.VersionWithoutText => OfServer("Versão da taxonomia sem o texto", refusal),
        ExportRefusalKind.ShiftNotDrawn or ExportRefusalKind.ShiftLost or ExportRefusalKind.ShiftUnread => OfServer("Deslocamento das datas", refusal),
        _ => throw new ArgumentOutOfRangeException(nameof(refusal), refusal.Kind, "A refusal with no words.")
    };

    /// <summary>The name of a limit of the domain, by the one the rule gives it.</summary>
    internal static string FloorOf(string name) => name switch
    {
        nameof(ExportFloors.Items) => "Itens no total",
        nameof(ExportFloors.PerCategory) => "Itens por categoria",
        _ => "Maior categoria dividida pela menor"
    };

    /// <summary>A ratio is rounded up, so that one over the limit is never told as the limit.</summary>
    internal static decimal Shown(decimal ratio) => Math.Ceiling(ratio * 100) / 100;

    internal static string NumberOf(decimal? value) => Shown(value ?? 0).ToString("#,0.##", Format);

    private static ReleaseObstacle OfOpinion(string name, string fact, string mend, ReleaseView view) => view.Campaign.IsLast
        ? new(name, $"{fact} {mend}", OpinionScreen.Title, ScreenPaths.Opinion)
        : OfCampaign(name, $"{fact} {Superseded}");

    private static ReleaseObstacle OfCampaign(string name, string detail) => new(name, detail, CampaignScreen.Title, ScreenPaths.Campaign);

    private static ReleaseObstacle OfServer(string name, ExportRefusal refusal) => new(name, ReleaseWords.Of(refusal)!, Server);

    private static string MixedOf(ExportRefusal refusal, ReleaseView view) => refusal.Details.Count == 0
        ? $"Versões {NamesOf(refusal)}"
        : $"Versões {NamesOf(refusal)}; mudaram entre elas: {string.Join(", ", refusal.Details.Select(category => DivergenceTexts.NameOf(category, view.InForce)))}";

    private static string NamesOf(ExportRefusal refusal) => string.Join(", ", refusal.Names);

    private static string ItemsOf(ExportRefusal refusal) => CampaignFacts.ItemsOf((long)(refusal.Measured ?? 0));
}
