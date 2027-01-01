using Core.Export;
using Core.Host.Releasing;
using Core.Host.Screens;
using Core.Ingestion.Contracts.Residue;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Content.Reading;
using Core.Persistence.Custody;

namespace Core.Host.Tests.Releasing;

/// <summary>What the screen of the request to export draws, each selection given by the rule of production over a closed campaign.</summary>
internal static class ReleaseCase
{
    internal const string Strict = "zqx_restrita";
    internal const string Open = "zqx_aberta";
    internal const string A = "zqx-cat-a";
    internal const string B = "zqx-cat-b";
    internal const string Version = "ensaio-1";
    internal const string Recipient = "zqx-quem-recebe";
    internal const string Contract = "zqx-referencia";

    /// <summary>The mark of the file that was taken.</summary>
    internal const string Mark = "BCDFGHJKLMNP";

    internal static readonly ExportFloors Floors = new(4, 2, 3);

    internal static readonly ClosedCampaign Campaign = new(7, 2, Version, Day, IsLast: true);

    /// <summary>Six items under two conditions, one of them left out.</summary>
    internal static readonly ExportStanding Standing = new(
        Version, OpinionStanding.Ready, [Item(1, A, Open), Item(2, A, Open), Item(3, A, Strict), Item(4, B, Open), Item(5, B, Open), Item(6, B, Open) with { LeftOut = ExportItem.Emptied }])
    {
        Versions = [new ExportVersion(Version, [new(A, "aa"), new(B, "bb")], []) { HasText = true }],
        Shift = ShiftStanding.Kept,
        StepsWithoutACase = []
    };

    /// <summary>A set stopped by everything that can stop one at once.</summary>
    internal static readonly ExportStanding Blocked = Standing with
    {
        StepsWithoutACase = ["zqx_etapa"],
        Opinion = OpinionStanding.Outdated,
        OpenReports = 2,
        HeldTexts = 1,
        Shift = ShiftStanding.NotDrawn
    };

    /// <summary>A set with one item no one decided yet.</summary>
    internal static readonly ExportStanding Waiting = Standing with { Opinion = OpinionStanding.NotReady, Pending = ["ZQXI"] };

    /// <summary>What was typed, whole, for the campaign shown.</summary>
    internal static readonly ReleaseAsked Typed = new() { Campaign = Campaign.Id, Recipient = Recipient, Contract = Contract, Condition = Strict };

    /// <summary>A request of another person for the set of <see cref="Standing"/>, whose check found nothing.</summary>
    internal static readonly AskedExport Asked = new()
    {
        Id = 12,
        Campaign = Campaign.Id,
        Condition = Strict,
        LeavesOut = false,
        Digest = View(Standing).Selection.Digest!,
        Totals = new ExportTotals(5, 1, 1),
        RequestedBy = Requester,
        RequestedAt = Day,
        Check = ExportCheckOutcome.Clear,
        Standing = ExportRequestStanding.Waiting
    };

    internal static readonly AskedExport Approved = Asked with { Standing = ExportRequestStanding.Approved, ValidUntil = Day.AddDays(7) };

    /// <summary>A request approved, produced and taken by who asked for it.</summary>
    internal static readonly AskedExport Delivered = Approved with
    {
        Run = new ExportRunStanding(5, Day, null, $"abcdef012345{new string('6', 52)}", 41),
        Handover = new ExportHandover(Mark, Day.AddDays(1), new string('7', 64))
    };

    /// <summary>What the chain keeps of the one delivered, with two items whose text was taken away.</summary>
    internal static readonly AskedExport Told = Delivered with
    {
        Totals = new ExportTotals(1186, 40, 2),
        Acts =
        [
            new ExportEvent(CustodyStep.ExportRequested, "zqx-pessoa-a", Day.AddDays(-1)), new ExportEvent(CustodyStep.ExportApproved, "zqx-pessoa-b", Day.AddHours(-5)),
            new ExportEvent(CustodyStep.ExportBlocked, null, Day.AddHours(-3)), new ExportEvent(CustodyStep.ExportReleased, "zqx-pessoa-b", Day.AddHours(-2)),
            new ExportEvent(CustodyStep.ExportProduced, null, Day.AddHours(-1)),
            new ExportEvent(CustodyStep.ExportDelivered, "zqx-pessoa-a", Day.AddDays(1))
        ]
    };

    internal static readonly AskedExport Refused = Asked with { Standing = ExportRequestStanding.Refused, Reason = ExportRefusalReason.WrongRecipient };

    /// <summary>A request whose check found an item that stops the production.</summary>
    internal static readonly AskedExport Stopped = Asked with { Check = ExportCheckOutcome.Blocked, Findings = [new ListedFinding(1240, ResidueKind.Document, false)] };

