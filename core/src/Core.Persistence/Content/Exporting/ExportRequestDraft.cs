using System.Globalization;

namespace Core.Persistence.Content.Exporting;

/// <summary>A request to export as it is asked: the set, by its digest and its counts, and for whom, under which contract and condition.</summary>
public sealed record ExportRequestDraft
{
    /// <summary>The campaign, which is closed.</summary>
    public required long Campaign { get; init; }

    /// <summary>The strictest condition the contract covers.</summary>
    public required string Condition { get; init; }

    /// <summary>Whether the items stricter than the condition stay out, instead of stopping the export.</summary>
    public required bool LeavesOut { get; init; }

    /// <summary>The digest of what would leave.</summary>
    public required string Digest { get; init; }

    /// <summary>What was counted.</summary>
    public required ExportRequestCounts Counts { get; init; }

    /// <summary>Who receives it, stored sealed.</summary>
    public required string Recipient { get; init; }

    /// <summary>The reference of the contract, stored sealed.</summary>
    public required string Contract { get; init; }

    /// <summary>What the event of the request names, which the chain checks by form: neither who receives it nor the contract.</summary>
    internal string Reference =>
        string.Create(CultureInfo.InvariantCulture, $"campanha={Campaign};itens={Counts.Items};fora={Counts.LeftOut.Values.Sum()};conjunto={Digest}");

    /// <summary>Without the recipient nor the contract, which go to no log.</summary>
    public override string ToString() => $"ExportRequestDraft {{ Campaign = {Campaign}, Digest = {Digest} }}";
}
