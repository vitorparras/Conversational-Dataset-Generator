using System.Globalization;

namespace Core.Host.Releasing;

/// <summary>The request as the form sent it, given back as typed when it is refused.</summary>
public sealed record ReleaseAsked
{
    internal const string CampaignField = "campanha";
    internal const string RecipientField = "recebe";
    internal const string ContractField = "contrato";
    internal const string ConditionField = "condicao";
    internal const string LeavesOutField = "deixar-fora";

    /// <summary>The number, in the address of the form, of the earlier request it is filled from.</summary>
    internal const string AgainKey = "pedido";

    /// <summary>The most characters who receives and the contract may have.</summary>
    internal const int Longest = 200;

    /// <summary>The campaign the page showed, so that a page left behind never asks for another.</summary>
    public long Campaign { get; init; }

    /// <summary>Who receives it.</summary>
    public string Recipient { get; init; } = "";

    /// <summary>The reference of the contract.</summary>
    public string Contract { get; init; } = "";

    /// <summary>The strictest condition the contract covers; empty when none was chosen.</summary>
    public string Condition { get; init; } = "";

    /// <summary>Whether the material stricter than the condition stays out.</summary>
    public bool LeavesOut { get; init; }

    internal bool IsWhole => Recipient.Length is > 0 and <= Longest && Contract.Length is > 0 and <= Longest;

    internal static ReleaseAsked Of(IFormCollection form) => new()
    {
        Campaign = long.TryParse(form[CampaignField], NumberStyles.None, CultureInfo.InvariantCulture, out var campaign) ? campaign : 0,
        Recipient = form[RecipientField].ToString().Trim(),
        Contract = form[ContractField].ToString().Trim(),
        Condition = form[ConditionField].ToString(),
        LeavesOut = form.ContainsKey(LeavesOutField)
    };

    /// <summary>Without the recipient nor the contract, which go to no log.</summary>
    public override string ToString() => $"{nameof(ReleaseAsked)} {{ Campaign = {Campaign} }}";
}