    /// <summary>What the request asked for, with the text of its last item taken away since.</summary>
    internal static readonly ExportStanding Emptied = Standing with
    {
        Opinion = OpinionStanding.Outdated,
        Items = [.. Standing.Items.Select((item, at) => at == 0 ? item with { LeftOut = ExportItem.Emptied, IsEmptied = true } : item)]
    };

    /// <summary>What the request asked for, with each thing that asking again does not mend.</summary>
    internal static readonly ExportStanding Unmended = Standing with { Opinion = OpinionStanding.Outdated, OpenReports = 2, HeldTexts = 3 };

    /// <summary>The page of a request in each state, as whoever did not ask for it reads it, but for the ones that say so.</summary>
    internal static IReadOnlyDictionary<string, IDictionary<string, object?>> Decisions { get; } = new Dictionary<string, IDictionary<string, object?>>(StringComparer.Ordinal)
    {
        ["decidir"] = Deciding(new ReleaseDecision(Asked, View(Standing)), Opened),
        ["decidir-barra"] = Deciding(new ReleaseDecision(Stopped, View(Standing)), Opened),
        ["decidir-conferindo"] = Deciding(new ReleaseDecision(Asked with { Check = null }, View(Standing)), Opened),
        ["decidir-mudou"] = Deciding(new ReleaseDecision(Asked, View(Emptied)), Opened),
        ["decidir-impedida"] = Deciding(new ReleaseDecision(Asked, View(Waiting)), Opened),
        ["decidir-sem-registro"] = Deciding(new ReleaseDecision(Asked, View(Standing)), new ExportParties(ContentReadOutcome.NotRecorded)),
        ["decidir-conferencia-mudou"] = Deciding(new ReleaseDecision(Asked with { Check = ExportCheckOutcome.Changed }, View(Unmended)), Opened),
        ["proprio"] = Deciding(new ReleaseDecision(Asked, null), isOwn: true),
        ["proprio-recusado"] = Deciding(new ReleaseDecision(Refused, null), isOwn: true),
        ["aprovado"] = Deciding(new ReleaseDecision(Approved, View(Standing)), isJustDecided: true),
        ["aprovado-mudou"] = Deciding(new ReleaseDecision(Approved, View(Emptied)), isOwn: true),
        ["aprovado-impedido"] = Deciding(new ReleaseDecision(Approved, View(Unmended)), isOwn: true),
        ["aprovado-sem-saida"] = Deciding(new ReleaseDecision(Approved, Superseded(Unmended)), isOwn: true),
        ["aprovado-nao-medido"] = Deciding(new ReleaseDecision(Approved, null), isOwn: true),
        ["vencido"] = Deciding(new ReleaseDecision(Approved with { Standing = ExportRequestStanding.Expired }, null))
    };

    /// <summary>The page of the production in each state, as whoever asked for it reads it.</summary>
    internal static IReadOnlyDictionary<string, IDictionary<string, object?>> Productions { get; } = new Dictionary<string, IDictionary<string, object?>>(StringComparer.Ordinal)
    {
        ["produzir"] = Producing(null),
        ["produzindo"] = Producing(OpenRun, new ReleaseProgressNote(ExportRunCheck.Opinion)),
        ["produzindo-espera"] = Producing(OpenRun, new ReleaseProgressNote(ExportRunCheck.Seal) { IsPutOff = true }),
        ["cadeia-quebrada"] = Producing(OpenRun, new ReleaseProgressNote(ExportRunCheck.Chain) { IsPutOff = true }, brokenAt: 41),
        ["parou-selo"] = Producing(StoppedAt(ExportRunCheck.Seal), new ReleaseProgressNote(ExportRunCheck.Seal) { IsUnsealed = true }),
        ["parou-selo-reinicio"] = Producing(StoppedAt(ExportRunCheck.Seal)),
        ["parou-cedo"] = new Dictionary<string, object?>(Producing(StoppedAt(ExportRunCheck.Seal))) { [nameof(ReleaseProductionScreen.Wait)] = 42 },
        ["parou-aprovacao-reinicio"] = Producing(StoppedAt(ExportRunCheck.Request), now: View(Unmended)),
        ["parou-dado-pessoal-reinicio"] = Producing(StoppedAt(ExportRunCheck.Residue), now: View(Unmended)),
        ["parou-mudou"] = Producing(StoppedAt(ExportRunCheck.Request), new ReleaseProgressNote(ExportRunCheck.Request) { View = View(Emptied) }, View(Emptied)),
        ["parou-recorte"] = Producing(StoppedAt(ExportRunCheck.Reports), new ReleaseProgressNote(ExportRunCheck.Reports) { View = View(Standing with { OpenReports = 2, Shift = ShiftStanding.NotDrawn }) }),
        ["parou-dado-pessoal"] = Producing(
            StoppedAt(ExportRunCheck.Residue),
            new ReleaseProgressNote(ExportRunCheck.Residue) { View = View(Standing), Warnings = [ResidueKind.SuspectedName, ResidueKind.Year], Unanswered = 3 },
            kept: new KeptFindings([InItem, OutsideThem], true)),
        ["produzida"] = Producing(MadeRun, new ReleaseProgressNote(ExportRunCheck.Cases) { View = View(Standing), Warnings = [ResidueKind.SuspectedName, ResidueKind.Year], Unanswered = 3 })
    };

    /// <summary>The page of the delivery in each state, as whoever asked for it reads it, unless it says another person does.</summary>
    internal static IReadOnlyDictionary<string, IDictionary<string, object?>> Deliveries { get; } = new Dictionary<string, IDictionary<string, object?>>(StringComparer.Ordinal)
    {
        ["entrega"] = Delivering(parties: Opened),
        ["entrega-feita"] = Delivering(refusal: ReleaseHandoverOutcome.AlreadyTaken, request: Delivered),
        ["entrega-de-outra"] = Delivering(isOwn: false),
        ["entrega-vencida"] = Delivering(refusal: ReleaseHandoverOutcome.Ended),
        ["entrega-mudou"] = Delivering(refusal: ReleaseHandoverOutcome.Changed),
        ["entrega-impedida"] = Delivering(refusal: ReleaseHandoverOutcome.Impeded),
        ["entrega-atualizada"] = Delivering(refusal: ReleaseHandoverOutcome.Outdated),
        ["entrega-parou"] = Delivering(refusal: ReleaseHandoverOutcome.Stopped),
        ["entrega-coincidiu"] = Delivering(refusal: ReleaseHandoverOutcome.Coincided),
        ["entrega-sem-registro"] = Delivering(refusal: ReleaseHandoverOutcome.NotRecorded),
        ["entrega-nao-aberta"] = Delivering(parties: new ExportParties(ContentReadOutcome.LabelMissing, null, null)),
        ["entrega-adulterada"] = Delivering(isTampered: true),
        ["entrega-feita-de-outra"] = Delivering(refusal: ReleaseHandoverOutcome.AlreadyTaken, request: Delivered, isOwn: false),
        ["entrega-adulterada-vencida"] = Delivering(refusal: ReleaseHandoverOutcome.Ended, isTampered: true),
        ["entrega-adulterada-mudou"] = Delivering(refusal: ReleaseHandoverOutcome.Changed, isTampered: true),
        ["entrega-adulterada-feita"] = Delivering(refusal: ReleaseHandoverOutcome.AlreadyTaken, request: Delivered, isTampered: true),
        ["entrega-adulterada-atualizada"] = Delivering(refusal: ReleaseHandoverOutcome.Outdated, isTampered: true),
        ["entrega-adulterada-sem-registro"] = Delivering(refusal: ReleaseHandoverOutcome.NotRecorded, isTampered: true)
    };

    /// <summary>The page of each state, by the name of its address.</summary>
    internal static IReadOnlyDictionary<string, (ReleaseView? View, ReleaseAsked? Asked)> States { get; } = new Dictionary<string, (ReleaseView? View, ReleaseAsked? Asked)>(StringComparer.Ordinal)
    {
        ["pronta"] = (View(Standing), null),
        ["impedida"] = (View(Blocked, floors: new ExportFloors(40, 9, 1)), null),
        ["a-espera"] = (View(Waiting), null),
        ["sem-minimo"] = (View(Standing, floors: new ExportFloors(null, null, null)), null),
        ["faltou"] = (View(Standing), Typed with { Recipient = "", Contract = "", Condition = "" }),
        ["condicao"] = (View(Standing, Open), Typed with { Condition = Open }),
        ["sem-campanha"] = (null, null)
    };

    /// <summary>A finding in an item, and one outside them, both to be released.</summary>
    internal static KeptFinding InItem => new(7, 1240, new FoundStretch("itens.jsonl", 1, 3, 4, 18, ResidueKind.Document) { Code = "ZQX1" }, false);

    internal static KeptFinding OutsideThem => new(8, null, new FoundStretch("campanha.json", 1, 2, 0, 14, ResidueKind.MapName), false);

    /// <summary>A finding in the file that describes the others.</summary>
    internal static KeptFinding InManifest => new(12, null, new FoundStretch("manifesto.json", 1, 40, 0, 13, ResidueKind.Contact), false);

    /// <summary>A finding in a reading of an item, whose release goes beyond that place.</summary>
    internal static KeptFinding InReading => InItem with { Id = 10, Place = InItem.Place with { File = "anotacoes.jsonl" } };

    /// <summary>Who asked for the requests above.</summary>
    internal const long Requester = 3;

    /// <summary>Who receives it, as it opens to whoever decides.</summary>
    internal static ExportParties Opened => new(ContentReadOutcome.Read, Recipient, Contract);

    /// <summary>A production still open.</summary>
    internal static ExportRunStanding OpenRun => new(5, null, null, null, null);

    /// <summary>A production that ended with its content.</summary>
    internal static ExportRunStanding MadeRun => new(5, Day, null, "zqx-resumo", 57);

    private static DateTimeOffset Day => new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);

    internal static ReleaseView View(ExportStanding standing, string condition = Strict, bool leavesOut = false, ExportFloors? floors = null) =>
        new(Campaign, ExportRule.Of(standing, new ExportRequest(condition, leavesOut), [Strict, Open], floors ?? Floors), floors ?? Floors)
        {
            Conditions = [Strict, Open],
            OpinionAt = Day
        };

    /// <summary>The same of a campaign that is no longer the last, which no opinion is given on anymore.</summary>
    internal static ReleaseView Superseded(ExportStanding standing) => View(standing) with { Campaign = Campaign with { IsLast = false } };

    /// <summary>What the page of a request takes.</summary>
    internal static Dictionary<string, object?> Deciding(ReleaseDecision decision, ExportParties? parties = null, bool isOwn = false, bool isJustDecided = false) => new()
    {
        [nameof(ReleaseDecisionScreen.Decision)] = decision,
        [nameof(ReleaseDecisionScreen.Parties)] = parties,
        [nameof(ReleaseDecisionScreen.Requester)] = "zqx-curadora",
        [nameof(ReleaseDecisionScreen.IsOwn)] = isOwn,
        [nameof(ReleaseDecisionScreen.IsJustDecided)] = isJustDecided
    };

    /// <summary>A production the check given stopped.</summary>
    internal static ExportRunStanding StoppedAt(ExportRunCheck check) => new(5, Day, check, null, null);

    /// <summary>What the page of a production takes, over an approval that holds unless another set is given.</summary>
    internal static Dictionary<string, object?> Producing(ExportRunStanding? run, ReleaseProgressNote? note = null, ReleaseView? now = null, bool isOwn = true, AskedExport? request = null, long? brokenAt = null, KeptFindings? kept = null) => new()
    {
        [nameof(ReleaseProductionScreen.Decision)] = new ReleaseDecision(request ?? Approved, now ?? View(Standing)),
        [nameof(ReleaseProductionScreen.Run)] = run,
        [nameof(ReleaseProductionScreen.Note)] = note,
        [nameof(ReleaseProductionScreen.Kept)] = kept,
        [nameof(ReleaseProductionScreen.IsOwn)] = isOwn,
        [nameof(ReleaseProductionScreen.IsChainBroken)] = brokenAt is not null,
        [nameof(ReleaseProductionScreen.BrokenAt)] = brokenAt
    };

    /// <summary>What the page of a delivery takes.</summary>
    internal static Dictionary<string, object?> Delivering(
        ExportParties? parties = null, ReleaseHandoverOutcome? refusal = null, AskedExport? request = null, bool isOwn = true, bool isTampered = false) => new()
        {
            [nameof(ReleaseDeliveryScreen.Request)] = request ?? Approved,
            [nameof(ReleaseDeliveryScreen.Requester)] = "zqx-curadora",
            [nameof(ReleaseDeliveryScreen.Parties)] = parties,
            [nameof(ReleaseDeliveryScreen.Refusal)] = refusal,
            [nameof(ReleaseDeliveryScreen.IsOwn)] = isOwn,
            [nameof(ReleaseDeliveryScreen.IsTampered)] = isTampered
        };

    /// <summary>What the list takes, read by a person who asked for none, with nothing to decide when none is given and every request measured now as the view given.</summary>
    internal static Dictionary<string, object?> Listing(ExportPage found, ExportPage? toDecide = null, long person = 9, ReleaseView? now = null) => new()
    {
        [nameof(ReleaseListScreen.Found)] = found,
        [nameof(ReleaseListScreen.ToDecide)] = toDecide ?? new ExportPage([], 0),
        [nameof(ReleaseListScreen.Actor)] = person,
        [nameof(ReleaseListScreen.Now)] = found.Requests.Concat(toDecide?.Requests ?? []).DistinctBy(request => request.Id).ToDictionary(request => request.Id, _ => now)
    };

    /// <summary>What the history of a request is given.</summary>
    internal static Dictionary<string, object?> History(AskedExport request, ExportParties parties) =>
        new() { [nameof(ReleaseHistoryScreen.Request)] = request, [nameof(ReleaseHistoryScreen.Parties)] = parties };

    private static ExportItem Item(int number, string category, string condition) =>
        new($"ZQX{(char)('A' + number)}", condition) { TextDigest = $"texto-{number}", ReadingsDigest = $"leituras-{number}", Categories = [category], Labels = [category] };
}
